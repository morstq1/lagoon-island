using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// Honest latency monitor for one host: one probe at a time, in the background, at most
/// one probe per interval — it never spams the network and needs no admin rights.
///
/// The probe is ICMP echo when the host answers it. On Linux a raw ICMP socket usually
/// needs privileges, so the echo goes through the system <c>ping</c> binary (fixed argv,
/// no shell; it carries the needed capability itself) and only falls back to .NET's
/// <see cref="Ping"/> when no ping binary is installed. If ICMP is unavailable or times
/// out (plenty of hosts and firewalls drop it), the monitor falls back to a timed TCP
/// connect (port 443, then 80) and sticks with TCP from then on; <see cref="Method"/>
/// always says which one produced the numbers, so a TCP connect time is never silently
/// presented as an ICMP ping. A refused TCP connection still counts as a sample: the RST
/// proves the host answered, and its round-trip time is the latency. Silence (timeout /
/// unreachable) is a lost sample (<c>null</c>) — shown as "нет ответа", never invented.
///
/// <see cref="Sampled"/> fires on a background thread; subscribers that touch the UI
/// must marshal to their dispatcher themselves.
/// </summary>
public sealed class PingMonitor : IDisposable
{
    /// <summary>How many recent samples <see cref="History"/> keeps.</summary>
    public const int HistorySize = 60;

    /// <summary>Per-probe timeout. A probe that takes longer is a lost sample.</summary>
    public const int TimeoutMs = 900;

    /// <summary>TCP ports tried, in order, when ICMP does not answer.</summary>
    private static readonly int[] TcpPorts = [443, 80];

    /// <summary>After this many lost TCP samples in a row, ICMP is retried once —
    /// the host may have come back on ICMP while TCP stays filtered.</summary>
    private const int TcpFailsBeforeIcmpRetry = 10;

    private readonly object _gate = new();
    private readonly List<double?> _history = [];
    private CancellationTokenSource? _cts;

    // probe strategy, only touched by the background loop
    private enum Mode { Unknown, Icmp, Tcp }
    private Mode _mode = Mode.Unknown;
    private int _tcpPort = TcpPorts[0];
    private int _tcpFails;
    private IPAddress? _address;
    private bool? _pingBinary;   // null = not looked yet

    /// <summary>A finished probe: round-trip milliseconds, or <c>null</c> when lost.
    /// Fires on a background thread.</summary>
    public event Action<double?>? Sampled;

    /// <summary>The host being probed, as passed to <see cref="Start"/> ("" when never started).</summary>
    public string Host { get; private set; } = "";

    /// <summary>True between <see cref="Start"/> and <see cref="Stop"/>.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>How the current numbers are measured: "ICMP" or "TCP". Starts as "ICMP"
    /// (the first thing tried) and switches to "TCP" only when ICMP really fails.</summary>
    public string Method { get; private set; } = "ICMP";

    /// <summary>The last <see cref="HistorySize"/> samples, oldest first; <c>null</c> is a loss.
    /// A snapshot copy — safe to read from any thread.</summary>
    public IReadOnlyList<double?> History
    {
        get { lock (_gate) return _history.ToArray(); }
    }

    /// <summary>The most recent sample, or <c>null</c> when it was lost / nothing probed yet.
    /// Use <see cref="History"/> to tell "lost" from "not started".</summary>
    public double? Last
    {
        get { lock (_gate) return _history.Count > 0 ? _history[^1] : null; }
    }

    /// <summary>Mean of the answered samples in <see cref="History"/>, or <c>null</c> when none answered.</summary>
    public double? Average => Stats(History).Average;

    /// <summary>Percent of lost samples in <see cref="History"/> (0 when nothing probed yet).</summary>
    public int LossPercent => Stats(History).LossPercent;

    /// <summary>
    /// Start probing <paramref name="host"/> (a name or an IP) every
    /// <paramref name="intervalMs"/> milliseconds. The interval is clamped to
    /// 250 ms..60 s so a caller cannot accidentally flood the host. Starting again
    /// (same or another host) stops the old loop and clears the history.
    /// </summary>
    public void Start(string host, int intervalMs = 1000)
    {
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("Host must not be empty.", nameof(host));
        intervalMs = Math.Clamp(intervalMs, 250, 60_000);

        Stop();
        lock (_gate) _history.Clear();
        Host = host.Trim();
        Method = "ICMP";
        _mode = Mode.Unknown;
        _tcpPort = TcpPorts[0];
        _tcpFails = 0;
        _address = null;

        var cts = new CancellationTokenSource();
        _cts = cts;
        IsRunning = true;
        _ = Task.Run(() => LoopAsync(Host, intervalMs, cts.Token));
    }

    /// <summary>Stop probing. History, <see cref="Last"/> and <see cref="Method"/> stay readable.</summary>
    public void Stop()
    {
        IsRunning = false;
        var cts = _cts;
        _cts = null;
        if (cts is null) return;
        try { cts.Cancel(); } catch { /* already disposed */ }
        cts.Dispose();
    }

    public void Dispose() => Stop();

    /// <summary>
    /// Pure statistics over a sample list: the mean of the answered samples
    /// (<c>null</c> when none answered) and the lost percent, rounded to a whole
    /// number (0 for an empty list). Kept separate from the probing so it is testable.
    /// </summary>
    internal static (double? Average, int LossPercent) Stats(IEnumerable<double?> history)
    {
        long total = 0, lost = 0;
        double sum = 0;
        foreach (var sample in history)
        {
            total++;
            if (sample is { } ms) sum += ms;
            else lost++;
        }
        if (total == 0) return (null, 0);
        long answered = total - lost;
        double? average = answered > 0 ? sum / answered : null;
        int loss = (int)Math.Round(lost * 100.0 / total);
        return (average, loss);
    }

    /// <summary>
    /// The default gateway — the usual "ping the router" target. Read from
    /// /proc/net/route (the kernel's own table, no privileges needed); the managed
    /// interface list is only a fallback. <c>null</c> when there is none
    /// (offline, or enumeration failed); never throws.
    /// </summary>
    public static string? DefaultGateway()
    {
        try
        {
            if (File.Exists("/proc/net/route")
                && ParseDefaultGateway(File.ReadAllText("/proc/net/route")) is { } fromProc)
                return fromProc;
        }
        catch (Exception e)
        {
            Log.Error("PingMonitor.DefaultGateway", e);
        }
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback
                    or NetworkInterfaceType.Tunnel) continue;
                foreach (var gateway in nic.GetIPProperties().GatewayAddresses)
                {
                    var address = gateway.Address;
                    if (address.AddressFamily == AddressFamily.InterNetwork
                        && !address.Equals(IPAddress.Any))
                        return address.ToString();
                }
            }
        }
        catch (Exception e)
        {
            Log.Error("PingMonitor.DefaultGateway", e);
        }
        return null;
    }

    /// <summary>
    /// /proc/net/route → the default gateway with the lowest metric. Columns:
    /// Iface Destination Gateway Flags RefCnt Use Metric Mask …; addresses are hex,
    /// little-endian (0101A8C0 = 192.168.1.1), the default route has Destination
    /// 00000000. Pure — kept internal for tests.
    /// </summary>
    internal static string? ParseDefaultGateway(string routeTable)
    {
        string? best = null;
        long bestMetric = long.MaxValue;
        foreach (string line in routeTable.Split('\n'))
        {
            var fields = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 7) continue;
            if (fields[1] != "00000000") continue;               // not the default route
            string? gateway = HexToIPv4(fields[2]);
            if (gateway is null || gateway == "0.0.0.0") continue;
            long metric = long.TryParse(fields[6], out long m) ? m : long.MaxValue;
            if (metric < bestMetric)
            {
                bestMetric = metric;
                best = gateway;
            }
        }
        return best;
    }

    private static string? HexToIPv4(string hex)
    {
        if (hex.Length != 8) return null;
        var bytes = new byte[4];
        for (int i = 0; i < 4; i++)
            if (!byte.TryParse(hex.AsSpan(i * 2, 2), NumberStyles.HexNumber, null, out bytes[3 - i]))
                return null;
        return new IPAddress(bytes).ToString();
    }

    /// <summary>
    /// The round-trip time from one <c>ping</c> run's output ("… time=12.3 ms",
    /// "time&lt;1 ms" on a fast LAN), or null when the host did not answer.
    /// Pure — kept internal for tests.
    /// </summary>
    internal static double? ParsePingOutput(string output)
    {
        var m = Regex.Match(output, @"time([=<])([0-9]+(?:[.,][0-9]+)?)\s*ms");
        if (!m.Success) return null;
        string number = m.Groups[2].Value.Replace(',', '.');
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double ms))
            return null;
        return m.Groups[1].Value == "<" ? ms / 2 : ms;   // "time<1 ms": under a millisecond
    }

    private async Task LoopAsync(string host, int intervalMs, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var started = Stopwatch.GetTimestamp();
            double? sample;
            try
            {
                sample = await MeasureAsync(host, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                Log.Error("PingMonitor.Measure", e);
                sample = null;
            }

            if (ct.IsCancellationRequested) return;
            lock (_gate)
            {
                _history.Add(sample);
                if (_history.Count > HistorySize) _history.RemoveAt(0);
            }
            try { Sampled?.Invoke(sample); }
            catch (Exception e) { Log.Error("PingMonitor.Sampled", e); }

            // one probe per interval at most: wait out whatever is left of it
            double elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            int waitMs = (int)Math.Max(0, intervalMs - elapsedMs);
            try { await Task.Delay(waitMs, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>One probe. Returns round-trip ms, or <c>null</c> when the host stayed silent.</summary>
    private async Task<double?> MeasureAsync(string host, CancellationToken ct)
    {
        var address = await ResolveAsync(host, ct).ConfigureAwait(false);
        if (address is null) return null;

        if (_mode != Mode.Tcp)
        {
            double? icmp = await IcmpAsync(address, ct).ConfigureAwait(false);
            if (icmp is not null)
            {
                _mode = Mode.Icmp;
                Method = "ICMP";
                return icmp;
            }
            if (ct.IsCancellationRequested) return null;
            // ICMP unavailable or silent: fall through to TCP for this very sample.
            // This one transitional sample may take up to two timeouts; steady state
            // is a single probe of at most TimeoutMs.
        }

        double? tcp = await TcpAsync(address, ct).ConfigureAwait(false);
        if (tcp is not null)
        {
            _mode = Mode.Tcp;
            _tcpFails = 0;
            Method = "TCP";
            return tcp;
        }

        // Silent on TCP too. Stay on TCP (one probe per interval while the host is
        // down), but re-check ICMP now and then in case it came back there first.
        if (_mode == Mode.Tcp && ++_tcpFails >= TcpFailsBeforeIcmpRetry)
        {
            _mode = Mode.Unknown;
            _tcpFails = 0;
        }
        else if (_mode == Mode.Icmp)
        {
            _mode = Mode.Tcp; // ICMP just failed and TCP was silent: stop double-probing
            Method = "TCP";
        }
        return null;
    }

    /// <summary>Resolve once and cache; a failed lookup is retried on the next probe,
    /// so a DNS hiccup shows as lost samples instead of a stuck monitor.</summary>
    private async Task<IPAddress?> ResolveAsync(string host, CancellationToken ct)
    {
        if (_address is not null) return _address;
        if (IPAddress.TryParse(host, out var literal))
            return _address = literal;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeoutMs);
            var addresses = await Dns.GetHostAddressesAsync(host, timeout.Token).ConfigureAwait(false);
            // prefer IPv4: gateway-style hosts and ICMP behave most predictably there
            _address = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)
                       ?? addresses.FirstOrDefault();
            return _address;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Error("PingMonitor.Resolve", e);
            return null;
        }
    }

    private async Task<double?> IcmpAsync(IPAddress address, CancellationToken ct)
    {
        _pingBinary ??= LinuxEnv.Has("ping");
        if (_pingBinary == true)
            return await PingBinaryAsync(address, ct).ConfigureAwait(false);
        try
        {
            using var ping = new Ping();
            // SendPingAsync has no cancellation token; the timeout bounds it, and a
            // stopped monitor simply drops the result when it lands.
            var reply = await ping.SendPingAsync(address, TimeoutMs).ConfigureAwait(false);
            return reply.Status == IPStatus.Success ? reply.RoundtripTime : null;
        }
        catch (PingException)
        {
            return null; // ICMP blocked/unavailable: the caller falls back to TCP
        }
        catch (Exception e)
        {
            Log.Error("PingMonitor.Icmp", e);
            return null;
        }
    }

    /// <summary>One echo through the system ping binary: fixed argv (the address is a
    /// resolved IP literal, never shell text), killed if it outlives the timeout.</summary>
    private async Task<double?> PingBinaryAsync(IPAddress address, CancellationToken ct)
    {
        var psi = new ProcessStartInfo("ping")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.ArgumentList.Add("-n");
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("1");
        psi.ArgumentList.Add("-W");
        psi.ArgumentList.Add(Math.Max(1, (TimeoutMs + 999) / 1000).ToString(CultureInfo.InvariantCulture));
        psi.ArgumentList.Add(address.ToString());
        using var proc = new Process { StartInfo = psi };
        try
        {
            if (!proc.Start())
            {
                _pingBinary = false;
                return null;
            }
            var read = proc.StandardOutput.ReadToEndAsync(ct);
            _ = proc.StandardError.ReadToEndAsync(ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeoutMs + 400);
            try
            {
                await proc.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(entireProcessTree: true); } catch { /* already gone */ }
                if (ct.IsCancellationRequested) throw;
                return null;   // outlived the timeout: a lost sample
            }
            return ParsePingOutput(await read.ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            // the binary vanished or refuses to run: stop trying it, TCP takes over
            Log.Write($"PingMonitor: ping binary failed ({e.GetType().Name}), ICMP off");
            _pingBinary = false;
            return null;
        }
    }

    /// <summary>Timed TCP connect. In steady TCP mode only the known port is probed;
    /// while discovering, 443 is tried first and 80 only when 443 fails fast
    /// (a timeout means the host is silent, so a second port would just double the wait).</summary>
    private async Task<double?> TcpAsync(IPAddress address, CancellationToken ct)
    {
        int[] ports = _mode == Mode.Tcp ? [_tcpPort] : TcpPorts;
        foreach (int port in ports)
        {
            var (ms, timedOut) = await TcpConnectAsync(address, port, ct).ConfigureAwait(false);
            if (ms is not null)
            {
                _tcpPort = port;
                return ms;
            }
            if (timedOut || ct.IsCancellationRequested) return null;
        }
        return null;
    }

    private static async Task<(double? Ms, bool TimedOut)> TcpConnectAsync(
        IPAddress address, int port, CancellationToken ct)
    {
        using var client = new TcpClient(address.AddressFamily);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeoutMs);
        var started = Stopwatch.GetTimestamp();
        try
        {
            await client.ConnectAsync(address, port, timeout.Token).ConfigureAwait(false);
            return (Stopwatch.GetElapsedTime(started).TotalMilliseconds, false);
        }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionRefused)
        {
            // The host answered with RST: reachable, and this is its round-trip time.
            return (Stopwatch.GetElapsedTime(started).TotalMilliseconds, false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, true); // our own timeout: the host stayed silent
        }
        catch (OperationCanceledException)
        {
            throw; // the monitor was stopped
        }
        catch (SocketException)
        {
            return (null, false); // unreachable etc.: fast failure, another port may work
        }
    }
}

using System.Diagnostics;
using System.Net.Http;

namespace Lagoon.Services;

/// <summary>
/// Internet speed check against Cloudflare's public speed-test endpoints
/// (speed.cloudflare.com, no key): ping from a few empty downloads, then a
/// timed download and upload. Only runs when the user presses the tile.
/// </summary>
public static class SpeedTest
{
    public sealed record Result(double PingMs, double DownMbps, double UpMbps);

    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private const string Base = "https://speed.cloudflare.com";

    /// <summary>Megabits per second for a byte count over a span.</summary>
    public static double Mbps(long bytes, double seconds) =>
        seconds <= 0 ? 0 : bytes * 8.0 / seconds / 1_000_000;

    /// <summary>The middle value (ping is the median of a few tries, one spike should not decide).</summary>
    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        if (sorted.Count == 0) return 0;
        return sorted.Count % 2 == 1
            ? sorted[sorted.Count / 2]
            : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
    }

    /// <summary>«87 Мбит/с», «1.2 Гбит/с», «640 Кбит/с».</summary>
    public static string Format(double mbps)
    {
        if (mbps >= 1000) return L.F("{0:0.0} Гбит/с", mbps / 1000);
        if (mbps >= 10) return L.F("{0:0} Мбит/с", mbps);
        if (mbps >= 1) return L.F("{0:0.0} Мбит/с", mbps);
        return L.F("{0:0} Кбит/с", mbps * 1000);
    }

    /// <summary>Run the check. <paramref name="phase"/> hears "ping" / "down" / "up" as it goes.</summary>
    public static async Task<Result> MeasureAsync(Action<string>? phase, CancellationToken ct)
    {
        phase?.Invoke("ping");
        var pings = new List<double>();
        for (int i = 0; i < 3; i++)
        {
            var sw = Stopwatch.StartNew();
            using var resp = await Http.GetAsync($"{Base}/__down?bytes=0", ct);
            resp.EnsureSuccessStatusCode();
            await resp.Content.ReadAsByteArrayAsync(ct);
            pings.Add(sw.Elapsed.TotalMilliseconds);
        }

        phase?.Invoke("down");
        double down = await DownloadAsync(ct);
        phase?.Invoke("up");
        double up = await UploadAsync(ct);
        return new Result(Median(pings), down, up);
    }

    private static async Task<double> DownloadAsync(CancellationToken ct)
    {
        // 25 MB is enough to time even a fast line; a slow one is cut at 10 s
        // and timed on what arrived, so the check never hangs
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(15));
        var sw = Stopwatch.StartNew();
        long got = 0;
        try
        {
            using var resp = await Http.GetAsync($"{Base}/__down?bytes=25000000",
                HttpCompletionOption.ResponseHeadersRead, cts.Token);
            resp.EnsureSuccessStatusCode();
            await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
            var buffer = new byte[64 << 10];
            int read;
            while ((read = await stream.ReadAsync(buffer, cts.Token)) > 0)
            {
                got += read;
                if (sw.Elapsed > TimeSpan.FromSeconds(10)) break;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && got > 0)
        {
            // timed out mid-download: what arrived still times the line
        }
        return Mbps(got, sw.Elapsed.TotalSeconds);
    }

    private static async Task<double> UploadAsync(CancellationToken ct)
    {
        var payload = new byte[10_000_000];
        Random.Shared.NextBytes(payload);   // incompressible, or the line looks faster than it is
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(20));
        var sw = Stopwatch.StartNew();
        using var content = new ByteArrayContent(payload);
        using var resp = await Http.PostAsync($"{Base}/__up", content, cts.Token);
        resp.EnsureSuccessStatusCode();
        await resp.Content.ReadAsStringAsync(cts.Token);
        return Mbps(payload.Length, sw.Elapsed.TotalSeconds);
    }
}

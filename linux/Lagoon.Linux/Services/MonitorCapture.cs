using System.Diagnostics;

namespace Lagoon.Services;

/// <summary>
/// What the speakers play, captured from the default sink's monitor through
/// parec (PipeWire-Pulse / PulseAudio): float32 stereo 48 kHz. Shared by the
/// level meter and the visualiser; starts on first use and stops itself
/// after 15 s without a reader, so the microphone-style "something is
/// recording" light does not stay on for nothing. Without parec there is
/// simply no level — <see cref="Hint"/> says what to install.
/// </summary>
internal sealed class MonitorCapture
{
    public static readonly MonitorCapture Instance = new();

    private readonly object _lock = new();
    private Process? _proc;
    private Task? _reader;
    private readonly float[] _ring = new float[48000];   // one second, mono mix
    private int _write;
    private float _peak;
    private long _peakAt, _lastReadAt, _loudAt;
    private DateTime _failedAt = DateTime.MinValue;

    public bool Running { get { lock (_lock) return _proc != null; } }
    public DateTime FailedAt { get { lock (_lock) return _failedAt; } }
    public string? Hint => LinuxEnv.Has("parec") ? null : LinuxEnv.Hint("parec", "pulseaudio-utils");
    public TimeSpan SilentFor => TimeSpan.FromMilliseconds(Environment.TickCount64 - Interlocked.Read(ref _loudAt));

    /// <summary>Current level 0..1 (decays over ~150 ms). Starts the capture lazily.</summary>
    public float Peak
    {
        get
        {
            EnsureStarted();
            Interlocked.Exchange(ref _lastReadAt, Environment.TickCount64);
            lock (_lock)
            {
                long age = Environment.TickCount64 - _peakAt;
                return age > 300 ? 0 : _peak * (age > 150 ? 0.5f : 1f);
            }
        }
    }

    /// <summary>Current level if the capture is already running for a real visualiser;
    /// 0 otherwise. Never starts the capture and never keeps it alive — decoration
    /// (the pill's equaliser, waves, the character's beat) must not open a recording
    /// stream just because music plays.</summary>
    public float PeakIfRunning
    {
        get
        {
            lock (_lock)
            {
                if (_proc == null) return 0;
                long age = Environment.TickCount64 - _peakAt;
                return age > 300 ? 0 : _peak * (age > 150 ? 0.5f : 1f);
            }
        }
    }

    /// <summary>Copy the newest samples (mono) into dest; returns how many are real.</summary>
    public int ReadLatest(float[] dest)
    {
        EnsureStarted();
        Interlocked.Exchange(ref _lastReadAt, Environment.TickCount64);
        lock (_lock)
        {
            int n = Math.Min(dest.Length, _ring.Length);
            int start = (_write - n + _ring.Length) % _ring.Length;
            for (int i = 0; i < n; i++) dest[i] = _ring[(start + i) % _ring.Length];
            return n;
        }
    }

    public void EnsureStarted()
    {
        lock (_lock)
        {
            if (_proc != null) return;
            if (!LinuxEnv.Has("parec")) { _failedAt = DateTime.Now; return; }
            if (DateTime.Now - _failedAt < TimeSpan.FromSeconds(10)) return;
            string sink = LinuxEnv.Run("pactl", ["get-default-sink"], 3000).Out.Trim();
            var args = new List<string> { "--format=float32le", "--rate=48000", "--channels=2", "--latency-msec=30" };
            if (sink.Length > 0) args.Insert(0, "--device=" + sink + ".monitor");
            var proc = LinuxEnv.StartPiped("parec", args);
            if (proc == null) { _failedAt = DateTime.Now; return; }
            _proc = proc;
            Interlocked.Exchange(ref _loudAt, Environment.TickCount64);
            Interlocked.Exchange(ref _lastReadAt, Environment.TickCount64);
            _reader = Task.Run(() => ReadLoop(proc));
        }
    }

    private void ReadLoop(Process proc)
    {
        try
        {
            var stream = proc.StandardOutput.BaseStream;
            var buffer = new byte[8192];
            int carry = 0;
            while (true)
            {
                int read = stream.Read(buffer, carry, buffer.Length - carry);
                if (read <= 0) break;
                int total = carry + read;
                int frames = total / 8;   // stereo float32
                float peak = 0;
                lock (_lock)
                {
                    for (int i = 0; i < frames; i++)
                    {
                        float l = BitConverter.ToSingle(buffer, i * 8);
                        float r = BitConverter.ToSingle(buffer, i * 8 + 4);
                        float v = (l + r) / 2;
                        if (Math.Abs(v) > peak) peak = Math.Abs(v);
                        _ring[_write] = v;
                        _write = (_write + 1) % _ring.Length;
                    }
                    if (peak >= _peak || Environment.TickCount64 - _peakAt > 150)
                    {
                        _peak = peak;
                        _peakAt = Environment.TickCount64;
                    }
                }
                if (peak > 0.004f) Interlocked.Exchange(ref _loudAt, Environment.TickCount64);
                carry = total - frames * 8;
                if (carry > 0) Buffer.BlockCopy(buffer, frames * 8, buffer, 0, carry);
                if (Environment.TickCount64 - Interlocked.Read(ref _lastReadAt) > 15000)
                {
                    StopLocked(proc);
                    return;
                }
            }
        }
        catch (Exception e) { Log.Write("monitor capture: " + e.Message); }
        lock (_lock)
        {
            if (ReferenceEquals(_proc, proc)) { _proc = null; _failedAt = DateTime.Now; }
        }
    }

    private void StopLocked(Process proc)
    {
        lock (_lock) { if (ReferenceEquals(_proc, proc)) _proc = null; }
        try { proc.Kill(); } catch { /* already gone */ }
        try { proc.Dispose(); } catch { /* already disposed */ }
    }

    public void Stop()
    {
        Process? proc;
        lock (_lock) { proc = _proc; _proc = null; }
        if (proc != null) StopLocked(proc);
    }
}

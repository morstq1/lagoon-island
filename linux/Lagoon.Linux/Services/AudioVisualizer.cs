namespace Lagoon.Services;

/// <summary>
/// What the speakers play, as 48 bands of a spectrum, for the music widget. Captures the system's sound
/// (the default sink's monitor via parec, see <see cref="MonitorCapture"/>) only while asked to;
/// <see cref="Frame"/> is called by the widget 30 times a second and does the FFT on the newest 2048
/// samples. <see cref="SilentFor"/> lets the owner stop everything after a quiet spell.
/// </summary>
public sealed class AudioVisualizer : IDisposable
{
    public const int Size = 2048, BandCount = 48;

    private readonly float[] _samples = new float[Size];
    private bool _running;
    private readonly float[] _window = Spectrum.Hann(Size);
    private readonly float[] _re = new float[Size], _im = new float[Size];
    private readonly float[] _now = new float[BandCount];
    private readonly int[] _edges = Spectrum.BandEdges(BandCount, 30, 16000, 48000, Size);

    /// <summary>The bands shown (smoothed: fast up, slow down), 0..1.</summary>
    public float[] Bands { get; } = new float[BandCount];

    public bool Running => _running && MonitorCapture.Instance.Running;
    /// <summary>The capture could not start or broke (no parec, no sink…): don't retry for a while.</summary>
    public DateTime FailedAt => MonitorCapture.Instance.FailedAt;

    /// <summary>How long nothing above a whisper came out of the speakers.</summary>
    public TimeSpan SilentFor => MonitorCapture.Instance.SilentFor;

    public void Start()
    {
        MonitorCapture.Instance.EnsureStarted();
        _running = true;
    }

    public void Stop()
    {
        _running = false;
        Array.Clear(Bands);
        // the shared capture stops itself once nobody reads it
    }

    /// <summary>One frame: the newest 2048 samples through a Hann window and the FFT into the bands.</summary>
    public void Frame()
    {
        if (!_running) return;
        MonitorCapture.Instance.ReadLatest(_samples);
        for (int i = 0; i < Size; i++) { _re[i] = _samples[i] * _window[i]; _im[i] = 0; }
        Spectrum.Fft(_re, _im);
        Spectrum.Bands(_re, _im, _edges, _now);
        Spectrum.Smooth(Bands, _now);
    }

    public void Dispose() => Stop();
}

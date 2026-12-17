namespace Lagoon.Services;

/// <summary>Output-meter visualisation. No recording stream or capture endpoint is opened.</summary>
public sealed class AudioVisualizer : IDisposable
{
    public const int Size = 2048, BandCount = 48;
    private long _loudAt;
    private float _level;
    public float[] Bands { get; } = new float[BandCount];
    public bool Running { get; private set; }
    public DateTime FailedAt => DateTime.MinValue;
    public TimeSpan SilentFor => TimeSpan.FromMilliseconds(Environment.TickCount64 - _loudAt);
    public void Start() { Running = true; _loudAt = Environment.TickCount64; }
    public void Stop() { Running = false; _level = 0; Array.Clear(Bands); }
    public void Frame(float peak)
    {
        if (!Running) return;
        peak = Math.Clamp(float.IsFinite(peak) ? peak : 0, 0, 1);
        if (peak > 0.004f) _loudAt = Environment.TickCount64;
        _level += (peak - _level) * (peak > _level ? 0.55f : 0.13f);
        // A symmetric amplitude envelope, not frequency bands.
        for (int i = 0; i < Bands.Length; i++)
        {
            float t = 2f * i / (Bands.Length - 1) - 1f;
            Bands[i] = _level * (1f - 0.45f * t * t);
        }
    }
    public void Dispose() => Stop();
}

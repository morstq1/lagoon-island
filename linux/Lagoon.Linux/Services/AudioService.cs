using System.Globalization;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// System audio level (for the liquid wave) and per-app volume of the current
/// player, through PipeWire/PulseAudio: pactl for sessions and volumes
/// (wpctl as a fallback for master/mic), parec monitor capture for the level.
/// Without pactl the honest answer is "no sessions, master unknown".
/// </summary>
public sealed class AudioService
{
    public string? Hint => LinuxEnv.Has("pactl") ? null : LinuxEnv.Hint("pactl", "pulseaudio-utils");

    private float _peak;
    private long _peakAt;

    /// <summary>The sound level now (0…1), reused for 15 ms (read many times a frame).
    /// Reading it starts the monitor capture — only a real visualiser widget on screen
    /// may do that (see VizControl); decoration uses <see cref="PeakIfCapturing"/>.</summary>
    public float Peak
    {
        get
        {
            long now = Environment.TickCount64;
            if (now - _peakAt < 15) return _peak;
            _peakAt = now;
            return _peak = MonitorCapture.Instance.Peak;
        }
    }

    /// <summary>True while the monitor capture runs (a visualiser widget asked for it).</summary>
    public bool Capturing => MonitorCapture.Instance.Running;

    /// <summary>The sound level if the capture already runs, else 0. Never opens it:
    /// Linux has no render-meter peak without a capture stream (unlike WASAPI's
    /// MasterPeakValue), so the pill's decoration must not read <see cref="Peak"/>.</summary>
    public float PeakIfCapturing => MonitorCapture.Instance.PeakIfRunning;

    // ------------------------------------------------------------------ pactl sessions

    internal sealed record Session(int Id, string Name, int Pid, float Volume, bool Muted, bool Corked);

    private volatile List<Session>? _sessionsCache;
    private long _sessionsAt;
    private int _sessionsBusy;

    /// <summary>
    /// Stale-while-revalidate: callers include the UI tick (volume slider refresh every
    /// second), and a synchronous `pactl list` (4 s timeout, lock held) froze the island
    /// whenever PipeWire was slow. The last list is returned at once; a background probe
    /// refreshes it at most once a second.
    /// </summary>
    private List<Session> SinkInputs()
    {
        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _sessionsAt) >= 1000
            && Interlocked.Exchange(ref _sessionsBusy, 1) == 0)
        {
            Interlocked.Exchange(ref _sessionsAt, now);
            _ = Task.Run(() =>
            {
                try { _sessionsCache = ListStreams("sink-inputs"); }
                catch { /* keep the last list */ }
                finally { Interlocked.Exchange(ref _sessionsBusy, 0); }
            });
        }
        return _sessionsCache ?? [];
    }

    private void InvalidateSessions() => Interlocked.Exchange(ref _sessionsAt, 0);

    /// <summary>Parse `pactl list sink-inputs` / `source-outputs` (pure, unit-tested).</summary>
    internal static List<Session> ParseStreamText(string text)
    {
        var list = new List<Session>();
        int id = -1, pid = 0;
        string name = "";
        float volume = 1;
        bool muted = false, corked = false, inBlock = false;
        void Flush()
        {
            if (inBlock && id >= 0) list.Add(new Session(id, name, pid, volume, muted, corked));
            id = -1; pid = 0; name = ""; volume = 1; muted = false; corked = false;
        }
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var head = Regex.Match(line, @"^(?:Sink Input|Source Output) #(\d+)");
            if (head.Success) { Flush(); inBlock = true; id = int.Parse(head.Groups[1].Value); continue; }
            if (!inBlock) continue;
            if (line.StartsWith("Mute:", StringComparison.Ordinal)) muted = line.Contains("yes");
            else if (line.StartsWith("Corked:", StringComparison.Ordinal)) corked = line.Contains("yes");
            else if (line.StartsWith("Volume:", StringComparison.Ordinal) && !line.Contains("Base"))
            {
                var m = Regex.Match(line, @"(\d+)%");
                if (m.Success) volume = int.Parse(m.Groups[1].Value) / 100f;
            }
            else if (line.StartsWith("application.name =", StringComparison.Ordinal))
                name = Unquote(line[(line.IndexOf('=') + 1)..]);
            else if (line.StartsWith("application.process.id =", StringComparison.Ordinal))
                int.TryParse(Unquote(line[(line.IndexOf('=') + 1)..]), out pid);
            else if (line.StartsWith("application.process.binary =", StringComparison.Ordinal) && name.Length == 0)
                name = Unquote(line[(line.IndexOf('=') + 1)..]);
        }
        Flush();
        return list;
    }

    private static string Unquote(string s) => s.Trim().Trim('"');

    private static List<Session> ListStreams(string kind)
    {
        if (!LinuxEnv.Has("pactl")) return [];
        var r = LinuxEnv.Run("pactl", ["list", kind], 4000);
        return r.Ok ? ParseStreamText(r.Out) : [];
    }

    /// <summary>The sink-input of the player app (by its MPRIS name; see <see cref="AudioMatch"/>).</summary>
    private Session? FindSession(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return null;
        Session? best = null;
        int bestScore = 0;
        foreach (var s in SinkInputs())
        {
            if (s.Pid == Environment.ProcessId) continue;
            int score = AudioMatch.Score(appId, s.Name, s.Pid > 0 ? Native.PackageFamilyOf(s.Pid) : null);
            if (score == 0) continue;
            if (!s.Corked) score += 1;   // the one actually making sound
            if (score > bestScore) { best = s; bestScore = score; }
        }
        return best;
    }

    public (float Volume, bool PerApp) GetVolume(string appId)
    {
        var s = FindSession(appId);
        return s != null ? (s.Volume, true) : (Master, false);
    }

    /// <summary>App's own output: is it there, is it muted, how loud right now (the shared
    /// monitor level, only if the capture already runs — asking must not open it).</summary>
    public (bool Found, bool Muted, float Peak) AppState(string app)
    {
        var s = FindSession(app);
        return s == null ? (false, false, 0) : (true, s.Muted, PeakIfCapturing);
    }

    public bool ToggleAppMute(string app)
    {
        var s = FindSession(app);
        if (s == null) return false;
        LinuxEnv.Run("pactl", ["set-sink-input-mute", s.Id.ToString(), "toggle"], 3000);
        InvalidateSessions();
        return !s.Muted;
    }

    /// <summary>
    /// Programs that have a live microphone stream open right now.
    /// This is the real signal for "Discord is in a voice channel".
    /// </summary>
    public HashSet<string> AppsRecording()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in ListStreams("source-outputs"))
        {
            if (s.Corked || s.Pid == Environment.ProcessId) continue;
            if (s.Name.Length > 0 && !s.Name.Equals("parec", StringComparison.OrdinalIgnoreCase))
                names.Add(s.Name);
        }
        return names;
    }

    // The microphone state is a pure cache read with NO side effects (the same
    // rule as on Windows, where probing it kept tripping antivirus): reading
    // MicMuted never runs pactl; only an explicit press or refresh does.
    private int _micMutedState = -1;   // -1 unknown, 0 on, 1 muted
    private long _micMutedAt;
    private int _micBusy;
    private readonly object _micLock = new();

    /// <summary>Default microphone mute (affects every app). Pure cache: reading it
    /// never touches the microphone; null = not read yet. Setting it applies in the background.</summary>
    public bool? MicMuted
    {
        get
        {
            int state = Volatile.Read(ref _micMutedState);
            return state < 0 ? null : state == 1;
        }
        set
        {
            if (!value.HasValue) return;
            Volatile.Write(ref _micMutedState, value.Value ? 1 : 0);
            Volatile.Write(ref _micMutedAt, Environment.TickCount64);
            bool muted = value.Value;
            _ = Task.Run(() => ApplyMicMuted(muted));
        }
    }

    /// <summary>Explicitly re-read the mute state in the background (call pill only). Throttled, single-flight.</summary>
    public void RequestMicMutedRefresh()
    {
        if (Environment.TickCount64 - Volatile.Read(ref _micMutedAt) <= 3000) return;
        if (Interlocked.Exchange(ref _micBusy, 1) != 0) return;
        _ = Task.Run(() =>
        {
            try { lock (_micLock) ReadMicMuted(); }
            finally { Volatile.Write(ref _micBusy, 0); }
        });
    }

    /// <summary>The mute button: read the real state and flip it, all in the background.</summary>
    public void ToggleMicMuted()
    {
        int known = Volatile.Read(ref _micMutedState);
        if (known >= 0) Volatile.Write(ref _micMutedState, known == 1 ? 0 : 1);
        _ = Task.Run(() =>
        {
            lock (_micLock)
            {
                bool? now = ReadMicMuted();
                if (now.HasValue) ApplyMicMutedLocked(!now.Value);
            }
        });
    }

    private void ApplyMicMuted(bool muted) { lock (_micLock) ApplyMicMutedLocked(muted); }

    private void ApplyMicMutedLocked(bool muted)
    {
        if (LinuxEnv.Has("pactl"))
            LinuxEnv.Run("pactl", ["set-source-mute", "@DEFAULT_SOURCE@", muted ? "1" : "0"], 3000);
        else if (LinuxEnv.Has("wpctl"))
            LinuxEnv.Run("wpctl", ["set-mute", "@DEFAULT_AUDIO_SOURCE@", muted ? "1" : "0"], 3000);
        Volatile.Write(ref _micMutedState, muted ? 1 : 0);
        Volatile.Write(ref _micMutedAt, Environment.TickCount64);
    }

    private bool? ReadMicMuted()
    {
        bool? muted = null;
        if (LinuxEnv.Has("pactl"))
        {
            var r = LinuxEnv.Run("pactl", ["get-source-mute", "@DEFAULT_SOURCE@"], 3000);
            if (r.Ok) muted = r.Out.Contains("yes", StringComparison.OrdinalIgnoreCase);
        }
        else if (LinuxEnv.Has("wpctl"))
        {
            var r = LinuxEnv.Run("wpctl", ["get-volume", "@DEFAULT_AUDIO_SOURCE@"], 3000);
            if (r.Ok) muted = r.Out.Contains("MUTED", StringComparison.OrdinalIgnoreCase);
        }
        if (muted.HasValue) Volatile.Write(ref _micMutedState, muted.Value ? 1 : 0);
        Volatile.Write(ref _micMutedAt, Environment.TickCount64);
        return muted;
    }

    public sealed record AppSound(string Name, float Volume, bool Muted);

    /// <summary>Programs with their own sound right now (one row per program, at most eight).</summary>
    public List<AppSound> AppSounds()
    {
        var result = new List<AppSound>();
        foreach (var s in SinkInputs())
        {
            if (s.Pid == Environment.ProcessId || s.Name.Length == 0) continue;
            if (result.Any(r => r.Name.Equals(s.Name, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(new AppSound(s.Name, s.Volume, s.Muted));
            if (result.Count >= 8) break;
        }
        return result;
    }

    public void SetAppVolume(string name, float value)
    {
        value = Math.Clamp(value, 0f, 1f);
        foreach (var s in SinkInputs())
            if (s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                LinuxEnv.Run("pactl", ["set-sink-input-volume", s.Id.ToString(),
                    ((int)Math.Round(value * 100)).ToString(CultureInfo.InvariantCulture) + "%"], 3000);
        InvalidateSessions();
    }

    public void ToggleAppSoundMute(string name)
    {
        bool? to = null;
        foreach (var s in SinkInputs())
        {
            if (!s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            to ??= !s.Muted;
            LinuxEnv.Run("pactl", ["set-sink-input-mute", s.Id.ToString(), to.Value ? "1" : "0"], 3000);
        }
        InvalidateSessions();
    }

    // ------------------------------------------------------------------ master

    private (float Volume, bool Muted)? _masterCache;
    private long _masterAt;
    private int _masterBusy;

    /// <summary>Same stale-while-revalidate as the sessions: UI callers never wait on pactl.</summary>
    private (float Volume, bool Muted) ReadMaster()
    {
        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _masterAt) >= 500
            && Interlocked.Exchange(ref _masterBusy, 1) == 0)
        {
            Interlocked.Exchange(ref _masterAt, now);
            _ = Task.Run(() =>
            {
                try { _masterCache = ReadMasterNow(); }
                catch { /* keep the last value */ }
                finally { Interlocked.Exchange(ref _masterBusy, 0); }
            });
        }
        return _masterCache ?? (-1, false);
    }

    private (float Volume, bool Muted) ReadMasterNow()
    {
        float volume = -1;
        bool muted = false;
        if (LinuxEnv.Has("pactl"))
        {
            var v = LinuxEnv.Run("pactl", ["get-sink-volume", "@DEFAULT_SINK@"], 3000);
            var m = Regex.Match(v.Out, @"(\d+)%");
            if (v.Ok && m.Success) volume = int.Parse(m.Groups[1].Value) / 100f;
            var mu = LinuxEnv.Run("pactl", ["get-sink-mute", "@DEFAULT_SINK@"], 3000);
            muted = mu.Ok && mu.Out.Contains("yes", StringComparison.OrdinalIgnoreCase);
        }
        else if (LinuxEnv.Has("wpctl"))
        {
            var v = LinuxEnv.Run("wpctl", ["get-volume", "@DEFAULT_AUDIO_SINK@"], 3000);
            var m = Regex.Match(v.Out, @"Volume:\s*([0-9.]+)");
            if (v.Ok && m.Success) volume = float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            muted = v.Out.Contains("MUTED", StringComparison.OrdinalIgnoreCase);
        }
        return (volume, muted);
    }

    /// <summary>The volume of the speakers (0..1); -1 when there are none.</summary>
    public float Master
    {
        get => ReadMaster().Volume;
        set
        {
            value = Math.Clamp(value, 0f, 1f);
            _masterCache = (value, _masterCache?.Muted ?? false);   // the slider shows it now
            _ = Task.Run(() =>
            {
                if (LinuxEnv.Has("pactl"))
                    LinuxEnv.Run("pactl", ["set-sink-volume", "@DEFAULT_SINK@",
                        ((int)Math.Round(value * 100)).ToString(CultureInfo.InvariantCulture) + "%"], 3000);
                else if (LinuxEnv.Has("wpctl"))
                    LinuxEnv.Run("wpctl", ["set-volume", "@DEFAULT_AUDIO_SINK@",
                        value.ToString("0.00", CultureInfo.InvariantCulture)], 3000);
                Interlocked.Exchange(ref _masterAt, 0);
            });
        }
    }

    public bool MasterMuted
    {
        get => ReadMaster().Muted;
        set
        {
            _ = Task.Run(() =>
            {
                if (LinuxEnv.Has("pactl"))
                    LinuxEnv.Run("pactl", ["set-sink-mute", "@DEFAULT_SINK@", value ? "1" : "0"], 3000);
                else if (LinuxEnv.Has("wpctl"))
                    LinuxEnv.Run("wpctl", ["set-mute", "@DEFAULT_AUDIO_SINK@", value ? "1" : "0"], 3000);
                Interlocked.Exchange(ref _masterAt, 0);
            });
        }
    }

    public void SetVolume(string appId, float value)
    {
        value = Math.Clamp(value, 0f, 1f);
        var s = FindSession(appId);   // cache read, never blocks
        if (s != null)
        {
            int id = s.Id;
            _ = Task.Run(() =>
            {
                LinuxEnv.Run("pactl", ["set-sink-input-volume", id.ToString(),
                    ((int)Math.Round(value * 100)).ToString(CultureInfo.InvariantCulture) + "%"], 3000);
                InvalidateSessions();
            });
        }
        else Master = value;
    }
}

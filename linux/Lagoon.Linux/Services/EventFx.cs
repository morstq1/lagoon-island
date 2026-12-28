using System.Diagnostics;
using System.IO;

namespace Lagoon.Services;

/// <summary>Island moments the user can attach their own sound/animation to.</summary>
public enum IslandEvent
{
    BatteryFull,
    ChargerPlugged,
    DownloadDone,
    DiscordCall,
    Notification,
    TimerDone,
    UpdateReady,
}

/// <summary>
/// What happens on one <see cref="IslandEvent"/>: a sound and an island animation.
/// Plain data on purpose — it serializes into settings as-is, keyed by the event name.
/// </summary>
public sealed class EventFxChoice
{
    public bool Enabled { get; set; } = true;

    /// <summary>"none" / "default" / "chime" / "pop" / "ding" / "soft" / "drop" (built in,
    /// synthesized by <see cref="EventFx.PlaySound"/>), or a path to the user's own
    /// .wav / .mp3 file.</summary>
    public string Sound { get; set; } = "default";

    /// <summary>"none" / "pulse" / "wave" / "flash" / "jump" / "shake" — played by the
    /// island UI, this model only carries the choice.</summary>
    public string Animation { get; set; } = "pulse";

    public EventFxChoice Clone() => new()
    {
        Enabled = Enabled,
        Sound = Sound,
        Animation = Animation,
    };
}

/// <summary>
/// Per-event sound/animation choices: the defaults, a forgiving lookup over whatever
/// map settings hold, and sound playback. Built-in sounds are short synthesized tones
/// (generated WAV, no audio assets to ship); on Linux they are written once to a temp
/// file and played with whatever player the system has — paplay (PulseAudio/PipeWire),
/// aplay (ALSA), ffplay or mpv — always as a fixed argv, never through a shell.
/// The user's own file goes through the same players (.mp3 prefers ffplay/mpv: paplay
/// only plays it with a new enough libsndfile). Playback never throws: no player, a
/// missing file or a broken device is logged and the island carries on silently;
/// <see cref="PlaySound"/> says honestly whether anything was actually started.
/// </summary>
public static class EventFx
{
    /// <summary>Built-in sound names, for a settings picker ("none" first).</summary>
    public static readonly string[] Sounds = ["none", "default", "chime", "pop", "ding", "soft", "drop"];

    /// <summary>Animation names, for a settings picker ("none" first).</summary>
    public static readonly string[] Animations = ["none", "pulse", "wave", "flash", "jump", "shake"];

    /// <summary>
    /// Sensible defaults for every event, keyed by event name. A fresh map with fresh
    /// choices on every call — callers may mutate it freely (that is the settings map).
    /// </summary>
    public static Dictionary<string, EventFxChoice> Defaults() => new()
    {
        [nameof(IslandEvent.BatteryFull)] = new() { Sound = "chime", Animation = "pulse" },
        [nameof(IslandEvent.ChargerPlugged)] = new() { Sound = "pop", Animation = "pulse" },
        [nameof(IslandEvent.DownloadDone)] = new() { Sound = "ding", Animation = "wave" },
        [nameof(IslandEvent.DiscordCall)] = new() { Sound = "default", Animation = "flash" },
        [nameof(IslandEvent.Notification)] = new() { Sound = "drop", Animation = "pulse" },
        [nameof(IslandEvent.TimerDone)] = new() { Sound = "ding", Animation = "jump" },
        [nameof(IslandEvent.UpdateReady)] = new() { Sound = "chime", Animation = "wave" },
    };

    /// <summary>
    /// The choice for <paramref name="e"/> from a settings map. Missing key, a null
    /// entry or even a null map all fall back to that event's default, so a settings
    /// file from an older version (fewer events) just works. Always a copy: the UI
    /// may mutate the result freely and put it back with
    /// <c>map[e.ToString()] = choice</c> — until it does, the map is untouched.
    /// </summary>
    public static EventFxChoice For(Dictionary<string, EventFxChoice>? map, IslandEvent e)
    {
        if (map is not null
            && map.TryGetValue(e.ToString(), out var choice)
            && choice is not null)
            return choice.Clone();
        return Defaults()[e.ToString()];
    }

    /// <summary>Look the event up and play its sound (when enabled). Returns the choice
    /// so the caller can run its <see cref="EventFxChoice.Animation"/> on the island.</summary>
    public static EventFxChoice Play(Dictionary<string, EventFxChoice>? map, IslandEvent e)
    {
        var choice = For(map, e);
        PlaySound(choice);
        return choice;
    }

    /// <summary>
    /// Play a choice's sound. Disabled, "none" and empty are silent no-ops (true:
    /// nothing was supposed to sound); a built-in name plays its synthesized tone;
    /// anything else is treated as a file path. False means a sound was wanted but
    /// could not be started — no player installed, or the file is gone. Never throws.
    /// </summary>
    public static bool PlaySound(EventFxChoice? choice)
    {
        try
        {
            if (choice is null || !choice.Enabled) return true;
            string sound = (choice.Sound ?? "").Trim();
            if (sound.Length == 0 || sound.Equals("none", StringComparison.OrdinalIgnoreCase))
                return true;

            if (IsBuiltInSound(sound))
            {
                var wav = SynthesizeWav(sound.ToLowerInvariant());
                if (wav is null) return true;
                string? file = BuiltInFile(sound.ToLowerInvariant(), wav);
                return file is not null && PlayFile(file);
            }

            if (!File.Exists(sound))
            {
                Log.Write($"EventFx: sound file not found: {sound}");
                return false;
            }
            return PlayFile(sound);
        }
        catch (Exception e)
        {
            Log.Error("EventFx.PlaySound", e);
            return false;
        }
    }

    internal static bool IsBuiltInSound(string? sound) =>
        sound is not null
        && Sounds.Any(s => s != "none" && s.Equals(sound.Trim(), StringComparison.OrdinalIgnoreCase));

    // ---- playback plumbing -------------------------------------------------
    // One short player process at a time: a new sound replaces the previous one,
    // like SoundPlayer.Play() did on Windows.

    private static readonly object Gate = new();
    private static Process? _player;

    /// <summary>The player that would play <paramref name="path"/> ("paplay", …),
    /// or null when the system has none of them — the settings UI says so honestly.</summary>
    internal static string? PlayerFor(string path)
    {
        // mp3/ogg/etc.: ffplay and mpv decode anything; paplay/aplay are wav-first
        string[] order = path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
            ? ["paplay", "aplay", "ffplay", "mpv"]
            : ["ffplay", "mpv", "paplay"];
        return order.FirstOrDefault(LinuxEnv.Has);
    }

    private static bool PlayFile(string path)
    {
        string? player = PlayerFor(path);
        if (player is null)
        {
            Log.Write("EventFx: no sound player found (paplay/aplay/ffplay/mpv)");
            return false;
        }
        var psi = new ProcessStartInfo(player)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (player == "ffplay")
        {
            psi.ArgumentList.Add("-nodisp");
            psi.ArgumentList.Add("-autoexit");
            psi.ArgumentList.Add("-loglevel");
            psi.ArgumentList.Add("quiet");
        }
        else if (player == "mpv")
        {
            psi.ArgumentList.Add("--no-video");
            psi.ArgumentList.Add("--really-quiet");
        }
        psi.ArgumentList.Add(path);

        Process? proc;
        try { proc = Process.Start(psi); }
        catch (Exception e)
        {
            Log.Write($"EventFx: cannot start {player}: {e.Message}");
            return false;
        }
        if (proc is null) return false;
        lock (Gate)
        {
            try { if (_player is { HasExited: false }) _player.Kill(); } catch { /* already gone */ }
            _player?.Dispose();
            _player = proc;
        }
        // drain the pipes so a chatty player never blocks on a full buffer
        _ = Task.Run(() =>
        {
            try { proc.StandardOutput.ReadToEnd(); proc.StandardError.ReadToEnd(); } catch { /* killed */ }
        });
        return true;
    }

    /// <summary>The synthesized tone as a temp .wav, written once and reused.</summary>
    private static string? BuiltInFile(string name, byte[] wav)
    {
        try
        {
            string file = Path.Combine(Path.GetTempPath(), $"lagoon-eventfx-{name}.wav");
            if (!File.Exists(file) || new FileInfo(file).Length != wav.Length)
                File.WriteAllBytes(file, wav);
            return file;
        }
        catch (Exception e)
        {
            Log.Error("EventFx.BuiltInFile", e);
            return null;
        }
    }

    // ---- built-in tone synthesis ------------------------------------------
    // 16-bit mono PCM at 22050 Hz. Each sound is a few sine notes with a short
    // attack (no click) and an exponential decay; chime/ding add a quiet harmonic.

    private const int SampleRate = 22050;

    private readonly record struct Note(double FromHz, double ToHz, double Seconds, double Volume, double Harmonic);

    private static Note[]? NotesFor(string sound) => sound switch
    {
        "default" => [new(880, 880, 0.10, 0.50, 0.0), new(1318.5, 1318.5, 0.16, 0.50, 0.0)],
        "chime" =>
        [
            new(1318.5, 1318.5, 0.14, 0.45, 0.35),
            new(1568, 1568, 0.14, 0.45, 0.35),
            new(2093, 2093, 0.34, 0.45, 0.35),
        ],
        "pop" => [new(420, 940, 0.09, 0.60, 0.0)],
        "ding" => [new(1568, 1568, 0.55, 0.55, 0.30)],
        "soft" => [new(659.3, 659.3, 0.14, 0.28, 0.0), new(880, 880, 0.22, 0.28, 0.0)],
        // «Капля»: the message sound — a soft marimba-like drop down, then a quiet
        // sparkle up. Short, low volume, no system sound, synthesized in memory.
        "drop" => [new(1046.5, 784, 0.12, 0.30, 0.25), new(1318.5, 1318.5, 0.20, 0.24, 0.20)],
        _ => null,
    };

    /// <summary>The synthesized WAV for a built-in sound name, or <c>null</c> for
    /// "none"/unknown names. Pure — kept internal for tests.</summary>
    internal static byte[]? SynthesizeWav(string? sound)
    {
        if (sound is null) return null;
        var notes = NotesFor(sound.Trim().ToLowerInvariant());
        if (notes is null) return null;

        int totalSamples = notes.Sum(n => (int)(n.Seconds * SampleRate));
        var pcm = new short[totalSamples];
        int offset = 0;
        foreach (var note in notes)
        {
            int count = (int)(note.Seconds * SampleRate);
            double phase = 0;
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / count;
                double hz = note.FromHz + (note.ToHz - note.FromHz) * t;
                phase += 2 * Math.PI * hz / SampleRate;
                double attack = Math.Min(1, i / (0.005 * SampleRate)); // 5 ms ramp, no click
                double decay = Math.Exp(-3.0 * t);
                double value = Math.Sin(phase) + note.Harmonic * Math.Sin(2 * phase);
                value /= 1 + note.Harmonic;
                pcm[offset + i] = (short)Math.Clamp(
                    value * attack * decay * note.Volume * short.MaxValue,
                    short.MinValue, short.MaxValue);
            }
            offset += count;
        }
        return WrapWav(pcm);
    }

    /// <summary>Canonical 44-byte RIFF/WAVE header around 16-bit mono PCM.</summary>
    private static byte[] WrapWav(short[] pcm)
    {
        using var stream = new MemoryStream(44 + pcm.Length * 2);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + pcm.Length * 2);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);                 // fmt chunk size
        writer.Write((short)1);           // PCM
        writer.Write((short)1);           // mono
        writer.Write(SampleRate);
        writer.Write(SampleRate * 2);     // byte rate
        writer.Write((short)2);           // block align
        writer.Write((short)16);          // bits per sample
        writer.Write("data"u8);
        writer.Write(pcm.Length * 2);
        foreach (short sample in pcm) writer.Write(sample);
        writer.Flush();
        return stream.ToArray();
    }
}

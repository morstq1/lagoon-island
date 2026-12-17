using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Media;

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

    /// <summary>"none" / "default" / "chime" / "pop" / "ding" / "soft" (built in,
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
/// (generated WAV in memory, played with <see cref="SoundPlayer"/>) — no audio assets
/// to ship and nothing to load from disk. The user's own .wav also goes through
/// <see cref="SoundPlayer"/>; .mp3 goes through WPF <see cref="MediaPlayer"/> on the
/// UI dispatcher. Playback never throws: a missing file or a broken device is logged
/// and the island carries on silently.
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
    /// Play a choice's sound. Disabled, "none" and empty are silent no-ops; a built-in
    /// name plays its synthesized tone; anything else is treated as a file path
    /// (.wav via <see cref="SoundPlayer"/>, .mp3 and friends via <see cref="MediaPlayer"/>).
    /// Never throws.
    /// </summary>
    public static void PlaySound(EventFxChoice? choice)
    {
        try
        {
            if (choice is null || !choice.Enabled) return;
            string sound = (choice.Sound ?? "").Trim();
            if (sound.Length == 0 || sound.Equals("none", StringComparison.OrdinalIgnoreCase))
                return;

            if (IsBuiltInSound(sound))
            {
                var wav = SynthesizeWav(sound.ToLowerInvariant());
                if (wav is not null) PlayWavBytes(wav);
                return;
            }

            if (!File.Exists(sound))
            {
                Log.Write($"EventFx: sound file not found: {sound}");
                return;
            }
            if (sound.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                PlayWavFile(sound);
            else
                PlayMediaFile(sound);
        }
        catch (Exception e)
        {
            Log.Error("EventFx.PlaySound", e);
        }
    }

    internal static bool IsBuiltInSound(string? sound) =>
        sound is not null
        && Sounds.Any(s => s != "none" && s.Equals(sound.Trim(), StringComparison.OrdinalIgnoreCase));

    // ---- playback plumbing -------------------------------------------------
    // SoundPlayer.Play() is asynchronous and needs its stream/player alive until the
    // tone ends, so the last one is kept here and the previous disposed on replace.

    private static readonly object Gate = new();
    private static SoundPlayer? _player;
    private static MemoryStream? _playerStream;
    private static MediaPlayer? _media;

    private static void PlayWavBytes(byte[] wav)
    {
        var stream = new MemoryStream(wav);
        var player = new SoundPlayer(stream);
        lock (Gate)
        {
            _player?.Dispose();
            _playerStream?.Dispose();
            _player = player;
            _playerStream = stream;
        }
        player.Play();
    }

    private static void PlayWavFile(string path)
    {
        var player = new SoundPlayer(path);
        lock (Gate)
        {
            _player?.Dispose();
            _playerStream?.Dispose();
            _player = player;
            _playerStream = null;
        }
        player.Play();
    }

    private static void PlayMediaFile(string path)
    {
        // MediaPlayer belongs to a Dispatcher; use the app's when there is one.
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => PlayMediaFile(path));
            return;
        }
        var media = new MediaPlayer();
        lock (Gate)
        {
            _media?.Close();
            _media = media;
        }
        media.MediaEnded += (_, _) => { lock (Gate) { if (_media == media) _media = null; } media.Close(); };
        media.MediaFailed += (_, args) =>
        {
            Log.Write($"EventFx: cannot play {path}: {args.ErrorException?.Message}");
            lock (Gate) { if (_media == media) _media = null; }
            media.Close();
        };
        media.Open(new Uri(path, UriKind.Absolute));
        media.Play();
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

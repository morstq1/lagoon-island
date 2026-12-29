using System.IO;
using System.Net.Http;
using Avalonia.Media.Imaging;

namespace Lagoon.Services;

public sealed record MediaSnapshot(
    string Title,
    string Artist,
    string SourceApp,
    string AppId,
    Bitmap? Art,
    bool IsPlaying,
    TimeSpan Position,
    DateTimeOffset PositionUpdatedAt,
    TimeSpan Duration)
{
    /// <summary>The album, when the player tells it (lyrics are found more exactly with it).</summary>
    public string Album { get; init; } = "";

    public TimeSpan CurrentPosition
    {
        get
        {
            var pos = Position;
            if (IsPlaying && PositionUpdatedAt != default)
                pos += DateTimeOffset.Now - PositionUpdatedAt;
            if (pos < TimeSpan.Zero) pos = TimeSpan.Zero;
            if (Duration > TimeSpan.Zero && pos > Duration) pos = Duration;
            return pos;
        }
    }
}

/// <summary>Repeat mode, MPRIS LoopStatus in the island's words (Windows.Media's enum on Windows).</summary>
public enum MediaRepeatMode { None, List, Track }

/// <summary>
/// Reads "now playing" from any app that speaks MPRIS (Spotify, Яндекс Музыка,
/// VLC, mpv, browsers…) through playerctl, and controls playback the same way.
/// playerctl is an external tool: without it Ready=false and <see cref="Hint"/>
/// says what to install; the legacy window-title players still work.
/// </summary>
public sealed class MediaService
{
    private readonly object _lock = new();
    private Timer? _poll;
    private int _polling;   // 0/1, Interlocked: Refresh runs on background threads only

    private string _title = "", _artist = "", _source = "", _appId = "", _album = "", _artUrl = "";
    private LegacyPlayers.Track? _legacy;
    private Bitmap? _art;
    private bool _playing, _hasSession;
    private TimeSpan _position, _duration;
    private DateTimeOffset _positionAt;
    private List<(string AppId, string Name, bool Playing)> _sessions = [];

    public event Action? Changed;

    /// <summary>A session the user picked: followed even while another one plays (until it goes away).</summary>
    private string _chosen = "";

    /// <summary>Every MPRIS player now: its name, a name to show, whether it plays.</summary>
    public IReadOnlyList<(string AppId, string Name, bool Playing)> Sessions()
    {
        lock (_lock) return _sessions.ToList();
    }

    /// <summary>Follow this player's session (the widget's switcher).</summary>
    public void Choose(string appId)
    {
        _chosen = appId;
        RefreshSoon();
    }

    /// <summary>The next session after the one shown (wraps around).</summary>
    public void ChooseNext()
    {
        var next = PlayerPick.Next(Sessions().Select(s => (s.AppId, s.Playing)).ToList(), _appId);
        if (next != null) Choose(next);
    }

    /// <summary>The player whose session is shown now.</summary>
    public string CurrentAppId => _appId;

    public MediaSnapshot? Current
    {
        get
        {
            lock (_lock)
            {
                if (!_hasSession)
                {
                    var l = _legacy;
                    return l == null ? null
                        : new MediaSnapshot(l.Title, l.Artist, L.T(l.App), l.App, null, l.Playing,
                            TimeSpan.Zero, default, TimeSpan.Zero);
                }
                return new MediaSnapshot(_title, _artist, _source, _appId, _art, _playing, _position, _positionAt, _duration) { Album = _album };
            }
        }
    }

    /// <summary>playerctl is there (false: MPRIS reading is not available, legacy players only).</summary>
    public bool Ready => LinuxEnv.Has("playerctl");

    public string? Hint => Ready ? null : LinuxEnv.Hint("playerctl", "playerctl");

    public Task InitAsync()
    {
        _poll ??= new Timer(_ => Refresh(), null, 0, 1000);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Call ~once a second: refreshes MPRIS and picks up title-only players when nothing
    /// modern plays. The work itself (playerctl over D-Bus, up to its 4 s timeout) runs on a
    /// background thread — this is called from the island's UI tick, and a hung playerctl
    /// there froze the whole island (clock included) for seconds at a time on GNOME.
    /// </summary>
    public void PollLegacy() => RefreshSoon();

    private void RefreshSoon() => _ = Task.Run(Refresh);

    private sealed record Row(string Player, string Status, string Title, string Artist, string Album,
        long PositionUs, long LengthUs, string ArtUrl, string Loop);

    private List<Row> ReadRows()
    {
        var rows = new List<Row>();
        if (!Ready) return rows;
        var r = LinuxEnv.Run("playerctl",
            ["-a", "metadata", "--format",
             "{{playerName}}\t{{status}}\t{{title}}\t{{artist}}\t{{album}}\t{{position}}\t{{mpris:length}}\t{{mpris:artUrl}}\t{{loop}}"],
            4000);
        if (!r.Ok) return rows;
        foreach (var line in r.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = line.Split('\t');
            if (f.Length < 9) continue;
            long.TryParse(f[5], out long pos);
            long.TryParse(f[6], out long len);
            rows.Add(new Row(f[0], f[1], f[2], f[3], f[4], pos, len, f[7], f[8]));
        }
        return rows;
    }

    private void Refresh()
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1) return;
        try
        {
            var rows = ReadRows();
            bool changed = false;
            lock (_lock)
            {
                _sessions = rows.Select(r => (r.Player, PrettyAppName(r.Player), r.Status == "Playing")).ToList();
                if (_chosen.Length > 0 && rows.All(r => r.Player != _chosen)) _chosen = "";
                var row = (_chosen.Length > 0 ? rows.FirstOrDefault(r => r.Player == _chosen) : null)
                    ?? rows.FirstOrDefault(r => r.Status == "Playing")
                    ?? rows.FirstOrDefault(r => r.Player == _appId)
                    ?? rows.FirstOrDefault();
                if (row == null)
                {
                    if (_hasSession) { _hasSession = false; _appId = ""; changed = true; }
                }
                else
                {
                    var pos = TimeSpan.FromMicroseconds(row.PositionUs);
                    bool trackChanged = row.Player != _appId || row.Title != _title || row.Artist != _artist;
                    changed = trackChanged || (row.Status == "Playing") != _playing || !_hasSession
                        || Math.Abs((pos - CurrentPositionLocked()).TotalSeconds) > 2;
                    _hasSession = true;
                    _appId = row.Player;
                    _source = PrettyAppName(row.Player);
                    _title = row.Title;
                    _artist = row.Artist;
                    _album = row.Album;
                    _playing = row.Status == "Playing";
                    _position = pos;
                    _positionAt = DateTimeOffset.Now;
                    _duration = TimeSpan.FromMicroseconds(row.LengthUs);
                    _repeat = row.Loop switch { "Playlist" => MediaRepeatMode.List, "Track" => MediaRepeatMode.Track, _ => MediaRepeatMode.None };
                    _canRepeat = true;
                    if (row.ArtUrl != _artUrl)
                    {
                        _artUrl = row.ArtUrl;
                        _art = null;
                        if (row.ArtUrl.Length > 0) _ = LoadArtAsync(row.ArtUrl);
                    }
                    _legacy = null;
                }
            }
            if (!_hasSession)
            {
                var now = LegacyPlayers.Detect();
                if (now != _legacy) { _legacy = now; changed = true; }
            }
            if (changed) Changed?.Invoke();
        }
        catch (Exception ex) { Log.Error("media: refresh", ex); }
        finally { Interlocked.Exchange(ref _polling, 0); }
    }

    private TimeSpan CurrentPositionLocked()
    {
        var pos = _position;
        if (_playing && _positionAt != default) pos += DateTimeOffset.Now - _positionAt;
        return pos;
    }

    /// <summary>Diagnostics: what the player reports right now, untouched.</summary>
    public string RawTimeline()
    {
        lock (_lock)
        {
            if (!_hasSession) return "no session";
            return $"app={_appId} pos={_position.TotalSeconds:0.000} dur={_duration.TotalSeconds:0.0} updated={(DateTimeOffset.Now - _positionAt).TotalSeconds:0.000}s ago";
        }
    }

    private MediaRepeatMode? _repeat;
    private bool _canRepeat;

    /// <summary>The player's repeat mode (null when it doesn't tell) and whether it lets us change it.</summary>
    public MediaRepeatMode? Repeat { get { lock (_lock) return _hasSession ? _repeat : null; } }
    public bool CanRepeat { get { lock (_lock) return _hasSession && _canRepeat; } }

    /// <summary>Off → whole list → this track → off. Players that don't support it simply ignore the request.</summary>
    public async Task CycleRepeat()
    {
        var next = _repeat switch
        {
            MediaRepeatMode.List => MediaRepeatMode.Track,
            MediaRepeatMode.Track => MediaRepeatMode.None,
            _ => MediaRepeatMode.List,
        };
        var arg = next switch { MediaRepeatMode.List => "Playlist", MediaRepeatMode.Track => "Track", _ => "None" };
        var r = await Command("loop", arg);
        if (r) { lock (_lock) _repeat = next; Changed?.Invoke(); }
    }

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    private async Task LoadArtAsync(string url)
    {
        try
        {
            Bitmap? bmp = null;
            if (url.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                var path = Uri.UnescapeDataString(url[7..]);
                if (File.Exists(path)) bmp = new Bitmap(path);
            }
            else if (url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                var bytes = await Http.GetByteArrayAsync(url);
                bmp = new Bitmap(new MemoryStream(bytes));
            }
            if (bmp == null) return;
            lock (_lock) { if (_artUrl != url) return; _art = bmp; }
            Changed?.Invoke();
        }
        catch { /* no cover */ }
    }

    private async Task<bool> Command(params string[] args)
    {
        if (!Ready || _appId.Length == 0) return false;
        var all = new List<string> { "-p", _appId };
        all.AddRange(args);
        var r = await LinuxEnv.RunAsync("playerctl", all, 4000);
        if (!r.Ok) Log.Write("media: playerctl " + string.Join(' ', args) + ": " + r.Err.Trim());
        Refresh();
        return r.Ok;
    }

    public async Task TogglePlayPause()
    {
        if (_hasSession) await Command("play-pause");
        else if (_legacy != null) LegacyPlayers.PlayPause(_legacy);
    }

    public async Task Next()
    {
        if (_hasSession) await Command("next");
        else if (_legacy != null) LegacyPlayers.Next(_legacy);
    }

    public async Task Previous()
    {
        if (_hasSession) await Command("previous");
        else if (_legacy != null) LegacyPlayers.Previous(_legacy);
    }

    /// <summary>Lagoon's own player: MPRIS can't move it, so a seek goes to it directly.</summary>
    public Func<TimeSpan, bool>? OwnSeek { get; set; }

    public async Task Seek(TimeSpan position)
    {
        if (_hasSession && IsOwn(_appId))
        {
            if (OwnSeek?.Invoke(position) != true) return;
            lock (_lock) { _position = position; _positionAt = DateTimeOffset.Now; }
            Changed?.Invoke();
            return;
        }
        if (_hasSession)
            await Command("position", position.TotalSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>The service open in Lagoon's own player window.</summary>
    public static string WebPlayerName { get; set; } = "";

    /// <summary>Pause whatever is playing (the sleep timer); nothing starts again by itself.</summary>
    public async Task PauseCurrent()
    {
        if (_hasSession) await Command("pause");
        else if (_legacy != null) LegacyPlayers.PlayPause(_legacy);
    }

    /// <summary>Pause this player's session, whichever one the island shows.</summary>
    public async Task Pause(string appId)
    {
        if (!Ready) return;
        await LinuxEnv.RunAsync("playerctl", ["-p", appId, "pause"], 4000);
        Refresh();
    }

    /// <summary>The session of Lagoon's own player (radio, files).</summary>
    public static bool IsOwn(string aumid) => aumid.Contains("Lagoon", StringComparison.OrdinalIgnoreCase);

    public static string PrettyAppName(string aumid)
    {
        if (string.IsNullOrEmpty(aumid)) return "";
        if (IsOwn(aumid)) return "Lagoon";
        if (aumid.Contains("yandex", StringComparison.OrdinalIgnoreCase) && aumid.Contains("music", StringComparison.OrdinalIgnoreCase))
            return L.T("Яндекс Музыка");
        var name = aumid;
        // MPRIS names carry an instance suffix: "firefox.instance_1_42", "chromium.instance123"
        var dot = name.IndexOf(".instance", StringComparison.OrdinalIgnoreCase);
        if (dot > 0) name = name[..dot];
        var bang = name.LastIndexOf('!');
        if (bang >= 0) name = name[(bang + 1)..];
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        name = name.Replace("App", "", StringComparison.Ordinal).Trim();
        if (name.Length == 0) return "";
        if (name.Length >= 12 && name.All(Uri.IsHexDigit)) return L.T("Браузер");
        return name.ToLowerInvariant() switch
        {
            "spotify" => "Spotify",
            "firefox" or "librewolf" or "waterfox" or "zen" or "floorp" => "Firefox",
            "chromium" or "chrome" or "google-chrome" => "Chrome",
            "vlc" => "VLC",
            "mpv" => "mpv",
            "telegram" or "telegramdesktop" => "Telegram",
            "discord" => "Discord",
            "audacious" => "Audacious",
            "qmmp" => "Qmmp",
            "deadbeef" => "DeaDBeeF",
            "rhythmbox" => "Rhythmbox",
            "elisa" => "Elisa",
            "lollypop" => "Lollypop",
            "clementine" or "strawberry" => char.ToUpper(name[0]) + name[1..],
            _ => char.ToUpper(name[0]) + name[1..],
        };
    }
}

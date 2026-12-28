using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Lagoon.Services;

/// <summary>What Lagoon itself can play: the services' own sites, internet radio and the user's files.</summary>
public static class MusicPlayers
{
    /// <summary>A source in the Music tab; a site has an address and a search address ({0} = the escaped query) and the page of the user's playlists.</summary>
    public sealed record Player(string Id, string Name, string Home = "", string Search = "", string Playlists = "")
    {
        public bool IsSite => Home.Length > 0;
        public override string ToString() => L.T(Name);
    }

    public static readonly Player[] All =
    [
        new("ytmusic", "YouTube Music", "https://music.youtube.com/", "https://music.youtube.com/search?q={0}", "https://music.youtube.com/library/playlists"),
        new("youtube", "YouTube", "https://www.youtube.com/", "https://www.youtube.com/results?search_query={0}", "https://www.youtube.com/feed/playlists"),
        new("spotify", "Spotify", "https://open.spotify.com/", "https://open.spotify.com/search/{0}", "https://open.spotify.com/collection/playlists"),
        new("soundcloud", "SoundCloud", "https://soundcloud.com/", "https://soundcloud.com/search?q={0}", "https://soundcloud.com/you/sets"),
        new("deezer", "Deezer", "https://www.deezer.com/", "https://www.deezer.com/search/{0}", "https://www.deezer.com/profile/me/playlists"),
        new("apple", "Apple Music", "https://music.apple.com/", "https://music.apple.com/search?term={0}", "https://music.apple.com/library/all-playlists"),
        // Yandex and VK have no public player API for other programs: their own sites, signed in by the user
        new("yandex", "Яндекс Музыка", "https://music.yandex.ru/", "https://music.yandex.ru/search?text={0}", "https://music.yandex.ru/collection/playlists"),
        new("vk", "VK Музыка", "https://vk.com/music", "https://vk.com/audio?q={0}", "https://vk.com/music"),
        new("radio", "Радио"),
        new("files", "Свои файлы"),
    ];

    /// <summary>Pop-ups that stay in Lagoon: the services and their sign-in pages.</summary>
    public static readonly string[] Hosts =
    [
        "youtube.com", "spotify.com", "soundcloud.com", "deezer.com", "music.apple.com",
        "music.yandex.ru", "passport.yandex.ru", "vk.com",
        "accounts.google.com", "appleid.apple.com", "idmsa.apple.com", "www.facebook.com",
    ];

    /// <summary>The source with this id; the first one when it is unknown.</summary>
    public static Player ById(string id) => All.FirstOrDefault(p => p.Id == id) ?? All[0];

    /// <summary>The folders inside the music folder that hold music: its playlists.</summary>
    public static List<string> FindFolders(string folder) =>
        FindFiles(folder, "", 5000).Select(f => Path.GetDirectoryName(f)!).Distinct().Where(d => d != folder.TrimEnd('\\', '/')).ToList();

    public static string AddressFor(Player site, string query) =>
        string.IsNullOrWhiteSpace(query) ? site.Home : string.Format(site.Search, Uri.EscapeDataString(query.Trim()));

    private static readonly string[] Types = [".mp3", ".m4a", ".aac", ".flac", ".wav", ".wma", ".ogg", ".opus"];

    /// <summary>The music files of a folder (and its subfolders) whose path has every word of the query.</summary>
    public static List<string> FindFiles(string folder, string query, int max = 200)
    {
        if (!Directory.Exists(folder)) return [];
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
            .Where(f => Types.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .Where(f => words.All(w => Path.GetRelativePath(folder, f).Contains(w, StringComparison.CurrentCultureIgnoreCase)))
            .Take(max).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}

/// <summary>Radio Browser: a free directory of stations (radio-browser.info), no key.</summary>
public static class RadioDirectory
{
    public sealed record Station(string Id, string Name, string Url, string Info);

    private static readonly HttpClient Http = CreateClient();
    private static string _host = "";

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        var version = typeof(RadioDirectory).Assembly.GetName().Version?.ToString(3) ?? "1";
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Lagoon/{version}");
        return http;
    }

    /// <summary>One of the directory's servers, picked through DNS as its docs ask.</summary>
    private static async Task<string> HostAsync()
    {
        if (_host.Length > 0) return _host;
        try
        {
            var all = await Dns.GetHostAddressesAsync("all.api.radio-browser.info");
            var name = (await Dns.GetHostEntryAsync(all[Random.Shared.Next(all.Length)])).HostName;
            if (name.EndsWith(".api.radio-browser.info", StringComparison.OrdinalIgnoreCase)) return _host = name;
        }
        catch (Exception ex) { Log.Write("radio: servers: " + ex.GetType().Name); }
        return _host = "de1.api.radio-browser.info";
    }

    /// <summary>An empty query gives the most listened stations.</summary>
    public static async Task<List<Station>> SearchAsync(string query)
    {
        var name = query.Trim().Length > 0 ? "&name=" + Uri.EscapeDataString(query.Trim()) : "";
        try { return Parse(await Http.GetStringAsync($"https://{await HostAsync()}/json/stations/search?limit=60&hidebroken=true&is_https=true&order=clickcount&reverse=true{name}")); }
        catch { _host = ""; throw; }   // the next search picks another server
    }

    public static List<Station> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<Station>();
        foreach (var s in doc.RootElement.EnumerateArray())
        {
            string Text(string key) => s.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
            var url = Text("url_resolved");
            var name = Text("name");
            if (name.Length == 0 || !SafeShell.IsWebUrl(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) continue;
            // SomaFM's terms don't allow other programs to play its streams
            if ((name + url + Text("homepage")).Contains("somafm", StringComparison.OrdinalIgnoreCase) || name.Contains("soma fm", StringComparison.OrdinalIgnoreCase)) continue;
            if (list.Any(x => x.Url == url)) continue;
            int rate = s.TryGetProperty("bitrate", out var b) && b.ValueKind == JsonValueKind.Number && b.TryGetInt32(out var n) ? n : 0;
            list.Add(new(Text("stationuuid"), name, url, string.Join(" · ", new[] { Text("countrycode"), Text("codec"), rate > 0 ? rate + " kbps" : "" }.Where(x => x.Length > 0))));
        }
        return list;
    }

    /// <summary>The directory counts listens; its docs ask players to report each start.</summary>
    public static async Task CountAsync(Station s)
    {
        if (!Guid.TryParse(s.Id, out var id)) return;
        try { await Http.GetStringAsync($"https://{await HostAsync()}/json/url/{id}"); }
        catch (Exception ex) { Log.Write("radio: count: " + ex.GetType().Name); }
    }
}

/// <summary>
/// Lagoon's own player for radio and files, through mpv and its IPC socket
/// (mpv reports to MPRIS like any other player, so the island's buttons,
/// cover and lyrics work through <see cref="MediaService"/>). Without mpv
/// ffplay/vlc play the sound but position/seek are honestly unavailable.
/// </summary>
public sealed class LagoonPlayer
{
    private Process? _proc;
    private string _socketPath = "";
    private bool _paused;
    private DateTime _startedAt;
    private TimeSpan _positionBase;
    private bool _seekable;

    public event Action? Failed;

    /// <summary>A radio station is on (its name is not a song: no lyrics).</summary>
    public bool Radio { get; private set; }
    public bool Open => _proc is { HasExited: false };
    public bool Playing => Open && !_paused;

    public string? Hint => LinuxEnv.Has("mpv") ? null : LinuxEnv.Hint("mpv", "mpv");

    public void PlayRadio(RadioDirectory.Station station)
    {
        Close();
        Radio = true;
        Start([station.Url], seekable: false);
    }

    /// <summary>Plays this file and goes on through the list.</summary>
    public void PlayFiles(IReadOnlyList<string> files, int index)
    {
        Close();
        var ordered = files.Skip(index).Concat(files.Take(index)).ToList();
        Start(ordered, seekable: true);
    }

    private void Start(IReadOnlyList<string> sources, bool seekable)
    {
        _seekable = seekable;
        _paused = false;
        _positionBase = TimeSpan.Zero;
        _startedAt = DateTime.UtcNow;
        if (LinuxEnv.Has("mpv"))
        {
            var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? Path.GetTempPath();
            _socketPath = Path.Combine(runtime, "lagoon-mpv-" + Environment.ProcessId + ".sock");
            try { File.Delete(_socketPath); } catch { /* stale socket */ }
            var args = new List<string>
            {
                "--no-video", "--no-terminal", "--really-quiet",
                "--input-ipc-server=" + _socketPath,
                "--title=Lagoon",
            };
            args.AddRange(sources);
            _proc = LinuxEnv.StartDetached("mpv", args);
        }
        else if (LinuxEnv.Has("ffplay"))
        {
            _seekable = false;
            _proc = LinuxEnv.StartDetached("ffplay", ["-nodisp", "-autoexit", "-loglevel", "quiet", sources[0]]);
        }
        else if (LinuxEnv.Has("vlc"))
        {
            _seekable = false;
            _proc = LinuxEnv.StartDetached("cvlc", ["--play-and-exit", sources[0]]);
        }
        if (_proc == null)
        {
            Log.Write("lagoon player: no mpv/ffplay/vlc installed");
            Failed?.Invoke();
            return;
        }
        var proc = _proc;
        _ = Task.Run(() =>
        {
            proc.WaitForExit();
            if (ReferenceEquals(_proc, proc) && proc.ExitCode != 0)
            {
                Log.Write("lagoon player exited with " + proc.ExitCode);
                Failed?.Invoke();
            }
        });
    }

    /// <summary>One mpv IPC command; the JSON reply or null.</summary>
    private string? Ipc(params object[] command)
    {
        if (_socketPath.Length == 0) return null;
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(_socketPath));
            socket.ReceiveTimeout = 2000;
            var json = JsonSerializer.Serialize(new { command });
            socket.Send(Encoding.UTF8.GetBytes(json + "\n"));
            var buf = new byte[4096];
            int n = socket.Receive(buf);
            return n > 0 ? Encoding.UTF8.GetString(buf, 0, n) : null;
        }
        catch { return null; }
    }

    /// <summary>False when there is nothing to move in (radio, or no mpv).</summary>
    public bool Seek(TimeSpan to)
    {
        if (Radio || !_seekable || !Open) return false;
        var reply = Ipc("seek", to.TotalSeconds, "absolute");
        if (reply == null || reply.Contains("\"error\":\"success\"") == false && reply.Contains("error") && !reply.Contains("success"))
            return false;
        _positionBase = to;
        _startedAt = DateTime.UtcNow;
        return true;
    }

    public TimeSpan Position
    {
        get
        {
            if (!Open) return TimeSpan.Zero;
            var reply = Ipc("get_property", "time-pos");
            if (reply != null)
            {
                try
                {
                    using var doc = JsonDocument.Parse(reply.Split('\n')[0]);
                    if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Number)
                        return TimeSpan.FromSeconds(data.GetDouble());
                }
                catch { /* fall through to the clock */ }
            }
            return _paused ? _positionBase : _positionBase + (DateTime.UtcNow - _startedAt);
        }
    }

    public void Pause()
    {
        if (!Open) return;
        if (Ipc("cycle", "pause") != null)
        {
            _paused = !_paused;
            if (_paused) _positionBase = Position;
            else _startedAt = DateTime.UtcNow;
        }
        else LinuxEnv.Signal(_proc!.Id, _paused ? 18 : 19);   // SIGCONT / SIGSTOP for ffplay/vlc
        if (_socketPath.Length == 0) _paused = !_paused;
    }

    /// <summary>Stops and frees the player.</summary>
    public void Close()
    {
        var proc = _proc;
        _proc = null;
        Radio = false;
        _paused = false;
        if (proc == null) return;
        Ipc("quit");
        try
        {
            if (!proc.WaitForExit(500)) proc.Kill();
        }
        catch { /* already gone */ }
        try { proc.Dispose(); } catch { /* already disposed */ }
        try { if (_socketPath.Length > 0) File.Delete(_socketPath); } catch { /* stale socket */ }
        _socketPath = "";
    }
}

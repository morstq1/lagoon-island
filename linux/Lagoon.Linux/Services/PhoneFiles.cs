using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Lagoon.Services;

/// <summary>
/// "Files to the phone" over Wi-Fi: a tiny HTTP server on the local network.
/// The phone opens a page (the island shows it as a QR code), downloads the files
/// the user shared and uploads its own back; uploads land in the receive folder.
///
/// Why not HttpListener: on Windows a LAN prefix (http://192.168.…:port/) needs a
/// URL ACL reservation, i.e. admin rights — the island runs as a normal user.
/// A TcpListener with just enough HTTP/1.1 needs no rights, streams both ways
/// (nothing is loaded into memory whole) and runs the same on the test stand.
/// Every request must carry the one-time token from the QR link; without it: 403.
/// </summary>
public sealed class PhoneFileServer : IDisposable
{
    /// <summary>One file the PC offers to the phone.</summary>
    public sealed record Shared(int Id, string Path, string Name, long Size);

    /// <summary>The words on the phone page, in the island's language.</summary>
    public sealed record PageTexts(
        string Title = "Файлы · Lagoon",
        string FromPc = "С компьютера",
        string NothingShared = "Компьютер пока ничего не раздаёт. Добавьте файлы на острове, во вкладке «Файлы».",
        string ToPc = "На компьютер",
        string Choose = "Выбрать файлы",
        string Send = "Отправить",
        string DoneFormat = "Готово: принято файлов — {0}. Они уже на компьютере.",
        string Hint = "Телефон и компьютер должны быть в одной сети Wi-Fi. Страница работает, пока на острове включена раздача.");

    /// <summary>One uploaded file may be at most this big; the rest is refused, the partial file deleted.</summary>
    public const long MaxUploadBytes = 2L << 30;          // 2 GiB
    private const long MaxBodyBytes = 8L << 30;           // a whole form, several files
    private const int MaxHeaderBytes = 64 << 10;

    private readonly string _receiveFolder;
    private readonly PageTexts _texts;
    private readonly object _gate = new();
    private readonly List<Shared> _shared = [];
    private int _nextId = 1;
    private TcpListener? _listener;
    private CancellationTokenSource? _stop;
    private readonly SemaphoreSlim _clients = new(8);

    /// <summary>A file arrived from the phone (background thread): its full path.</summary>
    public event Action<string>? FileReceived;
    /// <summary>Something went wrong serving a request (background thread), for the log.</summary>
    public event Action<string>? Failed;

    public PhoneFileServer(string receiveFolder, PageTexts? texts = null)
    {
        _receiveFolder = receiveFolder;
        _texts = texts ?? new PageTexts();
    }

    public bool IsRunning => _listener != null;
    public int Port { get; private set; }
    /// <summary>The one-time secret in the QR link; a fresh one on every start.</summary>
    public string Token { get; private set; } = "";

    public string UrlFor(string host) => $"http://{host}:{Port}/?t={Token}";

    public void Start()
    {
        if (_listener != null) return;
        Token = Base64Url(RandomNumberGenerator.GetBytes(24));
        _listener = new TcpListener(IPAddress.Any, 0);   // a random free port
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _stop = new CancellationTokenSource();
        _ = Task.Run(() => AcceptLoopAsync(_stop.Token));
    }

    public void Stop()
    {
        _stop?.Cancel();
        try { _listener?.Stop(); } catch { /* already down */ }
        _listener = null;
        Token = "";
    }

    public void Dispose() => Stop();

    // ------------------------------------------------------------------ the shared list

    /// <summary>Add files to what the phone may download. Folders and missing files are skipped.</summary>
    public int Share(IEnumerable<string> paths)
    {
        int added = 0;
        lock (_gate)
        {
            foreach (var p in paths)
            {
                if (!File.Exists(p)) continue;
                if (_shared.Any(s => string.Equals(s.Path, p, StringComparison.OrdinalIgnoreCase))) continue;
                _shared.Add(new Shared(_nextId++, p, Path.GetFileName(p), new FileInfo(p).Length));
                added++;
            }
        }
        return added;
    }

    public void Unshare(int id) { lock (_gate) _shared.RemoveAll(s => s.Id == id); }

    public IReadOnlyList<Shared> SharedFiles
    {
        get
        {
            lock (_gate)
            {
                _shared.RemoveAll(s => !File.Exists(s.Path));
                return _shared.ToList();
            }
        }
    }

    // ------------------------------------------------------------------ names and places

    /// <summary>
    /// A file name that cannot escape its folder: directories, drive letters, "..",
    /// Windows-reserved names and forbidden characters are all stripped.
    /// </summary>
    public static string SanitizeFileName(string? name)
    {
        var n = (name ?? "").Replace('\\', '/');
        n = n[(n.LastIndexOf('/') + 1)..];                       // drop every directory part
        var bad = "<>:\"/|?*";
        var sb = new StringBuilder(n.Length);
        foreach (var c in n)
            sb.Append(c < 32 || bad.Contains(c) ? '_' : c);
        n = sb.ToString().Trim().Trim('.').Trim();
        if (n.Length == 0) n = "file";
        var stem = Path.GetFileNameWithoutExtension(n).ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL"
            || (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsDigit(stem[3])))
            n = "_" + n;
        if (n.Length > 180)
        {
            var ext = Path.GetExtension(n);
            if (ext.Length > 20) ext = "";
            n = n[..(180 - ext.Length)].TrimEnd() + ext;
        }
        return n;
    }

    /// <summary>A free path inside <paramref name="folder"/> for <paramref name="name"/> ("photo (2).jpg").</summary>
    public static string UniquePath(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        if (!File.Exists(path)) return path;
        var stem = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        for (int i = 2; ; i++)
        {
            path = Path.Combine(folder, $"{stem} ({i}){ext}");
            if (!File.Exists(path)) return path;
        }
    }

    /// <summary>The machine's address on the home network, for the QR code (never localhost).</summary>
    public static string? LanAddress()
    {
        string? best = null;
        int bestScore = -1;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var props = nic.GetIPProperties();
            bool gateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork);
            foreach (var addr in props.UnicastAddresses)
            {
                if (addr.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var b = addr.Address.GetAddressBytes();
                if (b[0] == 169 && b[1] == 254) continue;        // link-local: no real network
                bool priv = b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
                int score = (priv ? 2 : 0) + (gateway ? 1 : 0);
                if (score > bestScore) { bestScore = score; best = addr.Address.ToString(); }
            }
        }
        return best;
    }

    internal static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static bool TokenOk(string? given, string expected)
    {
        if (string.IsNullOrEmpty(given) || expected.Length == 0) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(given), Encoding.ASCII.GetBytes(expected));
    }

    // ------------------------------------------------------------------ serving

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is { } listener)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct); }
            catch { return; }                                    // stopped
            _ = Task.Run(async () =>
            {
                if (!await _clients.WaitAsync(0)) { client.Dispose(); return; }
                try { await HandleAsync(client, ct); }
                catch (Exception ex) { Failed?.Invoke(ex.Message); }
                finally { _clients.Release(); client.Dispose(); }
            });
        }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        client.ReceiveTimeout = 120_000;
        client.SendTimeout = 120_000;
        using var stream = client.GetStream();
        var reader = new ConnReader(stream);

        var requestLine = await reader.ReadLineAsync(MaxHeaderBytes, ct);
        if (requestLine == null) return;
        var parts = requestLine.Split(' ');
        if (parts.Length < 2) { await RespondAsync(stream, 400, "Bad Request", ct); return; }
        var (method, target) = (parts[0], parts[1]);

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int headerBytes = requestLine.Length;
        while (await reader.ReadLineAsync(MaxHeaderBytes, ct) is { Length: > 0 } line)
        {
            headerBytes += line.Length;
            if (headerBytes > MaxHeaderBytes) { await RespondAsync(stream, 431, "Headers Too Large", ct); return; }
            int colon = line.IndexOf(':');
            if (colon > 0) headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }

        var (path, query) = SplitTarget(target);
        if (!TokenOk(query.GetValueOrDefault("t"), Token))
        {
            await RespondAsync(stream, 403, "Forbidden", ct);
            return;
        }

        if (headers.GetValueOrDefault("Expect")?.Contains("100-continue", StringComparison.OrdinalIgnoreCase) == true)
            await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n"), ct);

        if (method == "GET" && path == "/")
            await RespondHtmlAsync(stream, PageHtml(query.GetValueOrDefault("done")), ct);
        else if (method == "GET" && path.StartsWith("/f/") && int.TryParse(path[3..], out int id))
            await DownloadAsync(stream, id, ct);
        else if (method == "POST" && path == "/upload")
            await UploadAsync(stream, reader, headers, ct);
        else
            await RespondAsync(stream, 404, "Not Found", ct);
    }

    private async Task DownloadAsync(NetworkStream stream, int id, CancellationToken ct)
    {
        var file = SharedFiles.FirstOrDefault(s => s.Id == id);
        if (file == null) { await RespondAsync(stream, 404, "Not Found", ct); return; }
        await using var fs = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
            64 << 10, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var head = "HTTP/1.1 200 OK\r\n" +
                   "Content-Type: application/octet-stream\r\n" +
                   $"Content-Length: {fs.Length}\r\n" +
                   $"Content-Disposition: attachment; filename*=UTF-8''{Uri.EscapeDataString(file.Name)}\r\n" +
                   "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
        await fs.CopyToAsync(stream, 64 << 10, ct);
    }

    private async Task UploadAsync(NetworkStream stream, ConnReader reader,
        Dictionary<string, string> headers, CancellationToken ct)
    {
        var boundary = BoundaryOf(headers.GetValueOrDefault("Content-Type"));
        if (boundary == null) { await RespondAsync(stream, 400, "Bad Request", ct); return; }
        if (!long.TryParse(headers.GetValueOrDefault("Content-Length"), out long length) || length < 0)
        { await RespondAsync(stream, 411, "Length Required", ct); return; }
        if (length > MaxBodyBytes) { await RespondAsync(stream, 413, "Too Large", ct); return; }

        Directory.CreateDirectory(_receiveFolder);
        int saved = 0;
        bool tooBig = false;

        // preamble up to the first boundary line
        string? line;
        do { line = await reader.ReadLineAsync(MaxHeaderBytes, ct); }
        while (line != null && line != "--" + boundary && line != "--" + boundary + "--");
        if (line == null || line.EndsWith("--")) { await RedirectDoneAsync(stream, 0, ct); return; }

        while (true)
        {
            string? fileName = null;
            while (await reader.ReadLineAsync(MaxHeaderBytes, ct) is { Length: > 0 } h)
            {
                if (h.StartsWith("Content-Disposition:", StringComparison.OrdinalIgnoreCase))
                    fileName = FileNameOf(h);
            }

            string? dest = null;
            FileStream? output = null;
            if (!string.IsNullOrEmpty(fileName))
            {
                dest = UniquePath(_receiveFolder, SanitizeFileName(fileName));
                output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    64 << 10, FileOptions.Asynchronous);
            }
            bool last;
            long written;
            try { (last, written) = await CopyPartAsync(reader, boundary, output, ct); }
            finally { if (output != null) await output.DisposeAsync(); }

            if (dest != null)
            {
                if (written > MaxUploadBytes)
                {
                    tooBig = true;
                    try { File.Delete(dest); } catch { /* leave it; the name says nothing */ }
                }
                else
                {
                    saved++;
                    FileReceived?.Invoke(dest);
                }
            }
            if (last) break;
        }

        if (tooBig && saved == 0) await RespondAsync(stream, 413, "Too Large", ct);
        else await RedirectDoneAsync(stream, saved, ct);
    }

    /// <summary>
    /// Stream one multipart part to <paramref name="output"/> (or discard it), stopping at the
    /// boundary. Returns whether that was the last part, and how many bytes the part held.
    /// Only a tail shorter than the delimiter is ever held back, so big files stream through.
    /// </summary>
    internal static async Task<(bool Last, long Written)> CopyPartAsync(
        ConnReader reader, string boundary, Stream? output, CancellationToken ct)
    {
        var delim = Encoding.ASCII.GetBytes("\r\n--" + boundary);
        var window = new List<byte>(128 << 10);
        long written = 0;
        var chunk = new byte[64 << 10];

        async Task WriteAsync(int count)
        {
            if (count <= 0) return;
            written += count;
            if (output != null && written <= MaxUploadBytes + (64 << 10))
                await output.WriteAsync(window.GetRange(0, count).ToArray(), ct);
            window.RemoveRange(0, count);
        }

        while (true)
        {
            int at = IndexOf(window, delim);
            if (at >= 0)
            {
                await WriteAsync(at);
                window.RemoveRange(0, delim.Length);
                // what follows the boundary: "--" ends the form, CRLF starts the next part
                while (window.Count < 2)
                {
                    int n = await reader.ReadAsync(chunk, ct);
                    if (n == 0) return (true, written);
                    window.AddRange(chunk.AsSpan(0, n).ToArray());
                }
                bool last = window[0] == (byte)'-' && window[1] == (byte)'-';
                window.RemoveRange(0, 2);
                reader.PushBack(window.ToArray());      // the next part's headers may already be here
                return (last, written);
            }
            int safe = window.Count - (delim.Length - 1);
            if (safe > 0) await WriteAsync(safe);
            int read = await reader.ReadAsync(chunk, ct);
            if (read == 0) return (true, written);      // the phone went away mid-file
            window.AddRange(chunk.AsSpan(0, read).ToArray());
        }
    }

    private static int IndexOf(List<byte> haystack, byte[] needle)
    {
        for (int i = 0; i + needle.Length <= haystack.Count; i++)
        {
            bool hit = true;
            for (int j = 0; j < needle.Length; j++)
                if (haystack[i + j] != needle[j]) { hit = false; break; }
            if (hit) return i;
        }
        return -1;
    }

    internal static string? BoundaryOf(string? contentType)
    {
        if (contentType == null || !contentType.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase))
            return null;
        foreach (var part in contentType.Split(';').Skip(1))
        {
            var p = part.Trim();
            if (p.StartsWith("boundary=", StringComparison.OrdinalIgnoreCase))
                return p[9..].Trim().Trim('"');
        }
        return null;
    }

    internal static string? FileNameOf(string disposition)
    {
        // filename*=UTF-8''%D1%84%D0%BE%D1%82%D0%BE.jpg  (RFC 5987) wins over filename="…"
        int star = disposition.IndexOf("filename*=", StringComparison.OrdinalIgnoreCase);
        if (star >= 0)
        {
            var v = disposition[(star + 10)..].Split(';')[0].Trim().Trim('"');
            int q = v.IndexOf("''", StringComparison.Ordinal);
            if (q >= 0) v = v[(q + 2)..];
            try { return Uri.UnescapeDataString(v); } catch { /* fall through */ }
        }
        int at = disposition.IndexOf("filename=", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return null;
        var rest = disposition[(at + 9)..].TrimStart();
        if (rest.StartsWith('"'))
        {
            int end = rest.IndexOf('"', 1);
            return end > 0 ? rest[1..end] : rest[1..];
        }
        return rest.Split(';')[0].Trim();
    }

    internal static (string Path, Dictionary<string, string> Query) SplitTarget(string target)
    {
        var query = new Dictionary<string, string>();
        int q = target.IndexOf('?');
        var path = q < 0 ? target : target[..q];
        if (q >= 0)
            foreach (var pair in target[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0) query[Uri.UnescapeDataString(pair[..eq])] = Uri.UnescapeDataString(pair[(eq + 1)..]);
            }
        return (Uri.UnescapeDataString(path), query);
    }

    // ------------------------------------------------------------------ the phone page

    internal string PageHtml(string? done)
    {
        var t = _texts;
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html><head><meta charset=\"utf-8\">")
          .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
          .Append("<title>").Append(Esc(t.Title)).Append("</title><style>")
          .Append("body{font-family:-apple-system,'Segoe UI',Roboto,sans-serif;background:#0b0b0f;color:#f5f5f7;margin:0;padding:20px}")
          .Append("h1{font-size:20px}h2{font-size:13px;color:#98989f;text-transform:uppercase;letter-spacing:.06em;margin:26px 0 10px}")
          .Append(".file{display:flex;justify-content:space-between;gap:12px;background:#1c1c22;border-radius:14px;padding:14px 16px;margin:8px 0}")
          .Append(".file a{color:#30d158;text-decoration:none;font-weight:600;white-space:nowrap}")
          .Append(".name{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}.size{color:#98989f;font-size:13px}")
          .Append(".done{background:#12351f;border-radius:14px;padding:14px 16px}")
          .Append(".hint{color:#98989f;font-size:13px;line-height:1.45}")
          .Append("input[type=file]{width:100%;margin:6px 0 14px;color:#f5f5f7}")
          .Append("button{background:#30d158;color:#06280f;border:0;border-radius:999px;padding:13px 26px;font-size:16px;font-weight:700;width:100%}")
          .Append("</style></head><body><h1>").Append(Esc(t.Title)).Append("</h1>");
        if (int.TryParse(done, out int n) && n > 0)
            sb.Append("<div class=\"done\">").Append(Esc(string.Format(t.DoneFormat, n))).Append("</div>");
        sb.Append("<h2>").Append(Esc(t.FromPc)).Append("</h2>");
        var files = SharedFiles;
        if (files.Count == 0)
            sb.Append("<p class=\"hint\">").Append(Esc(t.NothingShared)).Append("</p>");
        foreach (var f in files)
            sb.Append("<div class=\"file\"><div class=\"name\">").Append(Esc(f.Name))
              .Append("<div class=\"size\">").Append(SizeText(f.Size)).Append("</div></div>")
              .Append("<a href=\"/f/").Append(f.Id).Append("?t=").Append(Token).Append("\">↓</a></div>");
        sb.Append("<h2>").Append(Esc(t.ToPc)).Append("</h2>")
          .Append("<form method=\"post\" enctype=\"multipart/form-data\" action=\"/upload?t=").Append(Token).Append("\">")
          .Append("<input type=\"file\" name=\"files\" multiple aria-label=\"").Append(Esc(t.Choose)).Append("\">")
          .Append("<button type=\"submit\">").Append(Esc(t.Send)).Append("</button></form>")
          .Append("<p class=\"hint\">").Append(Esc(t.Hint)).Append("</p></body></html>");
        return sb.ToString();
    }

    internal static string SizeText(long b) =>
        b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB"
        : b >= 1L << 20 ? $"{b / (double)(1L << 20):0.0} MB"
        : b >= 1024 ? $"{b / 1024.0:0} KB" : $"{b} B";

    private static string Esc(string s) => s
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    private static async Task RespondHtmlAsync(NetworkStream stream, string html, CancellationToken ct)
    {
        var body = Encoding.UTF8.GetBytes(html);
        var head = "HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\n" +
                   $"Content-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
        await stream.WriteAsync(body, ct);
    }

    private async Task RedirectDoneAsync(NetworkStream stream, int saved, CancellationToken ct)
    {
        var head = $"HTTP/1.1 303 See Other\r\nLocation: /?t={Token}&done={saved}\r\n" +
                   "Content-Length: 0\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
    }

    private static async Task RespondAsync(NetworkStream stream, int code, string text, CancellationToken ct)
    {
        var body = Encoding.ASCII.GetBytes(text);
        var head = $"HTTP/1.1 {code} {text}\r\nContent-Type: text/plain\r\n" +
                   $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n";
        try
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
            await stream.WriteAsync(body, ct);
        }
        catch { /* the phone already went away */ }
    }

    /// <summary>A buffered reader over the socket: lines for headers, raw chunks for bodies, push-back between parts.</summary>
    internal sealed class ConnReader(Stream stream)
    {
        private readonly Queue<byte[]> _pushed = new();
        private byte[] _buf = new byte[64 << 10];
        private int _from, _to;

        public void PushBack(byte[] bytes) { if (bytes.Length > 0) _pushed.Enqueue(bytes); }

        public async Task<int> ReadAsync(byte[] into, CancellationToken ct)
        {
            if (_pushed.Count > 0)
            {
                var p = _pushed.Dequeue();
                int n = Math.Min(p.Length, into.Length);
                p.AsSpan(0, n).CopyTo(into);
                if (n < p.Length) PushBack(p[n..]);
                return n;
            }
            if (_from < _to)
            {
                int n = Math.Min(_to - _from, into.Length);
                _buf.AsSpan(_from, n).CopyTo(into);
                _from += n;
                return n;
            }
            return await stream.ReadAsync(into, ct);
        }

        private async Task<int> NextByteAsync(CancellationToken ct)
        {
            if (_pushed.Count > 0)
            {
                var one = new byte[1];
                return await ReadAsync(one, ct) == 0 ? -1 : one[0];
            }
            if (_from >= _to)
            {
                _to = await stream.ReadAsync(_buf, ct);   // refill: headers and part boundaries come in chunks
                _from = 0;
                if (_to == 0) return -1;
            }
            return _buf[_from++];
        }

        /// <summary>One CRLF/LF line without the ending; null at end of stream. Longer than max → truncated line.</summary>
        public async Task<string?> ReadLineAsync(int max, CancellationToken ct)
        {
            var bytes = new List<byte>();
            while (true)
            {
                // fast path: a whole line already in the buffer
                if (_pushed.Count == 0 && _from < _to)
                {
                    int nl = Array.IndexOf(_buf, (byte)'\n', _from, _to - _from);
                    if (nl >= 0)
                    {
                        bytes.AddRange(_buf.AsSpan(_from, nl - _from).ToArray());
                        _from = nl + 1;
                        break;
                    }
                    bytes.AddRange(_buf.AsSpan(_from, _to - _from).ToArray());
                    _from = _to;
                    if (bytes.Count > max) break;
                }
                int b = await NextByteAsync(ct);
                if (b < 0) return bytes.Count == 0 ? null : Finish(bytes);
                if (b == '\n') break;
                bytes.Add((byte)b);
                if (bytes.Count > max) break;
            }
            return Finish(bytes);

            static string Finish(List<byte> bytes)
            {
                if (bytes.Count > 0 && bytes[^1] == (byte)'\r') bytes.RemoveAt(bytes.Count - 1);
                return Encoding.UTF8.GetString(bytes.ToArray());
            }
        }
    }
}

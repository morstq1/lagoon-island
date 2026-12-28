using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lagoon.Services;

/// <summary>
/// "Files to the phone" through the shared @LagoonFiles_bot. One bot for everyone:
/// the island pairs this computer with the user's own chat by a one-time code, then
/// talks to the relay server (see lagoon-files-server README for the protocol).
/// Files PC → phone go to POST /api/v1/send: up to 50 MB as a Telegram document,
/// bigger ones (up to 500 MB) are stored on the relay and the bot sends a one-time
/// download link. Files sent to the bot wait in a server queue the island long-polls
/// and acks only after the file is on disk (documents up to 20 MB; bigger files come
/// through the bot's /upload page into the same queue, up to 500 MB).
/// The computer proves itself with a random id + secret (the secret is DPAPI-sealed
/// in the settings and never logged).
/// </summary>
public static class LagoonFiles
{
    // A temporary public tunnel is not a trusted permanent endpoint (2.21.0): no baked-in
    // address. The island learns the relay address from server_url in each answer, or the
    // user pastes the address the bot sent into Settings → Files → "Server address".
    public const string DefaultServerUrl = "";
    private static bool IsRetiredRelay(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Host.Equals("cio-refine-sentence-discovered.trycloudflare.com", StringComparison.OrdinalIgnoreCase) ||
         uri.Host.Equals("performs-relax-assign-constitute.trycloudflare.com", StringComparison.OrdinalIgnoreCase));

    public const string BotUsername = "LagoonFiles_bot";

    /// <summary>Telegram's sendDocument limit: up to this, PC → phone is a document.</summary>
    public const long MaxSendBytes = 50L * 1024 * 1024;
    /// <summary>Telegram's getFile limit for bots: phone → PC as a document.</summary>
    public const long MaxReceiveBytes = 20L * 1024 * 1024;
    /// <summary>The relay's own cap either way: bigger files travel by one-time link.</summary>
    public const long MaxBigBytes = 500L * 1024 * 1024;

    public static bool CanSend(long size) => size >= 0 && size <= MaxBigBytes;

    /// <summary>Over the document limit: the bot will send a download link instead.</summary>
    public static bool IsBig(long size) => size > MaxSendBytes && size <= MaxBigBytes;

    // ------------------------------------------------------------------ identity

    /// <summary>A fresh installation id: 32 hex chars, inside the server's [A-Za-z0-9_-]{16,64}.</summary>
    public static string GenerateComputerId() => Guid.NewGuid().ToString("N");

    /// <summary>A fresh secret: 32 random bytes as base64url (43 chars).</summary>
    public static string GenerateSecret() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool IsValidComputerId(string? id) =>
        id is { Length: >= 16 and <= 64 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    public static bool IsValidSecret(string? secret) => secret is { Length: >= 32 };

    // ------------------------------------------------------------------ server address

    /// <summary>
    /// A server address the user pasted (or the server reported), cleaned up:
    /// scheme added when missing, trailing slash dropped. "" when it is not an
    /// HTTPS address (HTTP is limited to loopback development servers).
    /// </summary>
    public static string NormalizeServerUrl(string? url)
    {
        var u = (url ?? "").Trim().Trim('"', '\'').Trim();
        if (u.Length == 0) return "";
        if (!u.Contains("://")) u = "https://" + u;
        if (!Uri.TryCreate(u, UriKind.Absolute, out var uri)) return "";
        if (uri.Host.Length == 0 || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback))) return "";
        return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    /// <summary>The addresses to try, best first: the remembered ones, then the baked-in default.</summary>
    public static List<string> CandidateUrls(IEnumerable<string> remembered, string fallback = DefaultServerUrl)
    {
        var result = new List<string>();
        foreach (var raw in remembered.Append(fallback))
        {
            var url = NormalizeServerUrl(raw);
            if (url.Length > 0 && !IsRetiredRelay(url) && !result.Contains(url)) result.Add(url);
        }
        return result;
    }

    /// <summary>Remember a working address: newest first, at most three, no duplicates.</summary>
    public static List<string> RememberServerUrl(IEnumerable<string> remembered, string url)
    {
        var clean = NormalizeServerUrl(url);
        var result = new List<string>();
        if (clean.Length > 0 && !IsRetiredRelay(clean)) result.Add(clean);
        foreach (var old in remembered)
        {
            var o = NormalizeServerUrl(old);
            if (o.Length > 0 && !IsRetiredRelay(o) && !result.Contains(o)) result.Add(o);
            if (result.Count >= 3) break;
        }
        return result;
    }

    // ------------------------------------------------------------------ wire shapes

    /// <summary>Percent-encoded UTF-8 for the X-Filename / X-Caption headers.</summary>
    public static string PercentEncode(string text) => Uri.EscapeDataString(text);

    internal static string PairStartJson(string computerId, string secret, string? computerName)
    {
        var body = new JsonObject
        {
            ["computer_id"] = computerId,
            ["secret"] = secret,
        };
        if (!string.IsNullOrWhiteSpace(computerName)) body["computer_name"] = computerName.Trim();
        return body.ToJsonString();
    }

    public sealed record ServerInfo(string BotUsername, long MaxUploadBytes, long MaxDownloadBytes, string ServerUrl);
    public sealed record PairStart(string Code, int ExpiresInSeconds, string BotUrl, string ServerUrl);
    public sealed record PairStatus(bool Paired, string? TgName, double? PairedAt, string ServerUrl);
    public sealed record QueueItem(string Id, string FileName, long Size, string? Caption,
        double CreatedAt, double ExpiresAt);

    /// <summary>An error answer from the relay, in words the UI can show. Never carries the secret.</summary>
    public sealed class LagoonFilesException(string message, string code = "") : Exception(message)
    {
        public string Code { get; } = code;
    }

    internal static string DescribeError(string code, string? serverMessage) => code switch
    {
        "unauthorized" => "Сервер Lagoon Files не узнал этот компьютер. Подключите Lagoon Files заново.",
        "not_paired" => "Компьютер не привязан к чату. Подключите Lagoon Files заново.",
        "file_too_large" => "Файл больше 500 МБ — даже через сервер такой не пройдёт.",
        "rate_limited" => "Слишком много попыток привязки. Подождите минуту и попробуйте ещё раз.",
        "queue_full" => "Очередь файлов на сервере переполнена. Заберите файлы на компьютер и попробуйте ещё раз.",
        "empty_file" => "Файл пустой — отправлять нечего.",
        "invalid_download" => "Полученный файл неполный или превышает допустимый размер.",
        "telegram_error" => string.IsNullOrWhiteSpace(serverMessage)
            ? "Telegram отказал принять файл. Попробуйте ещё раз." : serverMessage,
        "unreachable" => "Не удалось связаться с сервером Lagoon Files. Проверьте интернет; если бот прислал новый адрес сервера, вставьте его в Настройки → Файлы.",
        _ => "Сервер Lagoon Files ответил ошибкой. Попробуйте ещё раз.",
    };

    private static JsonObject ParseOk(string json, int httpStatus)
    {
        JsonNode? root = null;
        try { root = JsonNode.Parse(json); } catch { /* not JSON: handled below */ }
        if (httpStatus is >= 200 and < 300 && root is JsonObject obj && obj["ok"]?.GetValue<bool>() == true) return obj;
        var code = (root as JsonObject)?["error"]?.GetValue<string>() ?? "";
        var message = (root as JsonObject)?["message"]?.GetValue<string>();
        if (code.Length == 0) code = httpStatus switch
        {
            401 => "unauthorized", 409 => "not_paired", 413 => "file_too_large",
            429 => "rate_limited", _ => "http_" + httpStatus,
        };
        throw new LagoonFilesException(DescribeError(code, message), code);
    }

    /// <summary>The server_url a JSON answer carries ("" when there is none).</summary>
    public static string ServerUrlOf(string json)
    {
        try { return NormalizeServerUrl((JsonNode.Parse(json) as JsonObject)?["server_url"]?.GetValue<string>()); }
        catch { return ""; }
    }

    public static ServerInfo ParseInfo(string json, int httpStatus = 200)
    {
        var root = ParseOk(json, httpStatus);
        var limits = root["limits"] as JsonObject;
        return new ServerInfo(
            root["bot_username"]?.GetValue<string>() ?? BotUsername,
            limits?["max_upload_bytes"]?.GetValue<long>() ?? MaxSendBytes,
            limits?["max_download_bytes"]?.GetValue<long>() ?? MaxReceiveBytes,
            NormalizeServerUrl(root["server_url"]?.GetValue<string>()));
    }

    public static PairStart ParsePairStart(string json, int httpStatus = 200)
    {
        var root = ParseOk(json, httpStatus);
        return new PairStart(
            root["code"]?.GetValue<string>() ?? "",
            root["expires_in"]?.GetValue<int>() ?? 600,
            root["bot_url"]?.GetValue<string>() ?? $"https://t.me/{BotUsername}",
            NormalizeServerUrl(root["server_url"]?.GetValue<string>()));
    }

    public static PairStatus ParsePairStatus(string json, int httpStatus = 200)
    {
        var root = ParseOk(json, httpStatus);
        return new PairStatus(
            root["paired"]?.GetValue<bool>() == true,
            root["tg_name"]?.GetValue<string>(),
            root["paired_at"]?.GetValue<double>(),
            NormalizeServerUrl(root["server_url"]?.GetValue<string>()));
    }

    public static List<QueueItem> ParseQueue(string json, int httpStatus = 200)
    {
        var root = ParseOk(json, httpStatus);
        var items = new List<QueueItem>();
        if (root["items"] is not JsonArray array) return items;
        foreach (var node in array)
        {
            if (node is not JsonObject item) continue;
            var id = item["id"]?.GetValue<string>() ?? "";
            if (id.Length == 0) continue;
            items.Add(new QueueItem(
                id,
                item["filename"]?.GetValue<string>() ?? "file",
                item["size"]?.GetValue<long>() ?? 0,
                item["caption"]?.GetValue<string>(),
                item["created_at"]?.GetValue<double>() ?? 0,
                item["expires_at"]?.GetValue<double>() ?? 0));
        }
        return items;
    }

    /// <summary>Pause before the next queue poll after this many failures in a row.</summary>
    public static TimeSpan Backoff(int failures) => TimeSpan.FromSeconds(failures switch
    {
        <= 1 => 2, 2 => 5, 3 => 15, _ => 30,
    });

    // ------------------------------------------------------------------ the client

    /// <summary>
    /// The relay calls the island needs. Addresses come from <paramref name="urls"/>
    /// (best first); a network failure moves to the next address, an HTTP answer
    /// does not. Every answer's server_url is handed to <paramref name="onServerUrl"/>
    /// so the caller can remember it as the last working address.
    /// </summary>
    public sealed class Client(string computerId, string secret,
        Func<IReadOnlyList<string>> urls, Action<string>? onServerUrl = null)
    {
        // In particular, never replay a pairing POST (whose body contains a secret) on a redirect.
        private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = 1024 * 1024,
        };
        private readonly string _computerId = computerId;
        private readonly string _secret = secret;

        internal HttpRequestMessage BuildRequest(HttpMethod method, string baseUrl, string path, bool auth)
        {
            var request = new HttpRequestMessage(method, baseUrl.TrimEnd('/') + path);
            if (auth)
            {
                request.Headers.Add("X-Computer-Id", _computerId);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _secret);
            }
            return request;
        }

        private void NoteServerUrl(HttpResponseMessage response, string? body)
        {
            var fromHeader = response.Headers.TryGetValues("X-Lagoon-Server-Url", out var values)
                ? NormalizeServerUrl(values.FirstOrDefault()) : "";
            var url = fromHeader.Length > 0 ? fromHeader
                : body != null ? ServerUrlOf(body) : "";
            if (url.Length > 0) onServerUrl?.Invoke(url);
        }

        /// <summary>
        /// One call, trying each known address until one answers. The body factory is
        /// re-run per address because a sent HttpContent cannot be sent twice.
        /// </summary>
        private async Task<(int Status, string Body)> SendJsonAsync(HttpMethod method, string path,
            bool auth, Func<HttpContent?>? content, TimeSpan timeout, CancellationToken ct)
        {
            var candidates = urls();
            if (candidates.Count == 0)
                throw new LagoonFilesException(DescribeError("unreachable", null), "unreachable");
            foreach (var baseUrl in candidates)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(timeout);
                try
                {
                    using var request = BuildRequest(method, baseUrl, path, auth);
                    if (content?.Invoke() is { } body) request.Content = body;
                    using var response = await Http.SendAsync(request, cts.Token);
                    var text = await response.Content.ReadAsStringAsync(cts.Token);
                    NoteServerUrl(response, text);
                    return ((int)response.StatusCode, text);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    // this address is dead (the tunnel moved): try the next one
                }
            }
            throw new LagoonFilesException(DescribeError("unreachable", null), "unreachable");
        }

        private static HttpContent JsonContent(string json) =>
            new StringContent(json, Encoding.UTF8, "application/json");

        public async Task<ServerInfo> InfoAsync(CancellationToken ct)
        {
            var (status, body) = await SendJsonAsync(HttpMethod.Get, "/api/v1/info",
                auth: false, content: null, TimeSpan.FromSeconds(20), ct);
            return ParseInfo(body, status);
        }

        public async Task<PairStart> PairStartAsync(string? computerName, CancellationToken ct)
        {
            var json = PairStartJson(_computerId, _secret, computerName);
            var (status, body) = await SendJsonAsync(HttpMethod.Post, "/api/v1/pair/start",
                auth: false, content: () => JsonContent(json), TimeSpan.FromSeconds(20), ct);
            return ParsePairStart(body, status);
        }

        public async Task<PairStatus> PairStatusAsync(CancellationToken ct)
        {
            var (status, body) = await SendJsonAsync(HttpMethod.Get, "/api/v1/pair/status",
                auth: true, content: null, TimeSpan.FromSeconds(20), ct);
            return ParsePairStatus(body, status);
        }

        public async Task UnlinkAsync(CancellationToken ct)
        {
            var (status, body) = await SendJsonAsync(HttpMethod.Post, "/api/v1/unlink",
                auth: true, content: () => JsonContent("{}"), TimeSpan.FromSeconds(20), ct);
            ParseOk(body, status);
        }

        /// <summary>Stream a file to the paired chat. Progress is 0..1 of the upload.</summary>
        public async Task SendFileAsync(string path, IProgress<double>? progress, CancellationToken ct)
        {
            var info = new FileInfo(path);
            if (!CanSend(info.Length))
                throw new LagoonFilesException(DescribeError("file_too_large", null), "file_too_large");
            var candidates = urls();
            if (candidates.Count == 0)
                throw new LagoonFilesException(DescribeError("unreachable", null), "unreachable");
            foreach (var baseUrl in candidates)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromMinutes(30));
                try
                {
                    await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite, 64 << 10, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    using var request = BuildRequest(HttpMethod.Post, baseUrl, "/api/v1/send", auth: true);
                    request.Headers.Add("X-Filename", PercentEncode(Path.GetFileName(path)));
                    request.Content = new ProgressContent(fs, info.Length, progress);
                    using var response = await Http.SendAsync(request, cts.Token);
                    var text = await response.Content.ReadAsStringAsync(cts.Token);
                    NoteServerUrl(response, text);
                    ParseOk(text, (int)response.StatusCode);
                    return;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    // dead address: the file stream is reopened for the next one
                }
            }
            throw new LagoonFilesException(DescribeError("unreachable", null), "unreachable");
        }

        /// <summary>Long-poll the phone → PC queue (wait 0–25 s).</summary>
        public async Task<List<QueueItem>> QueueAsync(int waitSeconds, CancellationToken ct)
        {
            int wait = Math.Clamp(waitSeconds, 0, 25);
            var (status, body) = await SendJsonAsync(HttpMethod.Get, $"/api/v1/queue?wait={wait}",
                auth: true, content: null, TimeSpan.FromSeconds(wait + 20), ct);
            return ParseQueue(body, status);
        }

        /// <summary>Download one queued file into the folder; returns the saved path.</summary>
        public async Task<string> DownloadAsync(QueueItem item, string folder, CancellationToken ct)
        {
            var candidates = urls();
            if (candidates.Count == 0)
                throw new LagoonFilesException(DescribeError("unreachable", null), "unreachable");
            if (item.Size < 0 || item.Size > MaxBigBytes)
                throw new LagoonFilesException(DescribeError("invalid_download", null), "invalid_download");
            var name = PhoneFileServer.SanitizeFileName(item.FileName);
            foreach (var baseUrl in candidates)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromMinutes(10));
                try
                {
                    using var request = BuildRequest(HttpMethod.Get, baseUrl,
                        $"/api/v1/queue/{Uri.EscapeDataString(item.Id)}/download", auth: true);
                    using var response = await Http.SendAsync(request,
                        HttpCompletionOption.ResponseHeadersRead, cts.Token);
                    if (!response.IsSuccessStatusCode)
                    {
                        // error bodies are tiny JSON; never buffer an unbounded one (net8 has no LoadIntoBufferAsync(ct))
                        await using var errSrc = await response.Content.ReadAsStreamAsync(cts.Token);
                        var errBuf = new byte[64 * 1024];
                        int errLen = 0, read;
                        while (errLen < errBuf.Length && (read = await errSrc.ReadAsync(
                                   errBuf.AsMemory(errLen, errBuf.Length - errLen), cts.Token)) > 0)
                            errLen += read;
                        ParseOk(Encoding.UTF8.GetString(errBuf, 0, errLen), (int)response.StatusCode);
                    }
                    long? expectedBytes = item.Size > 0 ? item.Size : response.Content.Headers.ContentLength;
                    if (response.Content.Headers.ContentLength is long headerBytes && headerBytes != expectedBytes)
                        throw new InvalidDataException("HTTP and queue lengths do not match.");
                    await using var src = await response.Content.ReadAsStreamAsync(cts.Token);
                    var saved = await ReceivedFile.SaveAsync(src, folder, name, MaxBigBytes, expectedBytes, cts.Token);
                    NoteServerUrl(response, null);
                    return saved;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
                {
                    // This address failed: try the next one without revealing a partial file.
                }
                catch (InvalidDataException)
                {
                    throw new LagoonFilesException(DescribeError("invalid_download", null), "invalid_download");
                }
            }
            throw new LagoonFilesException(DescribeError("unreachable", null), "unreachable");
        }

        /// <summary>Acknowledge delivery: the server deletes its copy. Idempotent there.</summary>
        public async Task AckAsync(string itemId, CancellationToken ct)
        {
            var (status, body) = await SendJsonAsync(HttpMethod.Delete,
                $"/api/v1/queue/{Uri.EscapeDataString(itemId)}",
                auth: true, content: null, TimeSpan.FromSeconds(20), ct);
            ParseOk(body, status);
        }

        /// <summary>Raw file bytes with a known length (the server demands Content-Length) and progress.</summary>
        private sealed class ProgressContent(Stream stream, long length, IProgress<double>? progress)
            : HttpContent
        {
            protected override async Task SerializeToStreamAsync(Stream target, TransportContext? context)
            {
                var buffer = new byte[64 << 10];
                long sent = 0;
                int read;
                while ((read = await stream.ReadAsync(buffer)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read));
                    sent += read;
                    if (length > 0) progress?.Report(Math.Min(1.0, (double)sent / length));
                }
            }

            protected override bool TryComputeLength(out long computedLength)
            {
                computedLength = length;
                return true;
            }
        }
    }

    /// <summary>
    /// The background reader: while the feature is on and the computer is paired,
    /// long-polls the queue, downloads each file into the receive folder and acks
    /// only after the file is on disk. A failed download leaves the item queued.
    /// </summary>
    public sealed class Poller(Client client, Func<string> receiveFolder)
    {
        private CancellationTokenSource? _stop;

        /// <summary>A file landed on disk (background thread).</summary>
        public event Action<string>? FileReceived;
        /// <summary>A readable error for the UI; polling carries on after a pause (background thread).</summary>
        public event Action<string>? Failed;
        /// <summary>The server says this computer is not paired (any more); polling stops (background thread).</summary>
        public event Action? NotPaired;

        public bool IsRunning => _stop != null;

        public void Start()
        {
            if (_stop != null) return;
            _stop = new CancellationTokenSource();
            var token = _stop.Token;
            _ = Task.Run(() => LoopAsync(token));
        }

        public void Stop()
        {
            _stop?.Cancel();
            _stop = null;
        }

        private async Task LoopAsync(CancellationToken ct)
        {
            int failures = 0;
            bool statusChecked = false;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    if (!statusChecked)
                    {
                        // the user may have unlinked from the bot while the island was off
                        var status = await client.PairStatusAsync(ct);
                        statusChecked = true;
                        if (!status.Paired)
                        {
                            NotPaired?.Invoke();
                            return;
                        }
                    }
                    var items = await client.QueueAsync(waitSeconds: 25, ct);
                    failures = 0;
                    foreach (var item in items)
                    {
                        var saved = await client.DownloadAsync(item, receiveFolder(), ct);
                        // ack only now, with the file on disk; a lost ack just redelivers
                        for (int attempt = 0; ; attempt++)
                        {
                            try { await client.AckAsync(item.Id, ct); break; }
                            catch (OperationCanceledException) { throw; }
                            catch when (attempt < 2) { await Task.Delay(TimeSpan.FromSeconds(2), ct); }
                            catch { break; }
                        }
                        FileReceived?.Invoke(saved);
                    }
                }
                catch (OperationCanceledException) { return; }
                catch (LagoonFilesException ex) when (ex.Code is "not_paired" or "unauthorized")
                {
                    NotPaired?.Invoke();
                    return;
                }
                catch (Exception ex)
                {
                    Failed?.Invoke(ex.Message);
                    try { await Task.Delay(Backoff(++failures), ct); }
                    catch (OperationCanceledException) { return; }
                }
            }
        }
    }
}

using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lagoon.Services;

/// <summary>
/// "Files to the phone" through the user's own Telegram bot. The user creates a bot
/// with @BotFather, pastes its token into the island settings (kept DPAPI-sealed,
/// never logged) and writes /start to the bot; the island shows which chat that was
/// and only after the user confirms the binding does it accept or send files.
/// Files from any other chat are ignored. The token travels in request URLs, as the
/// Bot API demands, so nothing here ever logs a URL.
/// </summary>
public static class TelegramFiles
{
    /// <summary>The Bot API refuses documents bigger than this.</summary>
    public const long MaxSendBytes = 50L * 1024 * 1024;

    public static bool CanSend(long size) => size >= 0 && size <= MaxSendBytes;

    internal static string ApiUrl(string token, string method) => $"https://api.telegram.org/bot{token}/{method}";
    internal static string FileUrl(string token, string filePath) => $"https://api.telegram.org/file/bot{token}/{filePath}";

    /// <summary>A file inside a message: document, photo, video or audio.</summary>
    public sealed record TgFile(string FileId, string FileName, long Size, string Kind);

    /// <summary>One update worth looking at: a /start, or a message carrying a file.</summary>
    public sealed record TgUpdate(long UpdateId, long ChatId, string ChatName, string? Username,
        bool IsStart, TgFile? File);

    /// <summary>
    /// Read a getUpdates answer. Only private chats count (the binding is to one person),
    /// and only /start commands and messages with a document/photo/video/audio are kept.
    /// </summary>
    public static List<TgUpdate> ParseUpdates(string json)
    {
        var result = new List<TgUpdate>();
        JsonNode? root;
        try { root = JsonNode.Parse(json); } catch { return result; }
        if (root?["result"] is not JsonArray updates) return result;
        foreach (var u in updates)
        {
            if (u?["message"] is not JsonObject msg) continue;
            if (msg["chat"] is not JsonObject chat) continue;
            if (chat["type"]?.GetValue<string>() is not (null or "private")) continue;
            long chatId = chat["id"]?.GetValue<long>() ?? 0;
            if (chatId == 0) continue;
            var name = string.Join(" ", new[]
            {
                chat["first_name"]?.GetValue<string>(), chat["last_name"]?.GetValue<string>(),
            }.Where(s => !string.IsNullOrWhiteSpace(s)));
            var username = chat["username"]?.GetValue<string>();
            if (name.Length == 0) name = username != null ? "@" + username : chatId.ToString();
            var text = msg["text"]?.GetValue<string>()?.Trim() ?? "";
            bool isStart = text == "/start" || text.StartsWith("/start ") || text.StartsWith("/start@");
            var file = FileOf(msg);
            if (!isStart && file == null) continue;
            result.Add(new TgUpdate(u["update_id"]?.GetValue<long>() ?? 0, chatId, name, username, isStart, file));
        }
        return result;
    }

    /// <summary>
    /// The highest update_id in the answer, kept or not: the offset must move past
    /// group messages and plain text too, or Telegram redelivers them forever.
    /// </summary>
    public static long HighestUpdateId(string json)
    {
        try
        {
            if (JsonNode.Parse(json)?["result"] is not JsonArray updates) return 0;
            return updates.Select(u => u?["update_id"]?.GetValue<long>() ?? 0).DefaultIfEmpty(0).Max();
        }
        catch { return 0; }
    }

    private static TgFile? FileOf(JsonObject msg)
    {
        if (msg["document"] is JsonObject doc && doc["file_id"]?.GetValue<string>() is { } docId)
            return new TgFile(docId, doc["file_name"]?.GetValue<string>() ?? "file",
                doc["file_size"]?.GetValue<long>() ?? 0, "document");
        if (msg["video"] is JsonObject video && video["file_id"]?.GetValue<string>() is { } videoId)
            return new TgFile(videoId, video["file_name"]?.GetValue<string>() ?? "video.mp4",
                video["file_size"]?.GetValue<long>() ?? 0, "video");
        if (msg["audio"] is JsonObject audio && audio["file_id"]?.GetValue<string>() is { } audioId)
        {
            var named = string.Join(" - ", new[] { audio["performer"]?.GetValue<string>(), audio["title"]?.GetValue<string>() }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
            return new TgFile(audioId,
                audio["file_name"]?.GetValue<string>() ?? (named.Length > 0 ? named + ".mp3" : "audio.mp3"),
                audio["file_size"]?.GetValue<long>() ?? 0, "audio");
        }
        if (msg["photo"] is JsonArray photos && photos.Count > 0)
        {
            // Telegram sends the same photo in several sizes; the last one is the biggest
            var best = photos.OfType<JsonObject>()
                .OrderBy(p => p["file_size"]?.GetValue<long>() ?? (p["width"]?.GetValue<long>() ?? 0) * (p["height"]?.GetValue<long>() ?? 0))
                .LastOrDefault();
            if (best?["file_id"]?.GetValue<string>() is { } photoId)
                return new TgFile(photoId, "photo.jpg", best["file_size"]?.GetValue<long>() ?? 0, "photo");
        }
        return null;
    }

    /// <summary>What the island should do with a batch of updates, given the bound chat (0 = none yet).</summary>
    public sealed record Batch(List<TgUpdate> Starts, List<TgUpdate> Files, long NextOffset);

    public static Batch Sort(IEnumerable<TgUpdate> updates, long boundChatId, long offset)
    {
        var starts = new List<TgUpdate>();
        var files = new List<TgUpdate>();
        long next = offset;
        foreach (var u in updates.OrderBy(u => u.UpdateId))
        {
            next = Math.Max(next, u.UpdateId + 1);
            if (u.IsStart && u.ChatId != boundChatId) starts.Add(u);        // a chat asking to be bound
            else if (u.File != null && boundChatId != 0 && u.ChatId == boundChatId) files.Add(u);
            // everything else — above all files from strangers — is dropped on the floor
        }
        return new Batch(starts, files, next);
    }

    /// <summary>An error answer from Telegram, in words the UI can show. Never carries the token.</summary>
    public sealed class TgException(string message, int code = 0) : Exception(message)
    {
        public int Code { get; } = code;
    }

    internal static string DescribeError(int code, string? description) => code switch
    {
        401 => "Токен бота не подходит. Проверьте его у @BotFather и вставьте заново.",
        404 => "Токен бота не подходит. Проверьте его у @BotFather и вставьте заново.",
        409 => "Ботом уже пользуется кто-то ещё (вебхук или второй остров), поэтому остров не может читать сообщения.",
        413 => "Файл больше 50 МБ — Telegram такие через бота не принимает.",
        _ => string.IsNullOrWhiteSpace(description) ? $"Telegram ответил ошибкой {code}." : description,
    };

    /// <summary>The Bot API calls the island needs. One instance per token.</summary>
    public sealed class Client(string token)
    {
        private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
        private readonly string _token = token.Trim();

        private async Task<JsonNode> CallAsync(string method, HttpContent? content,
            TimeSpan timeout, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);
            HttpResponseMessage response;
            try
            {
                response = content == null
                    ? await Http.GetAsync(ApiUrl(_token, method), cts.Token)
                    : await Http.PostAsync(ApiUrl(_token, method), content, cts.Token);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                throw new TgException("Нет связи с Telegram. Проверьте интернет на компьютере.");
            }
            using (response)
            {
                var body = await response.Content.ReadAsStringAsync(cts.Token);
                JsonNode? root = null;
                try { root = JsonNode.Parse(body); } catch { /* not JSON: handled below */ }
                if (root?["ok"]?.GetValue<bool>() == true) return root["result"]!;
                int code = root?["error_code"]?.GetValue<int>() ?? (int)response.StatusCode;
                throw new TgException(DescribeError(code, root?["description"]?.GetValue<string>()), code);
            }
        }

        /// <summary>Long-poll for new messages. Returns the raw answer for <see cref="ParseUpdates"/>.</summary>
        public async Task<string> GetUpdatesJsonAsync(long offset, int timeoutSeconds, CancellationToken ct)
        {
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["offset"] = offset.ToString(),
                ["timeout"] = timeoutSeconds.ToString(),
                ["allowed_updates"] = "[\"message\"]",
            });
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds + 15));
            HttpResponseMessage response;
            try { response = await Http.PostAsync(ApiUrl(_token, "getUpdates"), form, cts.Token); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                throw new TgException("Нет связи с Telegram. Проверьте интернет на компьютере.");
            }
            using (response)
            {
                var body = await response.Content.ReadAsStringAsync(cts.Token);
                JsonNode? root = null;
                try { root = JsonNode.Parse(body); } catch { /* below */ }
                if (root?["ok"]?.GetValue<bool>() == true) return body;
                int code = root?["error_code"]?.GetValue<int>() ?? (int)response.StatusCode;
                throw new TgException(DescribeError(code, root?["description"]?.GetValue<string>()), code);
            }
        }

        /// <summary>The bot's own name, to show the token is alive ("@my_bot").</summary>
        public async Task<string> BotNameAsync(CancellationToken ct)
        {
            var me = await CallAsync("getMe", null, TimeSpan.FromSeconds(20), ct);
            var username = me["username"]?.GetValue<string>();
            return username != null ? "@" + username : me["first_name"]?.GetValue<string>() ?? "";
        }

        public async Task SendDocumentAsync(long chatId, string path, CancellationToken ct)
        {
            var info = new FileInfo(path);
            if (!CanSend(info.Length))
                throw new TgException(DescribeError(413, null), 413);
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
                64 << 10, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(chatId.ToString()), "chat_id");
            var file = new StreamContent(fs);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(file, "document", Path.GetFileName(path));
            await CallAsync("sendDocument", form, TimeSpan.FromMinutes(10), ct);
        }

        /// <summary>Download a received file into the folder; returns the saved path.</summary>
        public async Task<string> DownloadAsync(TgFile file, string folder, CancellationToken ct)
        {
            var got = await CallAsync("getFile",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["file_id"] = file.FileId }),
                TimeSpan.FromSeconds(30), ct);
            var filePath = got["file_path"]?.GetValue<string>()
                ?? throw new TgException("Telegram не отдал файл. Попробуйте отправить его ещё раз.");
            // the name from the message wins; Telegram's own path only lends its extension
            var name = PhoneFileServer.SanitizeFileName(file.FileName);
            if (!Path.HasExtension(name) && Path.HasExtension(filePath))
                name += Path.GetExtension(filePath);
            Directory.CreateDirectory(folder);
            var dest = PhoneFileServer.UniquePath(folder, name);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromMinutes(10));
            try
            {
                using var response = await Http.GetAsync(FileUrl(_token, filePath),
                    HttpCompletionOption.ResponseHeadersRead, cts.Token);
                if (!response.IsSuccessStatusCode)
                    throw new TgException(DescribeError((int)response.StatusCode, null), (int)response.StatusCode);
                await using var src = await response.Content.ReadAsStreamAsync(cts.Token);
                await using var dst = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    64 << 10, FileOptions.Asynchronous);
                await src.CopyToAsync(dst, 64 << 10, cts.Token);
            }
            catch
            {
                try { File.Delete(dest); } catch { /* a half file is worse than none */ }
                throw;
            }
            return dest;
        }
    }

    /// <summary>
    /// The background reader: long-polls getUpdates while the feature is on, hands /start
    /// chats and bound-chat files to the UI. The offset is the caller's to persist, so a
    /// restart does not download yesterday's files again.
    /// </summary>
    public sealed class Poller(Client client, long boundChatId, long offset)
    {
        private CancellationTokenSource? _stop;

        public long BoundChatId { get; set; } = boundChatId;
        public long Offset { get; private set; } = offset;

        /// <summary>A chat wrote /start and waits for the user to confirm the binding (background thread).</summary>
        public event Action<TgUpdate>? StartSeen;
        /// <summary>A file message from the bound chat; the handler downloads it (background thread).</summary>
        public event Func<TgUpdate, Task>? FileSeen;
        /// <summary>A readable error for the UI; polling carries on after a pause (background thread).</summary>
        public event Action<string>? Failed;
        /// <summary>The offset moved; persist it (background thread).</summary>
        public event Action<long>? OffsetMoved;

        public void Start()
        {
            if (_stop != null) return;
            _stop = new CancellationTokenSource();
            _ = Task.Run(() => LoopAsync(_stop.Token));
        }

        public void Stop()
        {
            _stop?.Cancel();
            _stop = null;
        }

        private async Task LoopAsync(CancellationToken ct)
        {
            int failures = 0;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var json = await client.GetUpdatesJsonAsync(Offset, timeoutSeconds: 25, ct);
                    failures = 0;
                    var batch = Sort(ParseUpdates(json), BoundChatId, Offset);
                    long high = HighestUpdateId(json);
                    long next = Math.Max(batch.NextOffset, high > 0 ? high + 1 : Offset);
                    if (next != Offset)
                    {
                        Offset = next;
                        OffsetMoved?.Invoke(Offset);
                    }
                    foreach (var s in batch.Starts) StartSeen?.Invoke(s);
                    foreach (var f in batch.Files)
                        if (FileSeen is { } handler) await handler(f);
                }
                catch (OperationCanceledException) { return; }
                catch (TgException ex)
                {
                    Failed?.Invoke(ex.Message);
                    // a wrong token will not fix itself: wait long; a network hiccup: wait a little
                    var pause = ex.Code is 401 or 404 or 409 ? 60 : Math.Min(30, 3 << Math.Min(failures++, 3));
                    try { await Task.Delay(TimeSpan.FromSeconds(pause), ct); }
                    catch (OperationCanceledException) { return; }
                }
                catch (Exception ex)
                {
                    Failed?.Invoke(ex.Message);
                    try { await Task.Delay(TimeSpan.FromSeconds(10), ct); }
                    catch (OperationCanceledException) { return; }
                }
            }
        }
    }
}

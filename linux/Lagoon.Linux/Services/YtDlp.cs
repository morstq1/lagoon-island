using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Lagoon.Services;

/// <summary>
/// Downloading a video (TikTok, YouTube and anything else yt-dlp knows) or its audio by link, through
/// yt-dlp (Unlicense). The ~18 MB binary is not shipped with Lagoon: on first use it is downloaded from
/// yt-dlp's official GitHub release and checked against the release's own SHA2-256SUMS before it ever
/// runs. Merging separate video+audio streams (and mp3 extraction) reuses the converter's ffmpeg,
/// fetched the same verified way. No DRM-circumvention, no cookies, no account tricks: private,
/// age-gated and paid videos are refused honestly.
/// </summary>
public static class YtDlp
{
    private const string Release = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    private static string DownloadedPath => Path.Combine(LinuxEnv.ToolsDir, "yt-dlp");

    /// <summary>System yt-dlp from PATH when present, else our verified download.</summary>
    public static string ToolPath => LinuxEnv.Which("yt-dlp") ?? DownloadedPath;

    public static bool Installed => LinuxEnv.Has("yt-dlp") || File.Exists(DownloadedPath);

    /// <summary>Only plain web links are handed to yt-dlp (no local files, no other schemes).</summary>
    public static bool IsLink(string? text) => SafeShell.IsWebUrl(text?.Trim());

    /// <summary>The expected hash of yt-dlp_linux (or the old yt-dlp.exe) from a SHA2-256SUMS text.</summary>
    public static string? ExpectedHash(string sums)
    {
        foreach (var line in sums.Split('\n'))
        {
            var parts = line.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].TrimStart('*') is "yt-dlp_linux" or "yt-dlp.exe" && parts[0].Length == 64)
                return parts[0].ToLowerInvariant();
        }
        return null;
    }

    /// <summary>Downloads and verifies yt-dlp on first use. Throws with a readable reason when it cannot.</summary>
    public static async Task EnsureAsync(IProgress<string>? status = null, CancellationToken cancel = default)
    {
        if (Installed) return;
        status?.Report(L.T("Скачиваю yt-dlp (один раз, ~18 МБ)…"));
        Directory.CreateDirectory(LinuxEnv.ToolsDir);
        var sums = await Http.GetStringAsync(Release + "SHA2-256SUMS", cancel);
        var expected = ExpectedHash(sums) ?? throw new InvalidOperationException("no hash in SHA2-256SUMS");
        var tmp = DownloadedPath + ".part";
        await using (var src = await Http.GetStreamAsync(Release + "yt-dlp_linux", cancel))
        await using (var dst = File.Create(tmp))
            await src.CopyToAsync(dst, cancel);
        string actual;
        await using (var fs = File.OpenRead(tmp))
            actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, cancel)).ToLowerInvariant();
        if (actual != expected)
        {
            File.Delete(tmp);
            throw new InvalidOperationException("yt-dlp hash mismatch");
        }
        File.Move(tmp, DownloadedPath, overwrite: true);
        LinuxEnv.Chmod(DownloadedPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
    }

    // ------------------------------------------------------------------ probe: what is behind the link

    /// <summary>One downloadable quality: a real yt-dlp format, with its approximate size when known.</summary>
    public sealed record Quality(
        int Height,              // 0 = audio only
        string Selector,         // the -f argument
        long? ApproxBytes,       // video (+ audio when merging), null when the site does not say
        bool NeedsMerge,         // separate video and audio streams: ffmpeg joins them
        bool AudioOnly,
        bool Watermark);         // the only formats at this height carry a watermark (TikTok)

    /// <summary>What yt-dlp found behind a link: title, preview, duration and the real qualities.</summary>
    public sealed record VideoInfo(
        string Title, string? Thumbnail, double? DurationSeconds, string Extractor,
        bool IsTikTok, IReadOnlyList<Quality> Qualities);

    /// <summary>yt-dlp said no, in words a person understands (the message is a localisation key).</summary>
    public sealed class RefusedException(string messageKey) : Exception(messageKey);

    /// <summary>
    /// Asks yt-dlp what is behind the link (-J, nothing downloaded). Throws <see cref="RefusedException"/>
    /// with a friendly reason for private / age-gated / unsupported / offline cases.
    /// </summary>
    public static async Task<VideoInfo> ProbeAsync(string url, CancellationToken cancel = default)
    {
        var (exit, stdout, stderr) = await RunAsync(
            ["--no-playlist", "--no-warnings", "-J", url], null, cancel);
        if (exit != 0 || stdout.Trim().Length == 0)
        {
            Log.Write("yt-dlp probe: " + LastLine(stderr));
            throw new RefusedException(FriendlyError(stderr));
        }
        return ParseInfo(stdout) ?? throw new RefusedException("Сайт не отдал это видео. Проверьте ссылку.");
    }

    /// <summary>Parses yt-dlp -J output into title/preview/duration and one quality per height (pure).</summary>
    public static VideoInfo? ParseInfo(string json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch { return null; }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            // a playlist answer still carries entries; the first video is what a pasted link means
            if (root.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array)
            {
                var first = entries.EnumerateArray().FirstOrDefault(e => e.ValueKind == JsonValueKind.Object);
                if (first.ValueKind == JsonValueKind.Object) root = first;
            }
            string title = Str(root, "title") ?? Str(root, "id") ?? "";
            string extractor = Str(root, "extractor_key") ?? Str(root, "extractor") ?? "";
            bool tiktok = extractor.Contains("tiktok", StringComparison.OrdinalIgnoreCase);
            double? duration = Num(root, "duration");
            string? thumb = Str(root, "thumbnail");
            if (thumb == null && root.TryGetProperty("thumbnails", out var thumbs) && thumbs.ValueKind == JsonValueKind.Array)
                thumb = thumbs.EnumerateArray().Select(t => Str(t, "url")).LastOrDefault(u => u != null);

            var formats = new List<RawFormat>();
            if (root.TryGetProperty("formats", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var f in list.EnumerateArray())
                    if (RawFormat.From(f) is { } raw) formats.Add(raw);
            // some extractors answer with a single direct url and no format list
            if (formats.Count == 0 && Str(root, "url") != null)
                formats.Add(new RawFormat("best", (int)(Num(root, "height") ?? 0), true, true,
                    (long?)Num(root, "filesize"), 0, false));

            var qualities = BuildQualities(formats);
            if (qualities.Count == 0) return null;
            return new VideoInfo(title, thumb, duration, extractor, tiktok, qualities);
        }
    }

    private sealed record RawFormat(string Id, int Height, bool HasVideo, bool HasAudio,
        long? Bytes, double Bitrate, bool Watermark)
    {
        public static RawFormat? From(JsonElement f)
        {
            if (f.ValueKind != JsonValueKind.Object) return null;
            string? id = Str(f, "format_id");
            if (id == null) return null;
            string vcodec = Str(f, "vcodec") ?? "none";
            string acodec = Str(f, "acodec") ?? "none";
            bool hasVideo = vcodec != "none";
            bool hasAudio = acodec != "none";
            if (!hasVideo && !hasAudio) return null;   // storyboard / manifest rows
            if ((Str(f, "ext") ?? "") is "mhtml") return null;
            long? bytes = (long?)(Num(f, "filesize") ?? Num(f, "filesize_approx"));
            double bitrate = Num(f, "tbr") ?? 0;
            string note = (Str(f, "format_note") ?? "") + " " + id + " " + (Str(f, "url") ?? "");
            bool watermark = note.Contains("watermark", StringComparison.OrdinalIgnoreCase);
            return new RawFormat(id, (int)(Num(f, "height") ?? 0), hasVideo, hasAudio, bytes, bitrate, watermark);
        }
    }

    /// <summary>
    /// One quality per height, best first, plus audio-only MP3 at the end. Within a height a format
    /// without a watermark wins over a watermarked one, then the richest stream. A video-only format
    /// gets the best audio merged in (its size counts too); a combined format downloads as-is.
    /// </summary>
    private static List<Quality> BuildQualities(List<RawFormat> formats)
    {
        var bestAudio = formats.Where(f => !f.HasVideo && f.HasAudio)
            .OrderByDescending(f => f.Bitrate).ThenByDescending(f => f.Bytes ?? 0).FirstOrDefault();
        var result = new List<Quality>();
        foreach (var group in formats.Where(f => f.HasVideo).GroupBy(f => f.Height).OrderByDescending(g => g.Key))
        {
            var pick = group
                .OrderBy(f => f.Watermark)
                .ThenByDescending(f => f.Bitrate)
                .ThenByDescending(f => f.Bytes ?? 0)
                .First();
            bool merge = !pick.HasAudio && bestAudio != null;
            long? bytes = pick.Bytes is { } b ? b + (merge ? bestAudio!.Bytes ?? 0 : 0) : null;
            string selector = merge ? pick.Id + "+bestaudio/best" : pick.Id;
            result.Add(new Quality(group.Key, selector, bytes, merge, AudioOnly: false, pick.Watermark));
        }
        if (bestAudio != null || result.Count > 0)
            result.Add(new Quality(0, "bestaudio/best", bestAudio?.Bytes, NeedsMerge: false,
                AudioOnly: true, Watermark: false));
        return result;
    }

    /// <summary>A yt-dlp failure in plain words (a localisation key). No stack traces reach the person.</summary>
    public static string FriendlyError(string stderr)
    {
        string s = stderr.ToLowerInvariant();
        if (s.Contains("private video") || s.Contains("this video is private"))
            return "Это приватное видео — скачать его нельзя.";
        if (s.Contains("sign in to confirm your age") || s.Contains("age-restricted") || s.Contains("age restricted"))
            return "Видео с возрастным ограничением — без входа в аккаунт его не скачать, а вход остров не делает.";
        if (s.Contains("members-only") || s.Contains("join this channel") || s.Contains("paid") && s.Contains("content"))
            return "Это платный контент для подписчиков — скачать его нельзя.";
        if (s.Contains("drm"))
            return "Видео защищено DRM — скачать его нельзя.";
        if (s.Contains("unsupported url") || s.Contains("no video formats") || s.Contains("unable to extract"))
            return "По этой ссылке видео не нашлось. Нужна ссылка на само видео TikTok или YouTube.";
        if (s.Contains("video unavailable") || s.Contains("has been removed") || s.Contains("does not exist") ||
            s.Contains("404") || s.Contains("not found"))
            return "Видео недоступно: его удалили или ссылка неверная.";
        if (s.Contains("live event") || s.Contains("is live") || s.Contains("premieres in"))
            return "Это прямая трансляция или премьера — скачать можно после окончания.";
        if (s.Contains("login required") || s.Contains("sign in") || s.Contains("cookies"))
            return "Сайт просит вход в аккаунт — остров в аккаунты не входит, поэтому скачать не получится.";
        if (s.Contains("timed out") || s.Contains("timeout") || s.Contains("connection") ||
            s.Contains("network") || s.Contains("getaddrinfo") || s.Contains("ssl") || s.Contains("eof occurred"))
            return "Нет связи с сайтом. Проверьте интернет и попробуйте ещё раз.";
        return "Не удалось скачать. Сайт мог не отдать видео или ссылка не на видео.";
    }

    /// <summary>Percent from a yt-dlp progress line, or null when the line is not progress (pure).</summary>
    public static int? ParseProgress(string line)
    {
        if (!line.Contains("[download]")) return null;
        int at = line.IndexOf('%');
        if (at <= 0) return null;
        int from = at - 1;
        while (from >= 0 && (char.IsDigit(line[from]) || line[from] == '.')) from--;
        return double.TryParse(line.AsSpan(from + 1, at - from - 1), NumberStyles.Float,
            CultureInfo.InvariantCulture, out var p) ? (int)Math.Clamp(Math.Round(p), 0, 100) : null;
    }

    /// <summary>"1:05" / "12:34" / "1:02:03" for a duration in seconds (pure).</summary>
    public static string FormatDuration(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    // ------------------------------------------------------------------ download

    /// <summary>
    /// Downloads the chosen quality into Downloads\Lagoon, reporting percent. Cancellation kills yt-dlp
    /// (and its ffmpeg child) at once. Throws <see cref="RefusedException"/> with a friendly reason.
    /// </summary>
    public static async Task<string> DownloadAsync(string url, Quality quality, IProgress<int>? percent = null,
        CancellationToken cancel = default)
    {
        var folder = Path.Combine(
            LinuxEnv.DownloadsDir, "Lagoon");
        Directory.CreateDirectory(folder);
        var before = Directory.GetFiles(folder).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var args = new List<string>
            { "--no-playlist", "--newline", "--no-warnings", "-P", folder, "-o", "%(title).120B.%(ext)s" };
        if (Ffmpeg.Installed) args.AddRange(["--ffmpeg-location", Path.GetDirectoryName(Ffmpeg.ToolPath)!]);
        if (quality.AudioOnly) args.AddRange(["-f", quality.Selector, "-x", "--audio-format", "mp3"]);
        else args.AddRange(["-f", quality.Selector, "--merge-output-format", "mp4"]);
        args.Add(url);

        var (exit, _, stderr) = await RunAsync(args, percent, cancel);
        if (exit != 0)
        {
            Log.Write("yt-dlp: " + LastLine(stderr));
            throw new RefusedException(FriendlyError(stderr));
        }
        percent?.Report(100);
        return Directory.GetFiles(folder).Where(f => !before.Contains(f))
                   .OrderByDescending(File.GetLastWriteTime).FirstOrDefault()
               ?? throw new RefusedException("Не удалось скачать. Сайт мог не отдать видео или ссылка не на видео.");
    }

    /// <summary>Runs yt-dlp, streaming percent progress; cancellation kills the whole process tree.</summary>
    private static async Task<(int Exit, string Stdout, string Stderr)> RunAsync(
        List<string> args, IProgress<int>? percent, CancellationToken cancel)
    {
        var psi = new ProcessStartInfo(ToolPath)
        {
            UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("yt-dlp did not start");
        using var kill = cancel.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); } catch { /* already gone */ }
        });
        var stdout = new System.Text.StringBuilder();
        var stderr = new System.Text.StringBuilder();
        var readOut = Task.Run(async () =>
        {
            while (await process.StandardOutput.ReadLineAsync() is { } line)
            {
                stdout.AppendLine(line);
                if (percent != null && ParseProgress(line) is { } p) percent.Report(p);
            }
        });
        var readErr = Task.Run(async () =>
        {
            while (await process.StandardError.ReadLineAsync() is { } line) stderr.AppendLine(line);
        });
        await process.WaitForExitAsync();
        await Task.WhenAll(readOut, readErr);
        cancel.ThrowIfCancellationRequested();
        return (process.ExitCode, stdout.ToString(), stderr.ToString());
    }

    private static string LastLine(string text) =>
        text.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "";

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static double? Num(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble() : null;
}

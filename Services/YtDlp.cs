using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace Lagoon.Services;

/// <summary>
/// Downloading a video or its audio by link, through yt-dlp (Unlicense). The ~18 MB binary is not shipped
/// with Lagoon: on first use it is downloaded from yt-dlp's official GitHub release and checked against the
/// release's own SHA2-256SUMS before it ever runs. No DRM-circumvention flags, ever.
/// </summary>
public static class YtDlp
{
    private const string Release = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public static string ToolPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lagoon", "tools", "yt-dlp.exe");

    public static bool Installed => File.Exists(ToolPath);

    /// <summary>Only plain web links are handed to yt-dlp (no local files, no other schemes).</summary>
    public static bool IsLink(string? text) => SafeShell.IsWebUrl(text?.Trim());

    /// <summary>The expected hash of yt-dlp.exe from a SHA2-256SUMS file's text, or null.</summary>
    public static string? ExpectedHash(string sums)
    {
        foreach (var line in sums.Split('\n'))
        {
            var parts = line.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].TrimStart('*') == "yt-dlp.exe" && parts[0].Length == 64)
                return parts[0].ToLowerInvariant();
        }
        return null;
    }

    /// <summary>Downloads and verifies yt-dlp on first use. Throws with a readable reason when it cannot.</summary>
    public static async Task EnsureAsync(IProgress<string>? status = null, CancellationToken cancel = default)
    {
        if (Installed) return;
        status?.Report(L.T("Скачиваю yt-dlp (один раз, ~18 МБ)…"));
        Directory.CreateDirectory(Path.GetDirectoryName(ToolPath)!);
        var sums = await Http.GetStringAsync(Release + "SHA2-256SUMS", cancel);
        var expected = ExpectedHash(sums) ?? throw new InvalidOperationException("no hash in SHA2-256SUMS");
        var tmp = ToolPath + ".part";
        await using (var src = await Http.GetStreamAsync(Release + "yt-dlp.exe", cancel))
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
        File.Move(tmp, ToolPath, overwrite: true);
    }

    /// <summary>
    /// Downloads into Downloads\Lagoon. <paramref name="audioOnly"/> takes the best audio as mp3.
    /// Returns the file that appeared, or null when yt-dlp reported an error (its last line goes to the log).
    /// </summary>
    public static async Task<string?> DownloadAsync(string url, bool audioOnly, IProgress<int>? percent = null,
        CancellationToken cancel = default)
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Lagoon");
        Directory.CreateDirectory(folder);
        var before = Directory.GetFiles(folder).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var args = new List<string> { "--no-playlist", "--newline", "--no-warnings", "-P", folder, "-o", "%(title).120B.%(ext)s" };
        if (audioOnly) args.AddRange(["-x", "--audio-format", "mp3"]);
        else args.AddRange(["-f", "bv*+ba/b", "--merge-output-format", "mp4"]);
        args.Add(url);

        var psi = new ProcessStartInfo(ToolPath) { UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("yt-dlp did not start");
        string lastError = "";
        var errors = Task.Run(async () =>
        {
            while (await process.StandardError.ReadLineAsync(cancel) is { } line)
                if (line.Trim().Length > 0) lastError = line.Trim();
        }, cancel);
        while (await process.StandardOutput.ReadLineAsync(cancel) is { } line)
        {
            var at = line.IndexOf('%');
            if (line.Contains("[download]") && at > 0 &&
                double.TryParse(line.AsSpan(Math.Max(0, at - 6), Math.Min(6, at)).Trim(),
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p))
                percent?.Report((int)Math.Clamp(p, 0, 100));
        }
        await process.WaitForExitAsync(cancel);
        await errors;
        if (process.ExitCode != 0)
        {
            Log.Write("yt-dlp: " + lastError);
            return null;
        }
        return Directory.GetFiles(folder).Where(f => !before.Contains(f))
            .OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
    }
}

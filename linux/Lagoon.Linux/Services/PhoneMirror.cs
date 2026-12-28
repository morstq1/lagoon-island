using System.Diagnostics;
using System.IO;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// Phone screen on the PC, honestly: Android via scrcpy (Apache-2.0), fetched once on first use from
/// the official GitHub release and verified against its SHA256SUMS before it runs — the yt-dlp pattern.
/// iPhone has no free path without an AirPlay server, and PC-screen-to-phone would need a streaming
/// server of our own; the UI says both plainly instead of faking them.
/// </summary>
public static class PhoneMirror
{
    private const string Api = "https://api.github.com/repos/Genymobile/scrcpy/releases/latest";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public static string ToolDir => Path.Combine(LinuxEnv.ToolsDir, "scrcpy");
    public static string ToolPath => LinuxEnv.Which("scrcpy") ?? Path.Combine(ToolDir, "scrcpy");
    public static bool Installed => LinuxEnv.Has("scrcpy") || File.Exists(Path.Combine(ToolDir, "scrcpy"));

    /// <summary>Pick the linux tar.gz asset from a GitHub release JSON (pure, unit-tested).</summary>
    public static (string Name, string Url)? PickAsset(string releaseJson)
    {
        using var doc = JsonDocument.Parse(releaseJson);
        foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            if (Regex.IsMatch(name, @"^scrcpy-linux-x86_64-v[\d.]+\.tar\.gz$"))
                return (name, a.GetProperty("browser_download_url").GetString() ?? "");
        }
        return null;
    }

    /// <summary>The expected hash of a file from a SHA256SUMS text (pure, unit-tested).</summary>
    public static string? ExpectedHash(string sums, string fileName)
    {
        foreach (var line in sums.Split('\n'))
        {
            var parts = line.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].TrimStart('*') == fileName && parts[0].Length == 64)
                return parts[0].ToLowerInvariant();
        }
        return null;
    }

    public static async Task EnsureAsync(IProgress<string>? status = null, CancellationToken cancel = default)
    {
        if (Installed) return;
        status?.Report(L.T("Скачиваю scrcpy (один раз)…"));
        Directory.CreateDirectory(ToolDir);
        using var req = new HttpRequestMessage(HttpMethod.Get, Api);
        req.Headers.UserAgent.ParseAdd("Lagoon");
        var json = await (await Http.SendAsync(req, cancel)).Content.ReadAsStringAsync(cancel);
        var asset = PickAsset(json) ?? throw new InvalidOperationException(LinuxEnv.Hint("scrcpy", "scrcpy"));
        var sumsUrl = asset.Url[..asset.Url.LastIndexOf('/')] + "/SHA256SUMS.txt";
        var expected = ExpectedHash(await Http.GetStringAsync(sumsUrl, cancel), asset.Name)
            ?? throw new InvalidOperationException("no scrcpy hash published");
        var tmpZip = Path.Combine(ToolDir, "scrcpy.tar.gz.part");
        await using (var src = await Http.GetStreamAsync(asset.Url, cancel))
        await using (var dst = File.Create(tmpZip))
            await src.CopyToAsync(dst, cancel);
        string actual;
        await using (var fs = File.OpenRead(tmpZip))
            actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, cancel)).ToLowerInvariant();
        if (actual != expected)
        {
            File.Delete(tmpZip);
            throw new InvalidOperationException("scrcpy hash mismatch");
        }
        await using (var fs = File.OpenRead(tmpZip))
        await using (var gz = new GZipStream(fs, CompressionMode.Decompress))
            TarFile.ExtractToDirectory(gz, ToolDir, overwriteFiles: true);
        File.Delete(tmpZip);
        // the archive holds one scrcpy-linux-x86_64-vX.Y folder: lift its files up
        foreach (var dir in Directory.EnumerateDirectories(ToolDir))
            foreach (var f in Directory.EnumerateFiles(dir))
                File.Move(f, Path.Combine(ToolDir, Path.GetFileName(f)), overwrite: true);
        var exe = Path.Combine(ToolDir, "scrcpy");
        if (File.Exists(exe))
            LinuxEnv.Chmod(exe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
    }

    /// <summary>Start mirroring: USB when <paramref name="wifiAddress"/> is empty, else Wi-Fi (ip[:port]).</summary>
    public static void Start(string? wifiAddress)
    {
        var psi = new ProcessStartInfo(ToolPath) { UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add("--window-title=Lagoon · телефон");
        if (!string.IsNullOrWhiteSpace(wifiAddress))
            psi.ArgumentList.Add("--tcpip=" + wifiAddress.Trim());
        Process.Start(psi);
    }

    /// <summary>A plausible phone address for Wi-Fi mirroring (pure, unit-tested).</summary>
    public static bool IsAddress(string? text) =>
        text != null && Regex.IsMatch(text.Trim(), @"^\d{1,3}(\.\d{1,3}){3}(:\d{1,5})?$");
}

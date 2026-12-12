using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Lagoon.Services;

/// <summary>
/// Updates from the project's GitHub releases. Checks the latest release, compares versions and
/// downloads the new version (only from GitHub, verified against the SHA-256 digest GitHub
/// publishes). Both the installed and the portable copy update from the zip in place, without
/// the installer: the island shows the download, swaps its own files by renaming the running
/// ones aside (see PortableUpdate.SwapInPlace) and hands over to the new version, so the pill
/// never disappears for more than the restart moment. The silent installer stays as the
/// fallback for a release without a zip or a swap that could not be done.
/// </summary>
public static class Updater
{
    public const string Repo = "morstq1/lagoon-island";
    public static string ReleasesPage => $"https://github.com/{Repo}/releases/latest";

    public sealed record UpdateInfo(Version Version, string Tag, string? SetupUrl, long SetupSize, string? Sha256, string PageUrl,
                                    string? ZipUrl = null, long ZipSize = 0, string? ZipSha256 = null);

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Lagoon-Updater");   // GitHub requires a user agent; nothing personal in it
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    public static Version Current
    {
        get
        {
            // LAGOON_FAKE_VERSION=1.0.0 pretends to be an older build (for testing the updater)
            if (Version.TryParse(Environment.GetEnvironmentVariable("LAGOON_FAKE_VERSION"), out var fake)) return fake;
            var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    /// <summary>True when this copy was installed with the setup (so it can update itself).</summary>
    public static bool CanSelfUpdate => Uninstaller.InstalledUninstaller != null && !Uninstaller.IsDevBuild;

    /// <summary>A build from the source tree: it never updates itself, portable or not.</summary>
    public static bool IsDevBuild => Uninstaller.IsDevBuild;

    /// <summary>How an update is applied.</summary>
    public enum Route
    {
        /// <summary>Zip swap in place, no installer, island stays on screen (the normal way).</summary>
        ZipSwap,
        /// <summary>The silent installer (fallback: no zip in the release, or the swap failed).</summary>
        Installer,
        /// <summary>No in-place route: open the release page and let the user download by hand.</summary>
        ReleasePage,
    }

    /// <summary>
    /// Pick the update route. The zip swap wins whenever the release carries a zip — installed
    /// copies too, the uninstaller files in the folder are not part of the zip and stay put.
    /// The installer is only for an installed copy whose release has no zip.
    /// </summary>
    public static Route ChooseRoute(UpdateInfo info, bool isDevBuild, bool installed)
    {
        if (isDevBuild) return Route.ReleasePage;
        if (info.ZipUrl != null) return Route.ZipSwap;
        if (installed && info.SetupUrl != null) return Route.Installer;
        return Route.ReleasePage;
    }

    /// <summary>The newer release, or null when this is the latest.</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        return Parse(await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest", ct), Current);
    }

    /// <summary>GitHub's answer about the latest release: the update, or null when it is not newer than <paramref name="current"/>.</summary>
    internal static UpdateInfo? Parse(string json, Version current)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest)) return null;
        latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
        if (latest <= current) return null;

        string? url = null, sha = null, zipUrl = null, zipSha = null;
        long size = 0, zipSize = 0;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            string? digest = asset.TryGetProperty("digest", out var d) && d.GetString() is string dg && dg.StartsWith("sha256:")
                ? dg["sha256:".Length..] : null;
            if (name.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase))
            {
                url = asset.GetProperty("browser_download_url").GetString();
                size = asset.GetProperty("size").GetInt64();
                sha = digest;
            }
            else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                zipUrl = asset.GetProperty("browser_download_url").GetString();
                zipSize = asset.GetProperty("size").GetInt64();
                zipSha = digest;
            }
        }
        var page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? ReleasesPage : ReleasesPage;
        return new UpdateInfo(latest, tag, url, size, sha, page, zipUrl, zipSize, zipSha);
    }

    /// <summary>Download the installer to a temp file and verify it. Reports 0..1.</summary>
    public static Task<string> DownloadAsync(UpdateInfo info, IProgress<double>? progress, CancellationToken ct = default) =>
        DownloadFileAsync(info.SetupUrl, info.SetupSize, info.Sha256, $"Lagoon-{info.Version}-setup.exe", "installer", progress, ct);

    /// <summary>Download the portable zip to a temp file and verify it. Reports 0..1.</summary>
    public static Task<string> DownloadZipAsync(UpdateInfo info, IProgress<double>? progress, CancellationToken ct = default) =>
        DownloadFileAsync(info.ZipUrl, info.ZipSize, info.ZipSha256, $"Lagoon-{info.Version}-win-x64.zip", "portable zip", progress, ct);

    private static async Task<string> DownloadFileAsync(string? url, long size, string? sha256, string fileName,
                                                        string what, IProgress<double>? progress, CancellationToken ct)
    {
        if (url == null || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"No {what} in this release");

        // no published digest = nothing to check the file against: never run an update we can't verify
        if (string.IsNullOrWhiteSpace(sha256) || sha256.Length != 64)
            throw new InvalidOperationException("This release has no checksum to verify the update with");

        var path = Path.Combine(Path.GetTempPath(), fileName);
        using (var resp = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? size;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(path);
            var buf = new byte[81920];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress?.Report((double)done / total);
            }
        }

        // the file must be exactly what GitHub says it published
        {
            await using var f = File.OpenRead(path);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(f, ct));
            if (!hash.Equals(sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(path);
                throw new InvalidOperationException("The downloaded update failed the integrity check");
            }
        }
        return path;
    }

    /// <summary>Unpack the verified zip into a temp staging folder and return it.</summary>
    public static string ExtractStaging(string zipPath)
    {
        var stagingRoot = Path.Combine(Path.GetTempPath(), "Lagoon-update-" + Guid.NewGuid().ToString("N")[..8]);
        System.IO.Compression.ZipFile.ExtractToDirectory(zipPath, stagingRoot);
        // the release zip holds one Lagoon folder; tolerate files at the root too
        var staging = File.Exists(Path.Combine(stagingRoot, "Lagoon.exe")) ? stagingRoot
            : Path.Combine(stagingRoot, "Lagoon");
        if (!File.Exists(Path.Combine(staging, "Lagoon.exe")))
            throw new InvalidOperationException("The update zip has no Lagoon.exe");
        return staging;
    }

    /// <summary>
    /// The seamless update: swap the staged files into the island's own folder while it is
    /// still running (running files are renamed aside, see PortableUpdate.SwapInPlace), then
    /// start the new version with --restart. The caller releases the single-instance lock and
    /// shuts down right after, so the new pill takes the old one's place with no gap and no
    /// installer window. Throws (with the old files restored) when the swap cannot be done —
    /// the caller then falls back to the installer.
    /// </summary>
    public static void ApplyZipUpdate(string zipPath)
    {
        var staging = ExtractStaging(zipPath);
        var target = AppContext.BaseDirectory.TrimEnd('\\');
        PortableUpdate.SwapInPlace(staging, target);
        Process.Start(new ProcessStartInfo(Path.Combine(target, "Lagoon.exe"), "--restart")
        { UseShellExecute = false, WorkingDirectory = target });
    }

    /// <summary>
    /// The old portable route, kept for compatibility: start the unpacked copy as the helper
    /// that swaps the files once this island exits (see PortableUpdate.Run).
    /// </summary>
    public static void ApplyPortableUpdate(string zipPath)
    {
        var staging = ExtractStaging(zipPath);
        var helper = Path.Combine(staging, "Lagoon.exe");
        var target = AppContext.BaseDirectory.TrimEnd('\\');
        Process.Start(new ProcessStartInfo(helper,
            $"--apply-update \"{staging}\" \"{target}\" {Environment.ProcessId}") { UseShellExecute = false });
    }

    /// <summary>Run the installer quietly; it closes this app, updates it and starts it again.</summary>
    public static void Install(string setupPath) =>
        Process.Start(new ProcessStartInfo(setupPath, "/SILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH=1") { UseShellExecute = true });
}

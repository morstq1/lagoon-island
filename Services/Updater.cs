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
/// publishes). An installed copy runs the installer silently — it closes the island, updates it
/// in place and starts it again. A portable copy downloads the zip and swaps its own files the
/// same way (see PortableUpdate). Nobody has to close the island by hand either way.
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

    /// <summary>
    /// Portable update: unpack the verified zip next to temp and start the unpacked copy as the
    /// helper that swaps the files once this island exits (see PortableUpdate). The caller then
    /// shuts the island down; the helper starts the new version in its place.
    /// </summary>
    public static void ApplyPortableUpdate(string zipPath)
    {
        var stagingRoot = Path.Combine(Path.GetTempPath(), "Lagoon-update-" + Guid.NewGuid().ToString("N")[..8]);
        System.IO.Compression.ZipFile.ExtractToDirectory(zipPath, stagingRoot);
        // the release zip holds one Lagoon folder; tolerate files at the root too
        var staging = File.Exists(Path.Combine(stagingRoot, "Lagoon.exe")) ? stagingRoot
            : Path.Combine(stagingRoot, "Lagoon");
        var helper = Path.Combine(staging, "Lagoon.exe");
        if (!File.Exists(helper)) throw new InvalidOperationException("The update zip has no Lagoon.exe");
        var target = AppContext.BaseDirectory.TrimEnd('\\');
        Process.Start(new ProcessStartInfo(helper,
            $"--apply-update \"{staging}\" \"{target}\" {Environment.ProcessId}") { UseShellExecute = false });
    }

    /// <summary>Run the installer quietly; it closes this app, updates it and starts it again.</summary>
    public static void Install(string setupPath) =>
        Process.Start(new ProcessStartInfo(setupPath, "/SILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH=1") { UseShellExecute = true });
}

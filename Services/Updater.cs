using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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

    /// <summary>The Lagoon Launcher asset of the latest release (the separate games app).</summary>
    public sealed record LauncherAsset(string Url, long Size, string? Sha256);

    /// <summary>
    /// Download LagoonLauncher.exe from the latest release to a temp file, verified against
    /// the SHA-256 digest GitHub publishes — the same trust rule as updates: no digest,
    /// no download. The caller moves it beside the island and starts it. Reports 0..1.
    /// </summary>
    public static async Task<string> DownloadLauncherAsync(IProgress<double>? progress, CancellationToken ct = default)
    {
        var json = await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest", ct);
        var asset = ParseLauncher(json)
            ?? throw new InvalidOperationException("This release has no Lagoon Launcher");
        return await DownloadFileAsync(asset.Url, asset.Size, asset.Sha256,
                                       "LagoonLauncher-download.exe", "Lagoon Launcher", progress, ct);
    }

    /// <summary>GitHub's answer about the latest release: its LagoonLauncher.exe asset, or null.</summary>
    internal static LauncherAsset? ParseLauncher(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("assets", out var assets)) return null;
        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            if (!name.Equals("LagoonLauncher.exe", StringComparison.OrdinalIgnoreCase)) continue;
            string? digest = asset.TryGetProperty("digest", out var d) && d.GetString() is string dg
                             && dg.StartsWith("sha256:") ? dg["sha256:".Length..] : null;
            var url = asset.GetProperty("browser_download_url").GetString();
            if (url == null) return null;
            return new LauncherAsset(url, asset.GetProperty("size").GetInt64(), digest);
        }
        return null;
    }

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
        try
        {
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
        }
        catch
        {
            // cancelled or failed halfway: no partial update file is left behind
            try { File.Delete(path); } catch { /* temp leftovers are fine */ }
            throw;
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
    /// The fast route: download only the changed files of the release zip (see
    /// <see cref="DeltaUpdate"/>) into a staging folder. Returns null when the delta route
    /// cannot be used for this release or download — the caller then takes the full zip.
    /// Cancellation is not a fallback: it propagates.
    /// </summary>
    public static async Task<DeltaUpdate.DeltaResult?> TryDownloadDeltaAsync(
        UpdateInfo info, IProgress<double>? progress, CancellationToken ct = default)
    {
        if (info.ZipUrl == null || !Uri.TryCreate(info.ZipUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            return null;
        // same policy as the full download: a release with no published digest is not trusted
        if (string.IsNullOrWhiteSpace(info.ZipSha256) || info.ZipSha256.Length != 64 || info.ZipSize <= 0)
            return null;
        try
        {
            var target = AppContext.BaseDirectory.TrimEnd('\\');
            return await DeltaUpdate.DownloadAsync(
                (offset, length, token) => FetchRangeAsync(uri, offset, length, token),
                info.ZipSize, target, progress, ct);
        }
        catch (OperationCanceledException) { throw; }   // the user stopped it: not a fallback
        catch (Exception ex)
        {
            // range refused, a broken entry, a network hiccup mid-delta: the full zip
            // download below is the honest way out of all of them
            Log.Write("delta update not used: " + ex.Message);
            return null;
        }
    }

    /// <summary>One HTTP Range request against the release zip. GitHub redirects the download
    /// to a signed githubusercontent.com address; the Range header rides along and the
    /// storage behind it answers 206. Anything else — a 200 (Range ignored), a redirect to
    /// an unexpected host, a short body — is a delta fallback, decided from the headers
    /// before the body is read, so a refused range never downloads the whole zip by accident.</summary>
    private static async Task<byte[]> FetchRangeAsync(Uri uri, long offset, long length, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Range = new RangeHeaderValue(offset, offset + length - 1);
        using var resp = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        var finalHost = resp.RequestMessage?.RequestUri?.Host ?? "";
        if (!IsUsableRangeResponse(resp.StatusCode, resp.Content.Headers.ContentRange?.From, offset)
            || !(finalHost.Equals("github.com", StringComparison.OrdinalIgnoreCase)
                 || finalHost.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)))
            throw new DeltaUpdate.DeltaFallbackException(
                $"range request answered {(int)resp.StatusCode} from {finalHost}");
        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        using var dst = new MemoryStream((int)Math.Min(length, 8 * 1024 * 1024));
        var buf = new byte[81920];
        long done = 0;
        int n;
        while (done < length && (n = await src.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, length - done)), ct)) > 0)
        {
            dst.Write(buf, 0, n);
            done += n;
        }
        if (done != length)
            throw new DeltaUpdate.DeltaFallbackException("a range answer came up short");
        return dst.ToArray();
    }

    /// <summary>A range answer is usable only as 206 Partial Content starting exactly where
    /// asked. A 200 means the server ignored Range and is sending the whole file.</summary>
    internal static bool IsUsableRangeResponse(HttpStatusCode status, long? contentRangeFrom, long offset) =>
        status == HttpStatusCode.PartialContent && contentRangeFrom == offset;

    /// <summary>Apply a downloaded delta: swap the changed files in, rename away the files
    /// the new version dropped, remember the new version's manifest, start it.</summary>
    public static void ApplyDeltaUpdate(DeltaUpdate.DeltaResult delta)
    {
        var target = AppContext.BaseDirectory.TrimEnd('\\');
        PortableUpdate.SwapInPlace(delta.Staging, target, delta.Removed);
        DeltaUpdate.WriteManifest(target, delta.Entries);
        try { Directory.Delete(delta.Staging, recursive: true); } catch { /* temp leftovers are fine */ }
        Process.Start(new ProcessStartInfo(Path.Combine(target, "Lagoon.exe"), "--restart")
        { UseShellExecute = false, WorkingDirectory = target });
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
        // remember what this version consists of (from the zip's own directory) so the next
        // update can go the fast delta route and drop files this version no longer carries
        IReadOnlyList<DeltaUpdate.ZipEntryInfo>? entries = null;
        IReadOnlyCollection<string>? removed = null;
        try
        {
            entries = ReadZipEntries(zipPath);
            var old = DeltaUpdate.ReadManifest(target);
            if (old != null)
            {
                var present = entries.Select(e => e.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
                removed = old.Select(m => m.Name)
                    .Where(name => DeltaUpdate.IsSafeRelativePath(name) && !present.Contains(name)
                                   && File.Exists(Path.Combine(target, name.Replace('/', Path.DirectorySeparatorChar))))
                    .ToList();
            }
        }
        catch (Exception ex) { Log.Write("update manifest read: " + ex.Message); }
        PortableUpdate.SwapInPlace(staging, target, removed);
        if (entries != null) DeltaUpdate.WriteManifest(target, entries);
        try { Directory.Delete(staging, recursive: true); } catch { /* temp leftovers are fine */ }
        Process.Start(new ProcessStartInfo(Path.Combine(target, "Lagoon.exe"), "--restart")
        { UseShellExecute = false, WorkingDirectory = target });
    }

    /// <summary>The entries of a zip already on disk, via the same central-directory parsing
    /// the delta route uses over the network.</summary>
    private static IReadOnlyList<DeltaUpdate.ZipEntryInfo> ReadZipEntries(string zipPath)
    {
        using var file = File.OpenRead(zipPath);
        long size = file.Length;
        long tailLength = Math.Min(size, 22 + 65535 + 1024);
        var tail = new byte[tailLength];
        file.Seek(size - tailLength, SeekOrigin.Begin);
        file.ReadExactly(tail);
        var (cdOffset, cdSize, count) = DeltaUpdate.ParseEndOfCentralDirectory(tail, size);
        var cd = new byte[cdSize];
        file.Seek(cdOffset, SeekOrigin.Begin);
        file.ReadExactly(cd);
        return DeltaUpdate.Normalize(DeltaUpdate.ParseCentralDirectory(cd, count));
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

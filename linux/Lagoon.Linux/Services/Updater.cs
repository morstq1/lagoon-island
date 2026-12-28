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
/// publishes). Linux assets: a .AppImage (replaces the running AppImage) or a linux zip/tar.gz
/// swapped in place (see PortableUpdate.SwapInPlace). Windows assets are ignored.
/// NOTE: Repo still points at the Windows repo — the coordinator must set the Linux one.
/// </summary>
public static class Updater
{
    public const string Repo = "morstq1/lagoon-island";
    public static string ReleasesPage => $"https://github.com/{Repo}/releases/latest";

    public sealed record UpdateInfo(Version Version, string Tag, string? SetupUrl, long SetupSize, string? Sha256, string PageUrl,
                                    string? ZipUrl = null, long ZipSize = 0, string? ZipSha256 = null,
                                    string? DebUrl = null, long DebSize = 0, string? DebSha256 = null);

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

    /// <summary>True when this copy can update itself (AppImage or a writable portable folder).</summary>
    public static bool CanSelfUpdate => !Uninstaller.IsDevBuild
        && (LinuxEnv.IsAppImage || CanWrite(AppContext.BaseDirectory));

    private static bool CanWrite(string dir)
    {
        try { var probe = Path.Combine(dir, ".lagoon-write-probe"); File.WriteAllText(probe, ""); File.Delete(probe); return true; }
        catch { return false; }
    }

    private static string? BinaryIn(string dir) =>
        new[] { "Lagoon", "LagoonLinux", "lagoon" }.Select(n => Path.Combine(dir, n)).FirstOrDefault(File.Exists);

    private static void Relaunch(string target)
    {
        var exe = BinaryIn(target) ?? LinuxEnv.SelfExe;
        LinuxEnv.Chmod(exe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        LinuxEnv.StartDetached(exe, ["--restart"]);
    }

    /// <summary>A build from the source tree: it never updates itself, portable or not.</summary>
    public static bool IsDevBuild => Uninstaller.IsDevBuild;

    /// <summary>How an update is applied.</summary>
    public enum Route
    {
        /// <summary>Archive swap in place, island stays on screen (the normal way).</summary>
        ZipSwap,
        /// <summary>The AppImage replacement (fallback: no archive in the release).</summary>
        Installer,
        /// <summary>No in-place route: open the release page and let the user download by hand.</summary>
        ReleasePage,
        /// <summary>Installed from the .deb: download the new .deb (verified) and open it with the package manager.</summary>
        DebPackage,
    }

    /// <summary>Running from the .deb install (/opt/lagoon): updates come as a new .deb, not a file swap.</summary>
    public static bool IsDebInstall =>
        AppContext.BaseDirectory.TrimEnd('/').Equals("/opt/lagoon", StringComparison.Ordinal);

    /// <summary>
    /// Pick the update route. The archive swap wins whenever the release carries a Linux
    /// archive; the AppImage route is for AppImage copies without one.
    /// </summary>
    public static Route ChooseRoute(UpdateInfo info, bool isDevBuild, bool installed) =>
        ChooseRoute(info, isDevBuild, installed, IsDebInstall);

    internal static Route ChooseRoute(UpdateInfo info, bool isDevBuild, bool installed, bool debInstall)
    {
        if (isDevBuild) return Route.ReleasePage;
        if (debInstall && info.DebUrl != null) return Route.DebPackage;
        if (info.ZipUrl != null) return Route.ZipSwap;
        if (installed && info.SetupUrl != null) return Route.Installer;
        return Route.ReleasePage;
    }

    /// <summary>
    /// A release tag Lagoon for Linux may update from: "v3.0.0", "3.0.0",
    /// "v3.0.0-linux", "v3.0.0-linux-x64". Anything else (a Windows tag, a
    /// prerelease suffix, junk) is not ours and never becomes an update.
    /// </summary>
    internal static bool TryParseTag(string? tag, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(tag)) return false;
        var m = System.Text.RegularExpressions.Regex.Match(tag.Trim(),
            @"^[vV]?(\d+)\.(\d+)\.(\d+)(?:-linux(?:-x64|-amd64)?)?$");
        if (!m.Success) return false;
        version = new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value),
            int.Parse(m.Groups[3].Value));
        return true;
    }

    /// <summary>Strictly a Linux asset of ours: never a Windows build, never a
    /// generic archive that could be anything.</summary>
    internal static bool IsLinuxAsset(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower.Contains("win") || lower.EndsWith(".exe") || lower.EndsWith(".msi")
            || lower.EndsWith(".dmg") || lower.EndsWith(".pkg")) return false;
        if (lower.EndsWith(".appimage"))
            return lower.Contains("lagoon") && (lower.Contains("x86_64") || lower.Contains("amd64") || lower.Contains("linux"));
        if (lower.EndsWith(".deb"))
            return lower.StartsWith("lagoon") && lower.Contains("amd64");
        if (lower.EndsWith(".zip") || lower.EndsWith(".tar.gz") || lower.EndsWith(".tgz"))
            return lower.Contains("lagoon") && lower.Contains("linux");
        return false;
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
        if (!TryParseTag(tag, out var latest)) return null;
        if (latest <= current) return null;

        string? url = null, sha = null, zipUrl = null, zipSha = null, debUrl = null, debSha = null;
        long size = 0, zipSize = 0, debSize = 0;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            if (!IsLinuxAsset(name)) continue;
            string? digest = asset.TryGetProperty("digest", out var d) && d.GetString() is string dg && dg.StartsWith("sha256:")
                ? dg["sha256:".Length..] : null;
            var lower = name.ToLowerInvariant();
            if (lower.EndsWith(".appimage"))
            {
                url = asset.GetProperty("browser_download_url").GetString();
                size = asset.GetProperty("size").GetInt64();
                sha = digest;
            }
            else if (lower.EndsWith(".deb"))
            {
                debUrl = asset.GetProperty("browser_download_url").GetString();
                debSize = asset.GetProperty("size").GetInt64();
                debSha = digest;
            }
            else if (zipUrl == null)
            {
                zipUrl = asset.GetProperty("browser_download_url").GetString();
                zipSize = asset.GetProperty("size").GetInt64();
                zipSha = digest;
            }
        }
        var page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? ReleasesPage : ReleasesPage;
        return new UpdateInfo(latest, tag, url, size, sha, page, zipUrl, zipSize, zipSha,
            debUrl, debSize, debSha);
    }

    /// <summary>Download the AppImage to a temp file and verify it. Reports 0..1.</summary>
    public static Task<string> DownloadAsync(UpdateInfo info, IProgress<double>? progress, CancellationToken ct = default) =>
        DownloadFileAsync(info.SetupUrl, info.SetupSize, info.Sha256, $"Lagoon-{info.Version}.AppImage", "AppImage", progress, ct);

    /// <summary>Download the portable archive to a temp file and verify it. Reports 0..1.</summary>
    public static Task<string> DownloadZipAsync(UpdateInfo info, IProgress<double>? progress, CancellationToken ct = default) =>
        DownloadFileAsync(info.ZipUrl, info.ZipSize, info.ZipSha256,
            $"Lagoon-{info.Version}-linux-x64" + (info.ZipUrl?.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) == true ? ".tar.gz" : ".zip"),
            "portable archive", progress, ct);

    /// <summary>Download the .deb to a temp file and verify it. Reports 0..1.</summary>
    public static Task<string> DownloadDebAsync(UpdateInfo info, IProgress<double>? progress, CancellationToken ct = default) =>
        DownloadFileAsync(info.DebUrl, info.DebSize, info.DebSha256,
            $"lagoon_{info.Version.ToString(3)}_amd64.deb", ".deb package", progress, ct);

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
            var target = AppContext.BaseDirectory.TrimEnd('/');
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
        var target = AppContext.BaseDirectory.TrimEnd('/');
        PortableUpdate.SwapInPlace(delta.Staging, target, delta.Removed);
        DeltaUpdate.WriteManifest(target, delta.Entries);
        try { Directory.Delete(delta.Staging, recursive: true); } catch { /* temp leftovers are fine */ }
        Relaunch(target);
    }

    /// <summary>Unpack the verified archive (zip or tar.gz) into a temp staging folder and return it.</summary>
    public static string ExtractStaging(string zipPath)
    {
        var stagingRoot = Path.Combine(Path.GetTempPath(), "Lagoon-update-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(stagingRoot);
        if (zipPath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) || zipPath.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
        {
            using var fs = File.OpenRead(zipPath);
            using var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress);
            System.Formats.Tar.TarFile.ExtractToDirectory(gz, stagingRoot, overwriteFiles: true);
        }
        else System.IO.Compression.ZipFile.ExtractToDirectory(zipPath, stagingRoot);
        // the release archive holds one Lagoon folder; tolerate files at the root too
        var staging = BinaryIn(stagingRoot) != null ? stagingRoot
            : Directory.EnumerateDirectories(stagingRoot).FirstOrDefault(d => BinaryIn(d) != null)
              ?? Path.Combine(stagingRoot, "Lagoon");
        if (BinaryIn(staging) == null)
            throw new InvalidOperationException("The update archive has no Lagoon binary");
        return staging;
    }

    /// <summary>
    /// The seamless update: swap the staged files into the island's own folder while it is
    /// still running (running files are renamed aside, see PortableUpdate.SwapInPlace), then
    /// start the new version with --restart. The caller releases the single-instance lock and
    /// shuts down right after, so the new pill takes the old one's place with no gap and no
    /// Throws (with the old files restored) when the swap cannot be done —
    /// the caller then falls back to the AppImage route.
    /// </summary>
    public static void ApplyZipUpdate(string zipPath)
    {
        var staging = ExtractStaging(zipPath);
        var target = AppContext.BaseDirectory.TrimEnd('/');
        // remember what this version consists of (from the zip's own directory) so the next
        // update can go the fast delta route and drop files this version no longer carries
        IReadOnlyList<DeltaUpdate.ZipEntryInfo>? entries = null;
        IReadOnlyCollection<string>? removed = null;
        try
        {
            if (!zipPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("tar.gz: no delta manifest");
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
        Relaunch(target);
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
        var helper = BinaryIn(staging) ?? throw new InvalidOperationException("no Lagoon binary in staging");
        var target = AppContext.BaseDirectory.TrimEnd('/');
        LinuxEnv.Chmod(helper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        LinuxEnv.StartDetached(helper, ["--apply-update", staging, target, Environment.ProcessId.ToString()]);
    }

    /// <summary>
    /// Apply a downloaded AppImage: replace the running one in place and
    /// relaunch. Without a running AppImage, just open the file location.
    /// </summary>
    public static void Install(string setupPath)
    {
        var current = Environment.GetEnvironmentVariable("APPIMAGE");
        if (string.IsNullOrEmpty(current) || !File.Exists(current))
        {
            LinuxEnv.Reveal(setupPath);
            return;
        }
        var aside = current + PortableUpdate.OldSuffix;
        try { if (File.Exists(aside)) File.Delete(aside); } catch { /* leftover */ }
        File.Move(current, aside);
        try
        {
            File.Copy(setupPath, current);
            LinuxEnv.Chmod(current, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
        catch { File.Move(aside, current, overwrite: true); throw; }
        LinuxEnv.StartDetached(current, ["--restart"]);
    }
}

using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows.Media.Imaging;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace Lagoon.Services;

/// <summary>
/// One installed game, wherever it came from. <see cref="LaunchTarget"/> is what to hand to
/// Process.Start with UseShellExecute: an .exe/.lnk path, or a launcher URI
/// (steam://rungameid/…, com.epicgames.launcher://apps/…).
/// <see cref="CoverPath"/> is a local cover image when the launcher keeps one on disk (Steam does);
/// <see cref="IconPath"/> is an .ico/.exe the UI can extract an icon from. Either may be null —
/// the UI then draws its own placeholder, never a made-up cover.
/// </summary>
public sealed record GameEntry(
    string Id,
    string Name,
    string Source,
    string LaunchTarget,
    string? InstallDir = null,
    string? CoverPath = null,
    string? IconPath = null,
    string? CoverUrl = null);

/// <summary>What an Epic scan actually did: folders searched, manifests seen, games listed,
/// and why the rest were skipped. Shown in the launcher when the Epic section is empty.</summary>
public sealed record EpicDiagnostics(
    IReadOnlyList<string> SearchedDirs,
    int Manifests,
    int Listed,
    int Incomplete,
    int Plugins,
    int Unnamed,
    int NoTarget,
    int FromInstallFolders,
    string? ManualFolder)
{
    public static readonly EpicDiagnostics Empty = new([], 0, 0, 0, 0, 0, 0, 0, null);
}

/// <summary>One full library scan: the games plus the Epic diagnostics.</summary>
public sealed record DiscoverResult(List<GameEntry> Games, EpicDiagnostics Epic);

/// <summary>
/// The Lagoon Launcher engine (the island itself has no games tab; this file lives in the
/// launcher app). Finds the games already installed on this PC — Steam, Epic, GOG, Xbox (only what is installed
/// locally; the cloud Game Pass library is not readable without the Xbox account) and shortcuts
/// that live in obviously-game folders. Everything is read-only and needs no admin rights: registry values any
/// user may read, plus the launchers' own manifest files. Nothing is invented: a game is listed
/// only when a manifest/registry entry/shortcut for it is really there, and every read failure is
/// logged and skipped instead of breaking the whole scan. "Вручную" entries are added by the UI,
/// not discovered here.
/// </summary>
public static class GameLibrary
{
    public const string SourceSteam = "Steam";
    public const string SourceEpic = "Epic";
    public const string SourceGog = "GOG";
    public const string SourceManual = "Вручную";
    public const string SourceShortcut = "Ярлык";
    public const string SourceXbox = "Xbox";

    /// <summary>
    /// All discovered games, de-duplicated by name+source and sorted by name, plus the Epic
    /// search diagnostics (where we looked, what we found) so an empty Epic section can say
    /// honestly why. <paramref name="epicFolder"/> is a folder the user pointed at by hand.
    /// Never throws.
    /// </summary>
    public static DiscoverResult Discover(string? epicFolder = null)
    {
        var all = new List<GameEntry>();
        var epic = EpicDiagnostics.Empty;
        AddSafely(all, "steam", DiscoverSteam);
        AddSafely(all, "epic", () =>
        {
            var (games, diag) = DiscoverEpic(epicFolder);
            epic = diag;
            return games;
        });
        AddSafely(all, "gog", DiscoverGog);
        AddSafely(all, "xbox", DiscoverXbox);
        AddSafely(all, "shortcuts", DiscoverShortcuts);
        return new DiscoverResult(DedupeAndSort(all), epic);
    }

    private static void AddSafely(List<GameEntry> all, string what, Func<List<GameEntry>> scan)
    {
        try { all.AddRange(scan()); }
        catch (Exception ex) { Log.Write($"games: {what} scan: {ex.GetType().Name}: {ex.Message}"); }
    }

    /// <summary>
    /// One entry per name+source (the same game in Steam and as a shortcut stays two entries —
    /// they launch differently), preferring the copy that has a cover; sorted by name.
    /// </summary>
    internal static List<GameEntry> DedupeAndSort(IEnumerable<GameEntry> entries)
    {
        var byKey = new Dictionary<string, GameEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries)
        {
            if (string.IsNullOrWhiteSpace(e.Name) || string.IsNullOrWhiteSpace(e.LaunchTarget)) continue;
            var key = e.Name.Trim() + "\n" + e.Source;
            if (!byKey.TryGetValue(key, out var kept) || Better(e, kept))
                byKey[key] = e;
        }
        return byKey.Values
            .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(e => e.Source, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Which copy of the same game to keep: one with a cover, then one launched
    /// through its launcher URI (auth/updates handled) over a bare .exe.</summary>
    private static bool Better(GameEntry candidate, GameEntry kept)
    {
        if ((candidate.CoverPath != null) != (kept.CoverPath != null)) return candidate.CoverPath != null;
        return candidate.LaunchTarget.Contains("://") && !kept.LaunchTarget.Contains("://");
    }

    // ---------- Steam ----------

    private static List<GameEntry> DiscoverSteam()
    {
        var games = new List<GameEntry>();
        var steamPath = SteamPath();
        if (steamPath == null) return games;

        foreach (var library in SteamLibraries(steamPath))
        {
            var steamApps = Path.Combine(library, "steamapps");
            string[] manifests;
            try
            {
                if (!Directory.Exists(steamApps)) continue;
                manifests = Directory.GetFiles(steamApps, "appmanifest_*.acf");
            }
            catch (Exception ex)
            {
                Log.Write($"games: steam library {library}: {ex.GetType().Name}: {ex.Message}");
                continue;
            }

            foreach (var manifest in manifests)
            {
                try
                {
                    var app = ParseAcf(File.ReadAllText(manifest));
                    if (string.IsNullOrWhiteSpace(app.AppId) || !app.AppId.All(char.IsDigit)) continue;
                    if (string.IsNullOrWhiteSpace(app.Name) || IsSkippedSteamName(app.Name)) continue;

                    var installDir = string.IsNullOrWhiteSpace(app.InstallDir)
                        ? null
                        : Path.Combine(steamApps, "common", app.InstallDir);
                    games.Add(new GameEntry(
                        Id: "steam:" + app.AppId,
                        Name: app.Name.Trim(),
                        Source: SourceSteam,
                        LaunchTarget: "steam://rungameid/" + app.AppId,
                        InstallDir: installDir,
                        CoverPath: SteamCover(steamPath, app.AppId),
                        IconPath: FirstExisting(
                            Path.Combine(steamPath, "appcache", "librarycache", app.AppId + "_icon.jpg"),
                            Path.Combine(steamPath, "appcache", "librarycache", app.AppId, "icon.jpg")),
                        // Steam's public CDN banner, fetched into our own cache when the local
                        // librarycache has no art (a game never opened in the new library UI)
                        CoverUrl: $"https://cdn.cloudflare.steamstatic.com/steam/apps/{app.AppId}/library_600x900.jpg"));
                }
                catch (Exception ex)
                {
                    Log.Write($"games: steam manifest {manifest}: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
        return games;
    }

    private static string? SteamPath()
    {
        // HKCU first (where Steam itself writes it, forward slashes and all), then the 32-bit HKLM view.
        var path = RegistryString(RegistryHive.CurrentUser, RegistryView.Default,
                       @"Software\Valve\Steam", "SteamPath")
                   ?? RegistryString(RegistryHive.LocalMachine, RegistryView.Registry32,
                       @"Software\Valve\Steam", "InstallPath")
                   ?? RegistryString(RegistryHive.LocalMachine, RegistryView.Registry64,
                       @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        if (string.IsNullOrWhiteSpace(path)) return null;
        path = path.Trim().Replace('/', '\\').TrimEnd('\\');
        return Directory.Exists(path) ? path : null;
    }

    private static List<string> SteamLibraries(string steamPath)
    {
        var libraries = new List<string> { steamPath };
        foreach (var vdf in new[]
                 {
                     Path.Combine(steamPath, "steamapps", "libraryfolders.vdf"),
                     Path.Combine(steamPath, "config", "libraryfolders.vdf"),
                 })
        {
            try
            {
                if (!File.Exists(vdf)) continue;
                libraries.AddRange(ParseLibraryFolders(File.ReadAllText(vdf)));
                break;   // the first file that exists is the current one
            }
            catch (Exception ex)
            {
                Log.Write($"games: steam libraryfolders {vdf}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        return libraries
            .Select(p => p.Trim().Replace('/', '\\').TrimEnd('\\'))
            .Where(p => p.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string? SteamCover(string steamPath, string appId)
    {
        var cache = Path.Combine(steamPath, "appcache", "librarycache");
        // portrait cover first; Steam has kept it both flat (<id>_library_600x900.jpg)
        // and in a per-app folder (<id>\library_600x900.jpg), likewise the wide header
        return FirstExisting(
            Path.Combine(cache, appId + "_library_600x900.jpg"),
            Path.Combine(cache, appId, "library_600x900.jpg"),
            Path.Combine(cache, appId + "_header.jpg"),
            Path.Combine(cache, appId, "header.jpg"),
            Path.Combine(cache, appId + "_library_hero.jpg"),
            Path.Combine(cache, appId, "library_hero.jpg"),
            Path.Combine(cache, appId + "_capsule_616x353.jpg"),
            Path.Combine(cache, appId, "capsule_616x353.jpg"));
    }

    /// <summary>Steam "apps" that are runtimes/redistributables, not games.</summary>
    internal static bool IsSkippedSteamName(string name) =>
        name.Contains("redistributable", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Steamworks Common", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase);

    // ---------- Epic ----------

    /// <summary>
    /// Where Epic keeps its *.item manifests. The default is under ProgramData, but the
    /// launcher records its real data folder in the registry (AppDataPath) — a launcher
    /// installed/moved to another drive keeps the manifests there, and looking only in
    /// ProgramData finds no Epic games at all on such a PC. Per-user installs keep them
    /// under LocalAppData instead.
    /// </summary>
    internal static List<string> EpicManifestDirs(
        IEnumerable<string?> appDataPaths, string programData, string? localAppData = null)
    {
        var dirs = new List<string>();
        void Add(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            dir = dir.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
            if (dir.Length == 0) return;
            if (!dirs.Contains(dir, StringComparer.OrdinalIgnoreCase)) dirs.Add(dir);
        }
        // backslash joins, not Path.Combine: these are Windows paths by construction
        foreach (var appData in appDataPaths)
        {
            if (string.IsNullOrWhiteSpace(appData)) continue;
            var root = appData.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
            Add(root + @"\Manifests");          // AppDataPath = ...\EpicGamesLauncher\Data
            Add(root + @"\Data\Manifests");    // AppDataPath = ...\EpicGamesLauncher
        }
        Add(programData.TrimEnd('\\') + @"\Epic\EpicGamesLauncher\Data\Manifests");
        Add(programData.TrimEnd('\\') + @"\Epic\UnrealEngineLauncher\Data\Manifests");
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            var root = localAppData.TrimEnd('\\');
            Add(root + @"\EpicGamesLauncher\Data\Manifests");
            Add(root + @"\Epic\EpicGamesLauncher\Data\Manifests");
            Add(root + @"\UnrealEngineLauncher\Data\Manifests");
        }
        return dirs;
    }

    /// <summary>
    /// Candidate manifest folders under a folder the user pointed at by hand: whatever level
    /// they picked (the Manifests folder itself, Data, EpicGamesLauncher, an Epic root),
    /// one of these is the real one. The picked folder is also walked for *.item files.
    /// </summary>
    internal static List<string> EpicManualDirs(string folder)
    {
        var root = folder.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
        var dirs = new List<string>();
        foreach (var suffix in new[]
                 {
                     "", "Manifests", @"Data\Manifests", @"EpicGamesLauncher\Data\Manifests",
                     @"Epic\EpicGamesLauncher\Data\Manifests",
                     @"UnrealEngineLauncher\Data\Manifests",
                 })
        {
            var dir = suffix.Length == 0 ? root : root + "\\" + suffix;
            if (!dirs.Contains(dir, StringComparer.OrdinalIgnoreCase)) dirs.Add(dir);
        }
        return dirs;
    }

    private static List<string?> EpicAppDataPaths()
    {
        var paths = new List<string?>();
        // every registry view Epic has been seen writing to: 32-bit HKLM (the usual one),
        // 64-bit HKLM with and without WOW6432Node, and per-user HKCU
        foreach (var (hive, view, key) in new[]
                 {
                     (RegistryHive.LocalMachine, RegistryView.Registry32, @"Software\Epic Games\EpicGamesLauncher"),
                     (RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher"),
                     (RegistryHive.LocalMachine, RegistryView.Registry64, @"Software\Epic Games\EpicGamesLauncher"),
                     (RegistryHive.CurrentUser, RegistryView.Default, @"Software\Epic Games\EpicGamesLauncher"),
                     (RegistryHive.CurrentUser, RegistryView.Registry32, @"Software\Epic Games\EpicGamesLauncher"),
                     (RegistryHive.LocalMachine, RegistryView.Registry32, @"Software\Microsoft\Windows\CurrentVersion\Uninstall\EpicGamesLauncher"),
                     (RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\EpicGamesLauncher"),
                     (RegistryHive.CurrentUser, RegistryView.Default, @"Software\Microsoft\Windows\CurrentVersion\Uninstall\EpicGamesLauncher"),
                 })
        {
            paths.Add(RegistryString(hive, view, key, "AppDataPath"));
            paths.Add(RegistryString(hive, view, key, "InstallLocation"));
            paths.Add(RegistryString(hive, view, key, "InstallPath"));
        }
        return paths;
    }

    /// <summary>
    /// Manifest folders in the typical Epic places on every fixed drive (another Windows
    /// install, a launcher moved to D:, ...). Existence-checked only — cheap.
    /// </summary>
    private static List<string> EpicDriveManifestDirs()
    {
        var dirs = new List<string>();
        foreach (var root in FixedDriveRoots())
            foreach (var suffix in new[]
                     {
                         @"ProgramData\Epic\EpicGamesLauncher\Data\Manifests",
                         @"ProgramData\Epic\UnrealEngineLauncher\Data\Manifests",
                         @"EpicGamesLauncher\Data\Manifests",
                         @"Epic Games\EpicGamesLauncher\Data\Manifests",
                         @"Games\EpicGamesLauncher\Data\Manifests",
                     })
            {
                var dir = Path.Combine(root, suffix);
                if (Directory.Exists(dir)) dirs.Add(dir);
            }
        return dirs;
    }

    /// <summary>
    /// The MS Store build of the launcher keeps its data inside its package folder:
    /// %LOCALAPPDATA%\Packages\EpicGames...*\...\Manifests. Bounded walk, name match only.
    /// </summary>
    private static List<string> EpicPackageManifestDirs(string localAppData)
    {
        var dirs = new List<string>();
        try
        {
            var packages = Path.Combine(localAppData, "Packages");
            if (!Directory.Exists(packages)) return dirs;
            foreach (var package in Directory.GetDirectories(packages, "Epic*"))
                dirs.AddRange(FindNamedDirs(package, "Manifests", maxDepth: 4));
        }
        catch (Exception ex)
        {
            Log.Write($"games: epic packages: {ex.GetType().Name}: {ex.Message}");
        }
        return dirs;
    }

    private static IEnumerable<string> FindNamedDirs(string root, string name, int maxDepth)
    {
        if (maxDepth < 0) yield break;
        string[] children;
        try { children = Directory.GetDirectories(root); }
        catch { yield break; }
        foreach (var child in children)
        {
            if (FileNameOf(child).Equals(name, StringComparison.OrdinalIgnoreCase))
                yield return child;
            else
                foreach (var deeper in FindNamedDirs(child, name, maxDepth - 1))
                    yield return deeper;
        }
    }

    private static List<string> FixedDriveRoots()
    {
        var roots = new List<string>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
                if (drive.IsReady && drive.DriveType == DriveType.Fixed)
                    roots.Add(drive.RootDirectory.FullName);
        }
        catch (Exception ex) { Log.Write($"games: drives: {ex.GetType().Name}: {ex.Message}"); }
        return roots;
    }

    /// <summary>*.item files in a folder and its subfolders (bounded), never throws.</summary>
    internal static List<string> EpicManifestFiles(string dir, int maxDepth = 3)
    {
        var files = new List<string>();
        void Walk(string current, int depth)
        {
            try
            {
                files.AddRange(Directory.GetFiles(current, "*.item"));
                if (depth <= 0) return;
                foreach (var child in Directory.GetDirectories(current))
                    Walk(child, depth - 1);
            }
            catch (Exception ex)
            {
                Log.Write($"games: epic manifests {current}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        if (Directory.Exists(dir)) Walk(dir, maxDepth);
        return files;
    }

    private static (List<GameEntry> Games, EpicDiagnostics Diag) DiscoverEpic(string? manualFolder)
    {
        var games = new List<GameEntry>();
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dirs = EpicManifestDirs(EpicAppDataPaths(),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), localAppData);
        foreach (var extra in EpicDriveManifestDirs().Concat(EpicPackageManifestDirs(localAppData)))
            if (!dirs.Contains(extra, StringComparer.OrdinalIgnoreCase)) dirs.Add(extra);
        var manual = string.IsNullOrWhiteSpace(manualFolder) ? null : manualFolder.Trim();
        if (manual != null)
            foreach (var dir in EpicManualDirs(manual))
                if (!dirs.Contains(dir, StringComparer.OrdinalIgnoreCase)) dirs.Insert(0, dir);

        int manifests = 0, incomplete = 0, noTarget = 0, unnamed = 0, plugins = 0;
        var searched = new List<string>();
        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            searched.Add(dir);
            // a hand-picked folder is walked deeper: the user may have picked a games root
            var files = EpicManifestFiles(dir, manual != null && dir.StartsWith(manual, StringComparison.OrdinalIgnoreCase) ? 5 : 3);
            foreach (var manifest in files)
            {
                if (!seenFiles.Add(manifest)) continue;
                manifests++;
                try
                {
                    var app = ParseEpicManifest(File.ReadAllText(manifest));
                    string? name = EpicDisplayName(app);
                    if (app == null || name == null) { unnamed++; continue; }
                    if (app.IsPlugin) { plugins++; continue; }   // engine/plugin entries, not games
                    if (app.IsIncompleteInstall) { incomplete++; continue; }   // still downloading
                    // A manifest can outlive the install. Keep the game when the launcher URI
                    // can still start/repair it; drop only entries with no launch target.
                    bool folderGone = !string.IsNullOrWhiteSpace(app.InstallLocation)
                                      && !Directory.Exists(app.InstallLocation);
                    var target = EpicLaunchTarget(app);
                    if (target == null) { noTarget++; continue; }
                    if (folderGone)
                        Log.Write($"games: epic '{name}': install folder missing ({app.InstallLocation}), keeping launcher entry");

                    games.Add(new GameEntry(
                        Id: "epic:" + (app.AppName ?? app.CatalogItemId ?? name),
                        Name: name,
                        Source: SourceEpic,
                        LaunchTarget: target,
                        InstallDir: string.IsNullOrWhiteSpace(app.InstallLocation) ? null : app.InstallLocation,
                        CoverPath: EpicLocalCover(app),
                        IconPath: EpicExePath(app),
                        CoverUrl: EpicCatalogCoverUrl(app)));
                }
                catch (Exception ex)
                {
                    Log.Write($"games: epic manifest {manifest}: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        // No (or not all) manifests: an installed Epic game folder always carries a .egstore
        // folder. Scan the typical Epic Games roots on every drive (and the hand-picked one)
        // for those; the manifest copy of a game wins the de-dupe (launcher URI over bare exe).
        int fromFolders = 0;
        foreach (var entry in EpicGamesFromInstallFolders(manual))
        {
            if (games.Any(g => g.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase))) continue;
            games.Add(entry);
            fromFolders++;
        }

        var diag = new EpicDiagnostics(
            SearchedDirs: searched.Count > 0 ? searched : dirs,
            Manifests: manifests, Listed: games.Count, Incomplete: incomplete,
            Plugins: plugins, Unnamed: unnamed, NoTarget: noTarget,
            FromInstallFolders: fromFolders, ManualFolder: manual);
        Log.Write($"games: epic dirs=[{string.Join("; ", dirs)}] existing=[{string.Join("; ", searched)}] " +
                  $"manifests={manifests} listed={games.Count} fromFolders={fromFolders} " +
                  $"skipped incomplete={incomplete} noTarget={noTarget} unnamed={unnamed} plugins={plugins}" +
                  (manual != null ? $" manual={manual}" : ""));
        return (games, diag);
    }

    /// <summary>DisplayName, else AppName, else the install folder's name — a manifest with
    /// an empty DisplayName is still a real installed game.</summary>
    internal static string? EpicDisplayName(EpicApp? app)
    {
        if (app == null) return null;
        if (!string.IsNullOrWhiteSpace(app.DisplayName)) return app.DisplayName.Trim();
        if (!string.IsNullOrWhiteSpace(app.AppName)) return app.AppName.Trim();
        if (!string.IsNullOrWhiteSpace(app.InstallLocation))
        {
            var folder = FileNameOf(app.InstallLocation);
            if (folder.Length > 0) return folder;
        }
        return null;
    }

    /// <summary>
    /// Installed Epic games found by their install folders: a subfolder of a typical
    /// "Epic Games" root that contains a .egstore folder and a real game exe.
    /// </summary>
    private static List<GameEntry> EpicGamesFromInstallFolders(string? manualFolder)
    {
        var games = new List<GameEntry>();
        var roots = new List<string>();
        foreach (var drive in FixedDriveRoots())
            foreach (var suffix in new[]
                     {
                         @"Program Files\Epic Games", @"Program Files (x86)\Epic Games",
                         "Epic Games", @"Games\Epic Games",
                     })
            {
                var root = Path.Combine(drive, suffix);
                if (Directory.Exists(root)) roots.Add(root);
            }
        if (!string.IsNullOrWhiteSpace(manualFolder) && Directory.Exists(manualFolder))
        {
            roots.Insert(0, manualFolder);
            // the picked folder may itself be one game folder
            if (EpicEntryFromInstallFolder(manualFolder) is { } single) games.Add(single);
        }
        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string[] children;
            try { children = Directory.GetDirectories(root); }
            catch (Exception ex)
            {
                Log.Write($"games: epic install root {root}: {ex.GetType().Name}: {ex.Message}");
                continue;
            }
            foreach (var child in children)
            {
                if (FileNameOf(child).Equals("Launcher", StringComparison.OrdinalIgnoreCase)) continue;
                if (EpicEntryFromInstallFolder(child) is { } entry) games.Add(entry);
            }
        }
        return games;
    }

    private static GameEntry? EpicEntryFromInstallFolder(string dir)
    {
        try
        {
            if (!Directory.Exists(Path.Combine(dir, ".egstore"))) return null;
            var exe = FindGameExe(dir);
            if (exe == null) return null;
            var name = FileNameOf(dir);
            if (name.Length == 0) return null;
            return new GameEntry(
                Id: "epic-folder:" + dir,
                Name: name,
                Source: SourceEpic,
                LaunchTarget: exe,
                InstallDir: dir,
                CoverPath: EpicLocalCover(new EpicApp(null, dir, null, null, null, null, false)),
                IconPath: exe);
        }
        catch (Exception ex)
        {
            Log.Write($"games: epic install folder {dir}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>The biggest real exe in a game folder (helpers filtered), bounded walk.</summary>
    private static string? FindGameExe(string dir)
    {
        try
        {
            var walk = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                MaxRecursionDepth = 4,
            };
            var candidates = Directory.EnumerateFiles(dir, "*.exe", walk)
                .Where(p => !p.Contains(@"\.egstore\", StringComparison.OrdinalIgnoreCase))
                .Select(p => (Path: p, Length: SafeLength(p)))
                .ToList();
            return PickGameExecutable(candidates);
        }
        catch (Exception ex)
        {
            Log.Write($"games: epic exe search {dir}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Epic sometimes drops cover art into the game's .egstore folder; take it when it is there.</summary>
    private static string? EpicLocalCover(EpicApp app)
    {
        if (string.IsNullOrWhiteSpace(app.InstallLocation)) return null;
        var egstore = Path.Combine(app.InstallLocation, ".egstore");
        try
        {
            if (!Directory.Exists(egstore)) return null;
            return Directory.EnumerateFiles(egstore, "*.jpg", SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles(egstore, "*.png", SearchOption.AllDirectories))
                .OrderByDescending(f => new FileInfo(f).Length)
                .FirstOrDefault(f => new FileInfo(f).Length > 8 * 1024);
        }
        catch { return null; }
    }

    /// <summary>
    /// Epic's public catalog entry for the game (the same service the launcher reads):
    /// its JSON carries keyImages with the store banners. Null when the manifest has no ids.
    /// </summary>
    internal static string? EpicCatalogCoverUrl(EpicApp app) =>
        !string.IsNullOrWhiteSpace(app.CatalogNamespace) && !string.IsNullOrWhiteSpace(app.CatalogItemId)
            ? "https://catalog-public-service-prod06.ol.epicgames.com/catalog/api/shared/namespace/"
              + Uri.EscapeDataString(app.CatalogNamespace.Trim())
              + "/bulk/items?id=" + Uri.EscapeDataString(app.CatalogItemId.Trim())
              + "&includeDLCDetails=true&includeMainGameDetails=true"
            : null;

    /// <summary>
    /// The launcher URI when the manifest names the app (the launcher then handles auth/updates,
    /// which a bare .exe often cannot), otherwise the executable itself.
    /// </summary>
    internal static string? EpicLaunchTarget(EpicApp app)
    {
        if (!string.IsNullOrWhiteSpace(app.AppName))
        {
            var id = !string.IsNullOrWhiteSpace(app.CatalogNamespace) && !string.IsNullOrWhiteSpace(app.CatalogItemId)
                ? Uri.EscapeDataString($"{app.CatalogNamespace}:{app.CatalogItemId}:{app.AppName}")
                : Uri.EscapeDataString(app.AppName);
            return $"com.epicgames.launcher://apps/{id}?action=launch&silent=true";
        }
        return EpicExePath(app);
    }

    private static string? EpicExePath(EpicApp app)
    {
        if (string.IsNullOrWhiteSpace(app.LaunchExecutable)) return null;
        var exe = Path.IsPathRooted(app.LaunchExecutable)
            ? app.LaunchExecutable
            : string.IsNullOrWhiteSpace(app.InstallLocation)
                ? null
                : Path.Combine(app.InstallLocation, app.LaunchExecutable);
        return exe != null && File.Exists(exe) ? exe : null;
    }

    // ---------- GOG ----------

    private static List<GameEntry> DiscoverGog()
    {
        var games = new List<GameEntry>();
        // GOG Galaxy writes HKLM\SOFTWARE\WOW6432Node\GOG.com\Games\<id>; older/manual installs HKCU
        AddGogFrom(games, RegistryHive.LocalMachine, RegistryView.Registry32, @"Software\GOG.com\Games");
        AddGogFrom(games, RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\WOW6432Node\GOG.com\Games");
        AddGogFrom(games, RegistryHive.CurrentUser, RegistryView.Default, @"Software\GOG.com\Games");
        return games;
    }

    private static void AddGogFrom(List<GameEntry> games, RegistryHive hive, RegistryView view, string subKey)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var root = baseKey.OpenSubKey(subKey);
            if (root == null) return;
            foreach (var id in root.GetSubKeyNames())
            {
                try
                {
                    using var key = root.OpenSubKey(id);
                    if (key == null) continue;
                    var name = key.GetValue("gameName") as string;
                    var exe = key.GetValue("exe") as string;
                    var path = key.GetValue("path") as string;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(exe)) continue;
                    if (!Path.IsPathRooted(exe))
                    {
                        if (string.IsNullOrWhiteSpace(path)) continue;
                        exe = Path.Combine(path, exe);
                    }
                    if (!File.Exists(exe)) continue;   // stale entry for a removed game
                    games.Add(new GameEntry(
                        Id: "gog:" + id,
                        Name: name.Trim(),
                        Source: SourceGog,
                        LaunchTarget: exe,
                        InstallDir: string.IsNullOrWhiteSpace(path) ? Path.GetDirectoryName(exe) : path,
                        CoverPath: null,   // GOG keeps covers in Galaxy's own cache, not next to the game
                        IconPath: exe));
                }
                catch (Exception ex)
                {
                    Log.Write($"games: gog entry {id}: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write($"games: gog registry {hive}\\{subKey}: {ex.GetType().Name}: {ex.Message}");
        }
    }

    // ---------- Xbox ----------
    //
    // Honest limits: there is no local, admin-free way to read the Xbox cloud library (owned /
    // Game Pass titles that are not installed) or store cover art — that needs the signed-in Xbox
    // account. What is readable is what the Xbox app installed on this PC: game folders under a
    // drive's XboxGames root (pointed to by the .GamingRoot file in the drive root), each with a
    // MicrosoftGame.config naming the game and its executable, plus the AppX package registry.
    // A game that is installed but whose folder/exe cannot be found is simply not listed.

    private static List<GameEntry> DiscoverXbox()
    {
        var games = new List<GameEntry>();
        var gameDirs = new List<string>();

        foreach (var root in XboxGamesRoots())
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                gameDirs.AddRange(Directory.GetDirectories(root));
            }
            catch (Exception ex)
            {
                Log.Write($"games: xbox root {root}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        gameDirs.AddRange(GamingServicesGameDirs());

        foreach (var dir in gameDirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var entry = XboxEntryFromFolder(dir);
                if (entry != null) games.Add(entry);
            }
            catch (Exception ex)
            {
                Log.Write($"games: xbox folder {dir}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        // the package registry also knows installed Xbox games; entries found by folder above win
        // the de-dupe (same name+source, and they carry a real exe), these fill the gaps
        AddXboxFromAppModel(games, RegistryHive.CurrentUser);
        AddXboxFromAppModel(games, RegistryHive.LocalMachine);
        return games;
    }

    /// <summary>Every drive's Xbox games root: what .GamingRoot points to, plus the default XboxGames.</summary>
    private static List<string> XboxGamesRoots()
    {
        var roots = new List<string>();
        DriveInfo[] drives;
        try { drives = DriveInfo.GetDrives(); }
        catch (Exception ex)
        {
            Log.Write($"games: xbox drives: {ex.GetType().Name}: {ex.Message}");
            return roots;
        }
        foreach (var drive in drives)
        {
            try
            {
                if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
                var marker = Path.Combine(drive.RootDirectory.FullName, ".GamingRoot");
                if (File.Exists(marker))
                {
                    var pointed = ParseGamingRoot(File.ReadAllText(marker), drive.RootDirectory.FullName);
                    if (pointed != null) roots.Add(pointed);
                }
                roots.Add(Path.Combine(drive.RootDirectory.FullName, "XboxGames"));
            }
            catch (Exception ex)
            {
                Log.Write($"games: xbox drive {drive.Name}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// .GamingRoot holds the games folder for that drive — usually just a name ("XboxGames"),
    /// resolved against the drive root; a rooted path is taken as-is.
    /// </summary>
    internal static string? ParseGamingRoot(string content, string driveRoot)
    {
        var line = content.Split('\n').Select(l => l.Trim().Trim('"')).FirstOrDefault(l => l.Length > 0);
        if (line == null) return null;
        var rooted = line.StartsWith(@"\\") ||
                     (line.Length >= 3 && char.IsLetter(line[0]) && line[1] == ':' && line[2] is '\\' or '/');
        return rooted ? line : driveRoot.TrimEnd('\\', '/') + "\\" + line.TrimStart('\\', '/');
    }

    /// <summary>
    /// HKLM\SOFTWARE\Microsoft\GamingServices\PackageRepository\Root: whatever string values in
    /// there point at an existing folder under an XboxGames root count as a game folder. The exact
    /// value layout varies by Gaming Services version, so this reads generically and adds nothing
    /// when the layout does not match — the folder scan above is the reliable path.
    /// </summary>
    private static List<string> GamingServicesGameDirs()
    {
        var dirs = new List<string>();
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var root = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\GamingServices\PackageRepository\Root");
            if (root == null) return dirs;
            foreach (var subName in root.GetSubKeyNames())
            {
                try
                {
                    if (IsXboxAppPackage(subName)) continue;
                    using var key = root.OpenSubKey(subName);
                    if (key == null) continue;
                    foreach (var valueName in key.GetValueNames())
                    {
                        if (key.GetValue(valueName) is not string value) continue;
                        var dir = value.Trim().Trim('"');
                        if (!IsXboxGamesPath(dir) || !Directory.Exists(dir)) continue;
                        // values may point at the Content folder; the game folder is its parent
                        if (FileNameOf(dir).Equals("Content", StringComparison.OrdinalIgnoreCase))
                            dir = Path.GetDirectoryName(dir) ?? dir;
                        dirs.Add(dir);
                    }
                }
                catch (Exception ex)
                {
                    Log.Write($"games: xbox gamingservices {subName}: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write($"games: xbox gamingservices registry: {ex.GetType().Name}: {ex.Message}");
        }
        return dirs;
    }

    /// <summary>One XboxGames\&lt;Game&gt; folder → an entry, or null when no executable can be found in it.</summary>
    private static GameEntry? XboxEntryFromFolder(string gameDir)
    {
        var folderName = FileNameOf(gameDir);
        if (string.IsNullOrWhiteSpace(folderName) || IsXboxAppPackage(folderName)) return null;

        // MicrosoftGame.config sits in the game folder or its Content subfolder and names both
        // the game (ShellVisuals DefaultDisplayName) and the executable (Executable Name)
        string? configDir = null;
        XboxGameConfig? config = null;
        foreach (var candidate in new[] { gameDir, Path.Combine(gameDir, "Content") })
        {
            var configPath = Path.Combine(candidate, "MicrosoftGame.config");
            try
            {
                if (!File.Exists(configPath)) continue;
                config = ParseMicrosoftGameConfig(File.ReadAllText(configPath));
                configDir = candidate;
                break;
            }
            catch (Exception ex)
            {
                Log.Write($"games: xbox config {configPath}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        string? exe = null;
        if (config?.Executable != null && configDir != null)
        {
            exe = FirstExisting(
                Path.Combine(configDir, config.Executable),
                Path.Combine(gameDir, "Content", config.Executable),
                Path.Combine(gameDir, config.Executable));
        }
        exe ??= FindXboxExe(gameDir);
        if (exe == null) return null;   // installed folder without a launchable exe: not listed

        string? logo = null;
        if (config?.Logo != null && configDir != null)
            logo = FirstExisting(Path.Combine(configDir, config.Logo), Path.Combine(gameDir, "Content", config.Logo));

        return new GameEntry(
            Id: "xbox:" + gameDir,
            Name: string.IsNullOrWhiteSpace(config?.DisplayName) ? folderName : config.DisplayName.Trim(),
            Source: SourceXbox,
            LaunchTarget: exe,
            InstallDir: gameDir,
            // the package logo from MicrosoftGame.config when present — a logo, not store cover art
            CoverPath: logo,
            IconPath: exe);
    }

    private static string? FindXboxExe(string gameDir)
    {
        // Content first (where Xbox installs put the game), then the whole folder; among the
        // candidates the biggest exe is the game itself, helpers/crash reporters are filtered out
        foreach (var searchRoot in new[] { Path.Combine(gameDir, "Content"), gameDir })
        {
            try
            {
                if (!Directory.Exists(searchRoot)) continue;
                var walk = new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint,
                };
                var candidates = Directory.EnumerateFiles(searchRoot, "*.exe", walk)
                    .Select(p => (Path: p, Length: SafeLength(p)))
                    .ToList();
                var picked = PickGameExecutable(candidates);
                if (picked != null) return picked;
            }
            catch (Exception ex)
            {
                Log.Write($"games: xbox exe search {searchRoot}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        return null;
    }

    private static long SafeLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch { return 0; }
    }

    /// <summary>The game exe among candidates: helpers filtered by name, then the largest file.</summary>
    internal static string? PickGameExecutable(IEnumerable<(string Path, long Length)> candidates)
    {
        string[] junk = ["uninstall", "unins", "crash", "setup", "redist", "vcredist", "dxsetup",
                         "easyanticheat", "battleye", "report", "helper", "launcher"];
        return candidates
            .Where(c => !junk.Any(j => FileNameOf(c.Path).Contains(j, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(c => c.Length)
            .Select(c => c.Path)
            .FirstOrDefault();
    }

    /// <summary>
    /// AppModel Repository packages (what Get-AppxPackage reads, read here directly): only packages
    /// installed under an XboxGames root count as Xbox games — everything else in there is ordinary
    /// Store apps, and guessing games by publisher would list non-games. Launch goes through
    /// shell:AppsFolder with the usual "!App" entry point.
    /// </summary>
    private static void AddXboxFromAppModel(List<GameEntry> games, RegistryHive hive)
    {
        const string packagesKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var root = baseKey.OpenSubKey(packagesKey);
            if (root == null) return;
            foreach (var fullName in root.GetSubKeyNames())
            {
                try
                {
                    if (IsXboxAppPackage(fullName)) continue;
                    using var key = root.OpenSubKey(fullName);
                    if (key == null) continue;
                    var rootFolder = key.GetValue("PackageRootFolder") as string;
                    var displayName = key.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(rootFolder) || !IsXboxGamesPath(rootFolder)) continue;
                    // "ms-resource:…" names need the package's resource loader; the folder scan
                    // already covers those games with a real name, so skip instead of showing junk
                    if (string.IsNullOrWhiteSpace(displayName) ||
                        displayName.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) continue;
                    var family = PackageFamilyName(fullName);
                    if (family == null) continue;
                    games.Add(new GameEntry(
                        Id: "xbox:" + fullName,
                        Name: displayName.Trim(),
                        Source: SourceXbox,
                        LaunchTarget: $@"shell:AppsFolder\{family}!App",
                        InstallDir: rootFolder,
                        CoverPath: null,
                        IconPath: null));
                }
                catch (Exception ex)
                {
                    Log.Write($"games: xbox package {fullName}: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write($"games: xbox appmodel registry {hive}: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>The Xbox app / Gaming Services themselves are not games.</summary>
    internal static bool IsXboxAppPackage(string name) =>
        name.Contains("Microsoft.GamingApp", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Microsoft.GamingServices", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Microsoft.Xbox", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when any folder segment of the path is an XboxGames root.</summary>
    internal static bool IsXboxGamesPath(string path) =>
        path.Split('\\', '/').Any(s => s.Equals("XboxGames", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Package full name → family name: "Name_1.2.3.4_x64__PublisherId" → "Name_PublisherId"
    /// (the form shell:AppsFolder expects). Null when the shape does not match.
    /// </summary>
    internal static string? PackageFamilyName(string packageFullName)
    {
        var parts = packageFullName.Split('_');
        if (parts.Length < 5 || parts[0].Length == 0 || parts[^1].Length == 0) return null;
        return parts[0] + "_" + parts[^1];
    }

    internal sealed record XboxGameConfig(string? DisplayName, string? Executable, string? Logo);

    /// <summary>
    /// MicrosoftGame.config (XML): ShellVisuals DefaultDisplayName + logo, first Executable Name.
    /// Parsed with plain attribute search — the file is small and a full XML reader would need
    /// entity/DTD care for no gain here. Missing pieces stay null.
    /// </summary>
    internal static XboxGameConfig ParseMicrosoftGameConfig(string xml) => new(
        DisplayName: XmlAttribute(xml, "DefaultDisplayName"),
        Executable: XmlAttribute(xml, "Executable", "Name"),
        Logo: XmlAttribute(xml, "Wide310x150Logo") ?? XmlAttribute(xml, "Square150x150Logo")
              ?? XmlAttribute(xml, "Square480x480Logo") ?? XmlAttribute(xml, "StoreLogo"));

    private static string? XmlAttribute(string xml, string attribute) =>
        XmlAttribute(xml, null, attribute);

    private static string? XmlAttribute(string xml, string? element, string attribute)
    {
        var searchFrom = 0;
        if (element != null)
        {
            // "<Executable " / "<Executable>" — not "<ExecutableList", which contains the same prefix
            var at = -1;
            foreach (var open in new[] { "<" + element + " ", "<" + element + ">", "<" + element + "\t",
                                         "<" + element + "\r", "<" + element + "\n", "<" + element + "/" })
            {
                at = xml.IndexOf(open, StringComparison.OrdinalIgnoreCase);
                if (at >= 0) break;
            }
            if (at < 0) return null;
            searchFrom = at;
            var end = xml.IndexOf('>', at);
            if (end < 0) return null;
            xml = xml[..end];
        }
        var needle = attribute + "=\"";
        var i = xml.IndexOf(needle, searchFrom, StringComparison.OrdinalIgnoreCase);
        if (i < 0)
        {
            needle = attribute + "='";
            i = xml.IndexOf(needle, searchFrom, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
        }
        var start = i + needle.Length;
        var close = xml.IndexOf(needle[^1], start);
        if (close < 0) return null;
        var value = xml[start..close].Trim();
        return value.Length == 0 ? null : value;
    }

    // ---------- shortcuts in game folders ----------

    private static List<GameEntry> DiscoverShortcuts()
    {
        var links = new List<string>();
        foreach (var root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                     Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                 })
        {
            try
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                var walk = new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint,
                };
                links.AddRange(Directory.EnumerateFiles(root, "*.lnk", walk).Where(IsInGamesFolder));
            }
            catch (Exception ex)
            {
                Log.Write($"games: shortcut scan {root}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        if (links.Count == 0) return [];

        // WScript.Shell is COM: resolve on an STA thread, like the Start-menu scan in AppIndex
        var games = new List<GameEntry>();
        var thread = new Thread(() =>
        {
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    Log.Write("games: shortcuts skipped, WScript.Shell is unavailable");
                    return;
                }
                dynamic shell = Activator.CreateInstance(shellType)!;
                foreach (var link in links)
                {
                    try
                    {
                        dynamic shortcut = shell.CreateShortcut(link);
                        string target = shortcut.TargetPath ?? "";
                        string iconLocation = shortcut.IconLocation ?? "";
                        var name = Path.GetFileNameWithoutExtension(link);
                        if (string.IsNullOrWhiteSpace(name) || IsSkippedShortcut(name, target)) continue;
                        if (!File.Exists(target)) continue;
                        lock (games) games.Add(new GameEntry(
                            Id: "shortcut:" + link,
                            Name: name.Trim(),
                            Source: SourceShortcut,
                            // launch the .lnk itself: it keeps the arguments and working folder
                            LaunchTarget: link,
                            InstallDir: Path.GetDirectoryName(target),
                            CoverPath: null,
                            IconPath: ShortcutIcon(iconLocation) ?? target));
                    }
                    catch (Exception ex)
                    {
                        Log.Write($"games: shortcut {link}: {ex.GetType().Name}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write($"games: shortcuts: {ex.GetType().Name}: {ex.Message}");
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(15)))
            Log.Write("games: shortcut resolving timed out, keeping what was found so far");
        lock (games) return games.ToList();
    }

    /// <summary>
    /// Only shortcuts that sit in a folder whose path says games (…\Games\, …\Игры\, …\Steam\…):
    /// the whole Desktop/Start menu would drag in every program, not just games. The file name
    /// itself does not count — "Games.lnk" in Programs is a folder shortcut, not a game.
    /// </summary>
    internal static bool IsInGamesFolder(string linkPath)
    {
        var cut = linkPath.LastIndexOfAny(['\\', '/']);
        if (cut <= 0) return false;
        var dir = linkPath[..cut];
        foreach (var segment in dir.Split('\\', '/'))
        {
            if (segment.Contains("games", StringComparison.OrdinalIgnoreCase) ||
                segment.Contains("игры", StringComparison.OrdinalIgnoreCase) ||
                segment.Equals("Steam", StringComparison.OrdinalIgnoreCase) ||
                segment.Equals("Epic", StringComparison.OrdinalIgnoreCase) ||
                segment.StartsWith("GOG", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsSkippedShortcut(string name, string target)
    {
        if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("удал", StringComparison.OrdinalIgnoreCase)) return true;
        // the launchers themselves often sit in the same folders; they are not games
        var exe = Path.GetFileName(target);
        return exe.Equals("Steam.exe", StringComparison.OrdinalIgnoreCase) ||
               exe.Equals("EpicGamesLauncher.exe", StringComparison.OrdinalIgnoreCase) ||
               exe.Equals("GalaxyClient.exe", StringComparison.OrdinalIgnoreCase) ||
               exe.StartsWith("unins", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"C:\…\game.ico,0" → the icon file, when it is really there.</summary>
    private static string? ShortcutIcon(string iconLocation)
    {
        if (string.IsNullOrWhiteSpace(iconLocation)) return null;
        var path = iconLocation.Trim().Trim('"');
        var comma = path.LastIndexOf(',');
        if (comma > 2 && int.TryParse(path[(comma + 1)..], out _)) path = path[..comma];
        return File.Exists(path) ? path : null;
    }

    // ---------- small helpers ----------

    private static string? RegistryString(RegistryHive hive, RegistryView view, string subKey, string valueName)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey);
            return key?.GetValue(valueName) as string;
        }
        catch (Exception ex)
        {
            Log.Write($"games: registry {hive}\\{subKey}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private static string? FirstExisting(params string[] candidates) =>
        candidates.FirstOrDefault(File.Exists);

    /// <summary>Last path segment, by either separator (paths here are Windows paths by construction).</summary>
    private static string FileNameOf(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var cut = trimmed.LastIndexOfAny(['\\', '/']);
        return cut >= 0 ? trimmed[(cut + 1)..] : trimmed;
    }

    // ---------- pure parsers (tested) ----------

    internal sealed record SteamApp(string? AppId, string? Name, string? InstallDir);

    /// <summary>appmanifest_*.acf (Valve KeyValues): appid, name, installdir. Missing fields stay null.</summary>
    internal static SteamApp ParseAcf(string text)
    {
        string? appId = null, name = null, installDir = null;
        var tokens = TokenizeKeyValues(text);
        for (var i = 0; i + 1 < tokens.Count; i++)
        {
            var value = tokens[i + 1];
            if (value is "{" or "}") continue;
            // first occurrence wins: these sit at the top of AppState, before any nested sections
            if (appId == null && tokens[i].Equals("appid", StringComparison.OrdinalIgnoreCase)) appId = value;
            else if (name == null && tokens[i].Equals("name", StringComparison.OrdinalIgnoreCase)) name = value;
            else if (installDir == null && tokens[i].Equals("installdir", StringComparison.OrdinalIgnoreCase)) installDir = value;
        }
        return new SteamApp(appId, name, installDir);
    }

    /// <summary>
    /// libraryfolders.vdf → library root paths, de-duplicated. Handles the current shape
    /// ("0" { "path" "D:\\SteamLibrary" … }) and the old flat one ("1" "D:\\SteamLibrary").
    /// </summary>
    internal static List<string> ParseLibraryFolders(string text)
    {
        var paths = new List<string>();
        var tokens = TokenizeKeyValues(text);
        for (var i = 0; i + 1 < tokens.Count; i++)
        {
            var value = tokens[i + 1];
            if (value is "{" or "}") continue;
            var isPathKey = tokens[i].Equals("path", StringComparison.OrdinalIgnoreCase);
            var isOldStyle = tokens[i].Length > 0 && tokens[i].All(char.IsDigit) && LooksLikePath(value);
            if ((isPathKey || isOldStyle) && !paths.Contains(value, StringComparer.OrdinalIgnoreCase))
                paths.Add(value);
        }
        return paths;
    }

    private static bool LooksLikePath(string value) =>
        value.Contains(":\\") || value.Contains(":/") || value.StartsWith(@"\\");

    /// <summary>
    /// Valve KeyValues → flat token list ("{" and "}" kept as tokens), quoted strings unescaped
    /// ("D:\\SteamLibrary" → D:\SteamLibrary). Bare unquoted words are accepted too.
    /// </summary>
    private static List<string> TokenizeKeyValues(string text)
    {
        var tokens = new List<string>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c is '{' or '}') { tokens.Add(c.ToString()); i++; continue; }
            if (c == '"')
            {
                i++;
                var start = i;
                var value = new System.Text.StringBuilder();
                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length) { value.Append(text[i + 1]); i += 2; }
                    else { value.Append(text[i]); i++; }
                }
                if (i > start || value.Length > 0 || i < text.Length) tokens.Add(value.ToString());
                i++;   // closing quote (or past the end of a truncated file)
                continue;
            }
            var from = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('{' or '}')) i++;
            tokens.Add(text[from..i]);
        }
        return tokens;
    }

    internal sealed record EpicApp(
        string? DisplayName,
        string? InstallLocation,
        string? LaunchExecutable,
        string? AppName,
        string? CatalogItemId,
        string? CatalogNamespace,
        bool IsIncompleteInstall,
        bool IsPlugin = false);

    /// <summary>One Epic *.item manifest (JSON). Null when the file is not a JSON object at all.
    /// Tolerates a BOM, trailing commas and comments — real manifests in the wild have all three.</summary>
    internal static EpicApp? ParseEpicManifest(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json.TrimStart('\uFEFF', ' ', '\t', '\r', '\n'),
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            string? Get(string property)
            {
                foreach (var p in doc.RootElement.EnumerateObject())
                    if (p.Name.Equals(property, StringComparison.OrdinalIgnoreCase) &&
                        p.Value.ValueKind == JsonValueKind.String)
                        return p.Value.GetString();
                return null;
            }
            bool Flag(string property)
            {
                foreach (var p in doc.RootElement.EnumerateObject())
                {
                    if (!p.Name.Equals(property, StringComparison.OrdinalIgnoreCase)) continue;
                    // usually a JSON bool, but some manifests write "true"/1 as well
                    return p.Value.ValueKind == JsonValueKind.True
                           || (p.Value.ValueKind == JsonValueKind.String
                               && bool.TryParse(p.Value.GetString(), out var b) && b)
                           || (p.Value.ValueKind == JsonValueKind.Number
                               && p.Value.TryGetInt32(out var n) && n != 0);
                }
                return false;
            }
            var incomplete = Flag("bIsIncompleteInstall");
            var plugin = Flag("bIsPlugin") || Flag("bIsEnginePlugin");
            return new EpicApp(
                DisplayName: Get("DisplayName"),
                InstallLocation: Get("InstallLocation"),
                LaunchExecutable: Get("LaunchExecutable"),
                AppName: Get("AppName"),
                CatalogItemId: Get("CatalogItemId"),
                CatalogNamespace: Get("CatalogNamespace"),
                IsIncompleteInstall: incomplete,
                IsPlugin: plugin);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Game banners that are not on disk yet: Steam's public CDN art, Epic's store-content
/// page art (the catalog bulk endpoint answers 401 without a launcher token — checked
/// live) and, as a last resort for any source, a Steam store search by exact name.
/// Downloaded once into %LOCALAPPDATA%\Lagoon\covers and reused after that.
/// A game whose art cannot be fetched keeps its letter placeholder; a failed fetch is
/// remembered for a day so opening the tab does not hammer the CDN.
/// </summary>
public static class GameCovers
{
    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(8),
            MaxResponseContentBufferSize = MaxResponseBytes,
        };
        // some CDNs refuse requests with no User-Agent at all
        http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Lagoon Launcher");
        return http;
    }

    /// <summary>Failed-fetch marker suffix, versioned: bump it when new candidates are
    /// added so games that missed before retry at once instead of waiting out the day.</summary>
    internal const string MissSuffix = ".miss4";
    private const int MaxResponseBytes = 12 * 1024 * 1024;
    private const int MaxRequests = 24;
    private const int MaxDepth = 5;

    public static string CacheDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lagoon", "covers");

    private static string LegacyId(GameEntry game) =>
        string.Concat(game.Id.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-'));

    private static string SafeId(GameEntry game) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(game.Id)));

    private static IEnumerable<string> CachePaths(GameEntry game)
    {
        foreach (var ext in new[] { ".jpg", ".png" })
            yield return Path.Combine(CacheDir, SafeId(game) + ext);
        // Keep existing Steam/GOG cache entries for ordinary numeric ids.
        if ((game.Id.StartsWith("steam:", StringComparison.Ordinal) && game.Id.Length > 6 && game.Id[6..].All(char.IsAsciiDigit))
            || (game.Id.StartsWith("gog:", StringComparison.Ordinal) && game.Id.Length > 4 && game.Id[4..].All(char.IsAsciiDigit)))
            foreach (var ext in new[] { ".jpg", ".png" })
                yield return Path.Combine(CacheDir, LegacyId(game) + ext);
    }

    /// <summary>The cached banner for a game, when one was downloaded before.</summary>
    public static string? Cached(GameEntry game)
    {
        foreach (var path in CachePaths(game))
        {
            try
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length is > 1024 and <= MaxResponseBytes) return path;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }

    /// <summary>
    /// Banner URLs to try for a game, best first.
    /// Epic: the store-content page by name slug first — the catalog bulk endpoint in
    /// CoverUrl answers 401 Unauthorized without a launcher token (checked live for
    /// Fortnite), while store-content serves the portrait art anonymously. Built from
    /// Source/Id/Name, so Epic games found only by their .egstore folder (no manifest,
    /// CoverUrl null) get candidates too; the catalog URL stays as a later fallback.
    /// Steam: portrait art first, then every wide shape the CDN keeps, then the store
    /// API entry — newer games keep their art under a hashed store_item_assets path, so
    /// the plain CDN names 404 for them (checked live: How to Fish 4001890, Fart
    /// Together 5117550 and WARDOGS 1867240 have no plain-CDN art, but appdetails names
    /// a real header_image).
    /// Last for every source: a Steam store search by name (full name, then with a
    /// Demo/Playtest/Beta suffix stripped — a demo often has no store art of its own,
    /// checked live: Fart Together Demo 5208630 is absent from appdetails and search,
    /// its base game 5117550 is not). The search parser only accepts a normalised-name
    /// match, so another game's cover is never substituted.
    /// </summary>
    internal static List<string> CandidateUrls(GameEntry game)
    {
        var urls = new List<string>();
        void Add(string? url)
        {
            if (!string.IsNullOrWhiteSpace(url) && !urls.Contains(url)) urls.Add(url);
        }

        bool isEpic = game.Source.Equals(GameLibrary.SourceEpic, StringComparison.OrdinalIgnoreCase)
                      || game.Id.StartsWith("epic:", StringComparison.Ordinal)
                      || game.Id.StartsWith("epic-folder:", StringComparison.Ordinal);
        if (isEpic)
        {
            var slug = Slugify(game.Name);
            if (slug.Length == 0 && game.Id.StartsWith("epic:", StringComparison.Ordinal))
                slug = Slugify(game.Id[5..]);
            if (slug.Length > 0)
                Add("https://store-content-ipv4.ak.epicgames.com/api/en-US/content/products/"
                    + Uri.EscapeDataString(slug));
            Add(game.CoverUrl);   // catalog bulk: 401 today, harmless after store-content
        }
        else
        {
            Add(game.CoverUrl);
        }

        if (game.Id.StartsWith("steam:", StringComparison.Ordinal)
            && game.Id[6..].Length > 0 && game.Id[6..].All(char.IsDigit))
        {
            var id = game.Id[6..];
            foreach (var file in new[]
                     {
                         "library_600x900.jpg", "header.jpg", "capsule_616x353.jpg",
                         "library_hero.jpg", "capsule_467x181.jpg", "library_capsule.jpg",
                     })
                Add($"https://cdn.cloudflare.steamstatic.com/steam/apps/{id}/{file}");
            Add($"https://store.steampowered.com/api/appdetails?appids={id}");
            if (id == "5208630" && NormalizeGameName(game.Name) == "fart together")
                Add("https://store.steampowered.com/api/appdetails?appids=5117550");
        }

        foreach (var term in SteamSearchTerms(game.Name))
            Add("https://store.steampowered.com/api/storesearch/?term="
                + Uri.EscapeDataString(term) + "&l=english&cc=US");
        return urls;
    }

    /// <summary>Epic store slug from a display name: lower case, every run of
    /// non-alphanumeric characters becomes one hyphen, no edge hyphens.</summary>
    internal static string Slugify(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var slug = new System.Text.StringBuilder(name.Length);
        foreach (var c in name.Trim())
        {
            if (char.IsLetterOrDigit(c)) slug.Append(char.ToLowerInvariant(c));
            else if (slug.Length > 0 && slug[^1] != '-') slug.Append('-');
        }
        return slug.ToString().TrimEnd('-');
    }

    /// <summary>Store-search terms for a game name: the full name first (its own art
    /// wins when it exists), then the name with Demo/Playtest/Beta stripped.</summary>
    internal static List<string> SteamSearchTerms(string? name)
    {
        var terms = new List<string>();
        if (string.IsNullOrWhiteSpace(name)) return terms;
        var stripped = StripStoreSuffix(name);
        // "Game (Playtest)": playtests are not in store search, so only the
        // base name is worth asking for. "Game Demo" keeps its own search
        // first — demos do have their own store page and art.
        if (name.Contains('(') && stripped.Length > 0)
        {
            terms.Add(stripped);
            return terms;
        }
        terms.Add(name.Trim());
        if (stripped.Length > 0 && !terms.Contains(stripped, StringComparer.OrdinalIgnoreCase))
            terms.Add(stripped);
        return terms;
    }

    /// <summary>The name without trailing Demo/Playtest/Beta words ("Fart Together
    /// Demo", "Game (Playtest)", "Game - Beta" all lose the suffix; repeatedly).</summary>
    internal static string StripStoreSuffix(string name)
    {
        var s = name.Trim();
        while (true)
        {
            s = s.TrimEnd(' ', '-', ':', '(', ')', '[', ']');
            var cut = false;
            foreach (var suffix in new[] { "Demo", "Playtest", "Beta" })
            {
                if (s.Length > suffix.Length
                    && s.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                    && s[^(suffix.Length + 1)] is ' ' or '-' or ':' or '(' or '[')
                {
                    s = s[..^suffix.Length];
                    cut = true;
                    break;
                }
            }
            if (!cut) return s.Trim();
        }
    }

    /// <summary>Name reduced for match comparison: store suffix stripped, lower case,
    /// punctuation collapsed to single spaces. Two names match only when these are equal.</summary>
    internal static string NormalizeGameName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var stripped = StripStoreSuffix(name);
        var norm = new System.Text.StringBuilder(stripped.Length);
        foreach (var c in stripped)
        {
            if (char.IsLetterOrDigit(c)) norm.Append(char.ToLowerInvariant(c));
            else if (norm.Length > 0 && norm[^1] != ' ') norm.Append(' ');
        }
        return norm.ToString().TrimEnd();
    }

    /// <summary>Downloads art to the cache. Cancellation never writes a miss marker.</summary>
    public static async Task<string?> EnsureAsync(GameEntry game, CancellationToken cancellationToken = default)
    {
        try
        {
            foreach (var hit in CachePaths(game))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!File.Exists(hit)) continue;
                if (new FileInfo(hit).Length <= MaxResponseBytes && IsDecodableImage(await File.ReadAllBytesAsync(hit, cancellationToken).ConfigureAwait(false)))
                    return hit;
                File.Delete(hit); // only our own invalid cached files, never a store's local cover
            }
            var miss = Path.Combine(CacheDir, SafeId(game) + MissSuffix);
            if (File.Exists(miss) && DateTime.UtcNow - File.GetLastWriteTimeUtc(miss) < TimeSpan.FromDays(1))
                return null;
            var (bytes, hadError) = await ResolveAsync(game, Http, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(CacheDir);
            if (bytes != null)
            {
                var ext = bytes[0] == 0x89 ? ".png" : ".jpg";
                var path = Path.Combine(CacheDir, SafeId(game) + ext);
                var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await File.WriteAllBytesAsync(tmp, bytes, cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    File.Move(tmp, path, overwrite: true);
                    return path;
                }
                finally { try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            }
            if (!hadError) await File.WriteAllTextAsync(miss, DateTime.UtcNow.ToString("o"), cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Log.Write($"games: cover {game.Id}: {ex.GetType().Name}");
            return null;
        }
    }

    // Only the known public Steam/Epic CDN/API domains are permitted. JSON URLs and
    // redirects are untrusted; never let one request reach arbitrary local services.
    internal static bool IsAllowedCoverUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || !uri.IsDefaultPort || uri.UserInfo.Length != 0) return false;
        string host = uri.IdnHost;
        bool IsDomain(string domain) => host.Equals(domain, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);
        return IsDomain("steampowered.com") || IsDomain("steamstatic.com") || IsDomain("steamcontent.com")
            || host.Equals("steamcdn-a.akamaihd.net", StringComparison.OrdinalIgnoreCase)
            || IsDomain("epicgames.com") || IsDomain("unrealengine.com") || IsDomain("epicgamescdn.com");
    }

    // Injectable transport: tests can exercise timeout, HTTP failures, nested fallback
    // and redirect loops without the internet. Every candidate has its own error boundary.
    internal static async Task<(byte[]? Image, bool HadError)> ResolveAsync(GameEntry game, HttpClient http,
        CancellationToken cancellationToken = default)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        bool hadError = false;
        int requests = 0;
        async Task<byte[]?> TryUrl(string? url, int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(url)) return null;
            if (!IsAllowedCoverUrl(url) || depth > MaxDepth || requests >= MaxRequests)
            { hadError = true; return null; }
            if (!visited.Add(url)) return null;
            requests++;
            try
            {
                using var response = await http.GetAsync(url, cancellationToken).ConfigureAwait(false);
                if ((int)response.StatusCode is >= 300 and < 400)
                {
                    if (response.Headers.Location is not { } location) { hadError = true; return null; }
                    return await TryUrl(new Uri(new Uri(url), location).AbsoluteUri, depth + 1).ConfigureAwait(false);
                }
                if (!response.IsSuccessStatusCode)
                {
                    // Authentication/rate limits/server failures do not prove art is absent.
                    if (response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.Gone)) hadError = true;
                    return null;
                }
                if (response.Content.Headers.ContentLength > MaxResponseBytes) { hadError = true; return null; }
                var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                if (bytes.Length > MaxResponseBytes) { hadError = true; return null; }
                if (LooksLikeImage(bytes))
                {
                    if (IsDecodableImage(bytes)) return bytes;
                    hadError = true;
                    return null;
                }
                var media = response.Content.Headers.ContentType?.MediaType ?? "";
                var json = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
                if (!media.Contains("json", StringComparison.OrdinalIgnoreCase) && !json.StartsWith('{'))
                { hadError = true; return null; }
                // Dispose the buffered response before going to a nested CDN.
                response.Dispose();
                var nested = new List<string?>();
                try
                {
                    using var document = JsonDocument.Parse(json);
                    nested.Add(EpicKeyImageUrl(json));
                    nested.Add(EpicStoreContentImageUrl(json));
                    nested.Add(SteamHeaderImageUrl(json));
                    nested.Add(SteamSearchImageUrl(json, game.Name));
                    if (SteamSearchMatch(json, game.Name) is { } hit)
                    {
                        if (!string.IsNullOrEmpty(hit.AppId))
                            nested.Add($"https://store.steampowered.com/api/appdetails?appids={hit.AppId}");
                        nested.Add(hit.TinyImage);
                    }
                }
                catch (JsonException) { hadError = true; }
                catch (InvalidOperationException) { hadError = true; }
                foreach (var candidate in nested)
                    if (await TryUrl(candidate, depth + 1).ConfigureAwait(false) is { } image) return image;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                hadError = true;
                // Do not log full URLs or response contents; they can contain tokens.
                Log.Write($"games: cover {game.Id}: {ex.GetType().Name}");
            }
            return null;
        }
        foreach (var url in CandidateUrls(game))
            if (await TryUrl(url, 0).ConfigureAwait(false) is { } image) return (image, hadError);
        return (null, hadError);
    }

    internal static bool LooksLikeImage(byte[] b) =>
        b.Length > 1024 && ((b[0] == 0xFF && b[1] == 0xD8)
                            || (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47
                                && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A));

    private static bool IsDecodableImage(byte[] bytes)
    {
        if (!LooksLikeImage(bytes)) return false;
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (decoder.Frames.Count == 0) return false;
            var frame = decoder.Frames[0];
            if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0 || (long)frame.PixelWidth * frame.PixelHeight > 16_000_000) return false;
            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.StreamSource = stream;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 128;
            bitmap.EndInit();
            return bitmap.PixelWidth > 0 && bitmap.PixelHeight > 0;
        }
        catch (Exception) { return false; }
    }

    /// <summary>The header/capsule art URL from a Steam appdetails response, or null.</summary>
    internal static string? SteamHeaderImageUrl(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            string? Find(JsonElement el)
            {
                if (el.ValueKind == JsonValueKind.Object)
                {
                    foreach (var key in new[] { "header_image", "capsule_image" })
                        if (el.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
                            && v.GetString() is { } url
                            && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                            return url;
                    foreach (var p in el.EnumerateObject())
                        if (Find(p.Value) is { } hit) return hit;
                }
                else if (el.ValueKind == JsonValueKind.Array)
                    foreach (var item in el.EnumerateArray())
                        if (Find(item) is { } hit) return hit;
                return null;
            }
            return Find(doc.RootElement);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The best banner from an Epic catalog response: tall box art first, then wide, then thumbnail.</summary>
    internal static string? EpicKeyImageUrl(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var images = new List<(string Type, string Url)>();
            void Walk(JsonElement el)
            {
                if (el.ValueKind == JsonValueKind.Object)
                {
                    if (el.TryGetProperty("keyImages", out var list) && list.ValueKind == JsonValueKind.Array)
                        foreach (var img in list.EnumerateArray())
                            if (img.ValueKind == JsonValueKind.Object && img.TryGetProperty("type", out var t) && img.TryGetProperty("url", out var u)
                                && t.ValueKind == JsonValueKind.String && u.ValueKind == JsonValueKind.String)
                                images.Add((t.GetString() ?? "", u.GetString() ?? ""));
                    foreach (var p in el.EnumerateObject()) Walk(p.Value);
                }
                else if (el.ValueKind == JsonValueKind.Array)
                    foreach (var item in el.EnumerateArray()) Walk(item);
            }
            Walk(doc.RootElement);
            foreach (var want in new[] { "DieselGameBoxTall", "OfferImageTall", "DieselGameBox", "OfferImageWide", "Thumbnail" })
            {
                var hit = images.FirstOrDefault(i => i.Type.Equals(want, StringComparison.OrdinalIgnoreCase)
                                                     && i.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
                if (hit.Url != null) return hit.Url;
            }
            return images.FirstOrDefault(i => i.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)).Url;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Portrait art from an Epic store-content product page
    /// (store-content-ipv4.ak.epicgames.com/api/en-US/content/products/&lt;slug&gt;):
    /// the hero's portraitBackgroundImageUrl first, then about/image/src, then any
    /// https .jpg named 1200x1600. Age-rating badges and logos are never taken.
    /// </summary>
    internal static string? EpicStoreContentImageUrl(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            string? portrait = null, about = null, sized = null;
            static bool IsHttps(string? url) =>
                url != null && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            static bool IsBadge(string url) =>
                url.Contains("rating", StringComparison.OrdinalIgnoreCase)
                || url.Contains("logo", StringComparison.OrdinalIgnoreCase)
                || url.Contains("esrb", StringComparison.OrdinalIgnoreCase)
                || url.Contains("pegi", StringComparison.OrdinalIgnoreCase)
                || url.Contains("usk", StringComparison.OrdinalIgnoreCase);
            void Walk(JsonElement el)
            {
                if (el.ValueKind == JsonValueKind.Object)
                {
                    foreach (var p in el.EnumerateObject())
                    {
                        if (portrait == null
                            && p.Name.Equals("portraitBackgroundImageUrl", StringComparison.OrdinalIgnoreCase)
                            && p.Value.ValueKind == JsonValueKind.String
                            && IsHttps(p.Value.GetString()) && !IsBadge(p.Value.GetString()!))
                            portrait = p.Value.GetString();
                        if (about == null
                            && p.Name.Equals("about", StringComparison.OrdinalIgnoreCase)
                            && p.Value.ValueKind == JsonValueKind.Object
                            && p.Value.TryGetProperty("image", out var image)
                            && image.ValueKind == JsonValueKind.Object
                            && image.TryGetProperty("src", out var src)
                            && src.ValueKind == JsonValueKind.String
                            && IsHttps(src.GetString()) && !IsBadge(src.GetString()!))
                            about = src.GetString();
                        Walk(p.Value);
                    }
                }
                else if (el.ValueKind == JsonValueKind.Array)
                    foreach (var item in el.EnumerateArray()) Walk(item);
                else if (sized == null && el.ValueKind == JsonValueKind.String
                         && el.GetString() is { } url && IsHttps(url) && !IsBadge(url)
                         && url.Contains("1200x1600", StringComparison.OrdinalIgnoreCase)
                         && url.Split('?', '#')[0].EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                    sized = url;
            }
            Walk(doc.RootElement);
            return portrait ?? about ?? sized;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>One Steam store-search hit accepted for a game: its app id and tiny art.</summary>
    internal sealed record SteamSearchHit(string? AppId, string? TinyImage);

    /// <summary>
    /// The store-search item that really is this game: an exact name match first, then
    /// a normalised match (Demo/Playtest/Beta and punctuation ignored on both sides,
    /// so "Fart Together Demo" accepts the base "Fart Together"). Anything else is
    /// another game and is refused — no cover beats a stranger's cover.
    /// </summary>
    internal static SteamSearchHit? SteamSearchMatch(string json, string gameName)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("items", out var items)
                || items.ValueKind != JsonValueKind.Array)
                return null;
            SteamSearchHit? normalised = null;
            var want = NormalizeGameName(gameName);
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("name", out var nameEl)
                    || nameEl.ValueKind != JsonValueKind.String
                    || nameEl.GetString() is not { } name)
                    continue;
                string? appId = null;
                if (item.TryGetProperty("id", out var idEl))
                    appId = idEl.ValueKind == JsonValueKind.Number
                                && idEl.TryGetInt64(out var idNum)
                            ? idNum.ToString()
                            : idEl.ValueKind == JsonValueKind.String
                              && idEl.GetString() is { } idStr && idStr.All(char.IsDigit)
                                ? idStr
                                : null;
                var tiny = item.TryGetProperty("tiny_image", out var tinyEl)
                           && tinyEl.ValueKind == JsonValueKind.String
                           && tinyEl.GetString() is { } tinyUrl
                           && tinyUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    ? tinyUrl
                    : null;
                if (name.Trim().Equals(gameName.Trim(), StringComparison.OrdinalIgnoreCase))
                    return new SteamSearchHit(appId, tiny);
                if (normalised == null && want.Length > 0
                    && NormalizeGameName(name).Equals(want, StringComparison.Ordinal))
                    normalised = new SteamSearchHit(appId, tiny);
            }
            return normalised;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Cover URL from a Steam store-search response for this game: the matched item's
    /// tiny_image upgraded to the capsule_616x353 in the same (possibly hashed) folder
    /// when it is a capsule name, otherwise the tiny_image as-is. Null on no match.
    /// </summary>
    internal static string? SteamSearchImageUrl(string json, string gameName)
    {
        var tiny = SteamSearchMatch(json, gameName)?.TinyImage;
        if (tiny == null) return null;
        var path = tiny.Split('?', '#')[0];
        var slash = path.LastIndexOf('/');
        if (slash < 0) return tiny;
        var file = path[(slash + 1)..];
        return file.StartsWith("capsule", StringComparison.OrdinalIgnoreCase)
               && file.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
            ? path[..(slash + 1)] + "capsule_616x353.jpg"
            : tiny;
    }
}

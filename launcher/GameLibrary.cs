using System.IO;
using System.Net.Http;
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
/// Game banners that are not on disk yet: Steam's public CDN art and Epic's catalog
/// keyImages, downloaded once into %LOCALAPPDATA%\Lagoon\covers and reused after that.
/// A game whose art cannot be fetched keeps its letter placeholder; a failed fetch is
/// remembered for a day so opening the tab does not hammer the CDN.
/// </summary>
public static class GameCovers
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static string CacheDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lagoon", "covers");

    private static string SafeId(GameEntry game) =>
        string.Concat(game.Id.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-'));

    /// <summary>The cached banner for a game, when one was downloaded before.</summary>
    public static string? Cached(GameEntry game)
    {
        foreach (var ext in new[] { ".jpg", ".png" })
        {
            var path = Path.Combine(CacheDir, SafeId(game) + ext);
            if (File.Exists(path) && new FileInfo(path).Length > 1024) return path;
        }
        return null;
    }

    /// <summary>
    /// Banner URLs to try for a game, best first. Steam portrait art first, then every wide
    /// shape the CDN keeps; last, the store API entry — newer games keep their art under a
    /// hashed store_item_assets path, so the plain CDN names 404 for them (checked live:
    /// How to Fish 4001890 and Fart Together 5117550 have no library_600x900/header on the
    /// plain CDN, but appdetails names a real header_image).
    /// </summary>
    internal static List<string> CandidateUrls(GameEntry game)
    {
        var urls = new List<string>();
        if (!string.IsNullOrWhiteSpace(game.CoverUrl)) urls.Add(game.CoverUrl);
        if (game.Id.StartsWith("steam:", StringComparison.Ordinal)
            && game.Id[6..].Length > 0 && game.Id[6..].All(char.IsDigit))
        {
            var id = game.Id[6..];
            foreach (var file in new[]
                     {
                         "library_600x900.jpg", "header.jpg", "capsule_616x353.jpg",
                         "library_hero.jpg", "capsule_467x181.jpg", "library_capsule.jpg",
                     })
            {
                var url = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{id}/{file}";
                if (!urls.Contains(url)) urls.Add(url);
            }
            urls.Add($"https://store.steampowered.com/api/appdetails?appids={id}");
        }
        return urls;
    }

    /// <summary>Downloads the banner into the cache; returns its path or null. Never throws.</summary>
    public static async Task<string?> EnsureAsync(GameEntry game)
    {
        try
        {
            if (Cached(game) is { } hit) return hit;
            var urls = CandidateUrls(game);
            if (urls.Count == 0) return null;
            var miss = Path.Combine(CacheDir, SafeId(game) + ".miss2");   // versioned: new candidates retry at once
            if (File.Exists(miss) && DateTime.UtcNow - File.GetLastWriteTimeUtc(miss) < TimeSpan.FromDays(1))
                return null;
            Directory.CreateDirectory(CacheDir);
            foreach (var url in urls)
            {
                var bytes = await FetchImageAsync(url);
                if (bytes == null) continue;
                var ext = bytes.Length > 4 && bytes[0] == 0x89 && bytes[1] == 0x50 ? ".png" : ".jpg";
                var path = Path.Combine(CacheDir, SafeId(game) + ext);
                var tmp = path + ".tmp";
                await File.WriteAllBytesAsync(tmp, bytes);
                File.Move(tmp, path, overwrite: true);
                return path;
            }
            await File.WriteAllTextAsync(miss, DateTime.UtcNow.ToString("o"));
            return null;
        }
        catch (Exception ex)
        {
            Log.Write($"games: cover {game.Id}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private static async Task<byte[]?> FetchImageAsync(string url)
    {
        using var resp = await Http.GetAsync(url);
        if (!resp.IsSuccessStatusCode) return null;
        var media = resp.Content.Headers.ContentType?.MediaType ?? "";
        if (media.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            // a JSON entry instead of an image: Epic catalog keyImages, or Steam appdetails
            var json = await resp.Content.ReadAsStringAsync();
            var imageUrl = EpicKeyImageUrl(json) ?? SteamHeaderImageUrl(json);
            return imageUrl == null ? null : await FetchImageAsync(imageUrl);
        }
        var bytes = await resp.Content.ReadAsByteArrayAsync();
        return LooksLikeImage(bytes) ? bytes : null;
    }

    internal static bool LooksLikeImage(byte[] b) =>
        b.Length > 1024 && ((b[0] == 0xFF && b[1] == 0xD8)                    // JPEG
                            || (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E)); // PNG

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
                            if (img.TryGetProperty("type", out var t) && img.TryGetProperty("url", out var u)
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
}

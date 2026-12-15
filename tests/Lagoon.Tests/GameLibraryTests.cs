using System.IO;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class GameLibraryAcfTests
{
    private const string Acf = """
        "AppState"
        {
            "appid"		"570"
            "Universe"		"1"
            "name"		"Dota 2"
            "StateFlags"		"4"
            "installdir"		"dota 2 beta"
            "LastUpdated"		"1735689600"
            "InstalledDepots"
            {
                "373301"
                {
                    "manifest"		"1234567890123456789"
                    "size"		"12345"
                }
            }
            "UserConfig"
            {
                "language"		"russian"
            }
        }
        """;

    [Fact]
    public void ParsesAppIdNameAndInstallDir()
    {
        var app = GameLibrary.ParseAcf(Acf);
        Assert.Equal("570", app.AppId);
        Assert.Equal("Dota 2", app.Name);
        Assert.Equal("dota 2 beta", app.InstallDir);
    }

    [Fact]
    public void UnescapesQuotedValues()
    {
        var app = GameLibrary.ParseAcf("""
            "AppState" { "appid" "42" "name" "Game \"Special\" Edition" "installdir" "C:\\Games\\Special" }
            """);
        Assert.Equal("42", app.AppId);
        Assert.Equal("Game \"Special\" Edition", app.Name);
        Assert.Equal(@"C:\Games\Special", app.InstallDir);
    }

    [Fact]
    public void MissingFieldsStayNullAndGarbageDoesNotThrow()
    {
        var app = GameLibrary.ParseAcf("\"AppState\" { \"appid\" \"7\" }");
        Assert.Equal("7", app.AppId);
        Assert.Null(app.Name);
        Assert.Null(app.InstallDir);

        var empty = GameLibrary.ParseAcf("");
        Assert.Null(empty.AppId);
        Assert.Null(empty.Name);

        var truncated = GameLibrary.ParseAcf("\"AppState\" { \"name\" \"Half");
        Assert.Equal("Half", truncated.Name);
    }

    [Theory]
    [InlineData("Steamworks Common Redistributables", true)]
    [InlineData("Steam Linux Runtime 3.0 (sniper)", true)]
    [InlineData("Some Game Redistributable Pack", true)]
    [InlineData("Dota 2", false)]
    [InlineData("Redistributable Tycoon", true)]   // by name, as specified — a real game so named would be skipped
    public void SkipsSteamRuntimesByName(string name, bool skipped) =>
        Assert.Equal(skipped, GameLibrary.IsSkippedSteamName(name));
}

public class GameLibraryFoldersTests
{
    [Fact]
    public void ParsesCurrentLibraryFolders()
    {
        var paths = GameLibrary.ParseLibraryFolders("""
            "libraryfolders"
            {
                "0"
                {
                    "path"		"C:\\Program Files (x86)\\Steam"
                    "label"		""
                    "contentid"		"123456789"
                    "apps"
                    {
                        "570"		"987654321"
                    }
                }
                "1"
                {
                    "path"		"D:\\SteamLibrary"
                    "label"		"Games"
                }
            }
            """);
        Assert.Equal([@"C:\Program Files (x86)\Steam", @"D:\SteamLibrary"], paths);
    }

    [Fact]
    public void ParsesOldFlatLibraryFoldersAndIgnoresNonPaths()
    {
        var paths = GameLibrary.ParseLibraryFolders("""
            "LibraryFolders"
            {
                "TimeNextStatsReport"		"1735689600"
                "ContentStatsID"		"-123456789"
                "1"		"E:\\Steam Games"
                "2"		"F:/SteamLibrary"
            }
            """);
        Assert.Equal([@"E:\Steam Games", "F:/SteamLibrary"], paths);
    }

    [Fact]
    public void DeduplicatesAndHandlesGarbage()
    {
        var paths = GameLibrary.ParseLibraryFolders("""
            "libraryfolders" { "0" { "path" "D:\\SteamLibrary" } "1" { "path" "d:\\steamlibrary" } }
            """);
        Assert.Single(paths);
        Assert.Empty(GameLibrary.ParseLibraryFolders(""));
        Assert.Empty(GameLibrary.ParseLibraryFolders("not a vdf at all"));
    }
}

public class GameLibraryEpicTests
{
    private const string Manifest = """
        {
          "FormatVersion": 0,
          "bIsIncompleteInstall": false,
          "AppName": "Fortnite",
          "CatalogItemId": "4fe75bbc5a674f4f9b356b5c90567da5",
          "CatalogNamespace": "fn",
          "DisplayName": "Fortnite",
          "InstallLocation": "C:\\Program Files\\Epic Games\\Fortnite",
          "LaunchExecutable": "FortniteGame\\Binaries\\Win64\\FortniteClient-Win64-Shipping.exe"
        }
        """;

    [Fact]
    public void ParsesManifestFields()
    {
        var app = GameLibrary.ParseEpicManifest(Manifest);
        Assert.NotNull(app);
        Assert.Equal("Fortnite", app.DisplayName);
        Assert.Equal(@"C:\Program Files\Epic Games\Fortnite", app.InstallLocation);
        Assert.Equal(@"FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe", app.LaunchExecutable);
        Assert.Equal("Fortnite", app.AppName);
        Assert.Equal("4fe75bbc5a674f4f9b356b5c90567da5", app.CatalogItemId);
        Assert.Equal("fn", app.CatalogNamespace);
        Assert.False(app.IsIncompleteInstall);
    }

    [Fact]
    public void LaunchTargetIsTheFullLauncherUri()
    {
        var app = GameLibrary.ParseEpicManifest(Manifest)!;
        Assert.Equal(
            "com.epicgames.launcher://apps/fn%3A4fe75bbc5a674f4f9b356b5c90567da5%3AFortnite?action=launch&silent=true",
            GameLibrary.EpicLaunchTarget(app));
    }

    [Fact]
    public void LaunchTargetFallsBackToAppNameOnlyUri()
    {
        var app = GameLibrary.ParseEpicManifest(
            """{ "DisplayName": "Some Game", "AppName": "SomeGame" }""")!;
        Assert.Equal(
            "com.epicgames.launcher://apps/SomeGame?action=launch&silent=true",
            GameLibrary.EpicLaunchTarget(app));
    }

    [Fact]
    public void IncompleteInstallAndBrokenJson()
    {
        var app = GameLibrary.ParseEpicManifest(
            """{ "DisplayName": "Half Downloaded", "bIsIncompleteInstall": true }""");
        Assert.NotNull(app);
        Assert.True(app.IsIncompleteInstall);
        Assert.Null(app.AppName);

        Assert.Null(GameLibrary.ParseEpicManifest("{ not json"));
        Assert.Null(GameLibrary.ParseEpicManifest("[1,2,3]"));
        Assert.Null(GameLibrary.ParseEpicManifest(""));
    }
}

public class GameLibraryEpicPathsAndCoversTests
{
    [Fact]
    public void ManifestDirsFollowTheRegistryAppDataPath()
    {
        var dirs = GameLibrary.EpicManifestDirs(
            [@"D:\EpicData\EpicGamesLauncher\Data", null, @"E:\Epic\EpicGamesLauncher"],
            @"C:\ProgramData");
        Assert.Contains(@"D:\EpicData\EpicGamesLauncher\Data\Manifests", dirs);
        Assert.Contains(@"E:\Epic\EpicGamesLauncher\Data\Manifests", dirs);
        Assert.Contains(@"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests", dirs);
        Assert.Equal(dirs.Count, dirs.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void PluginManifestsAreMarked()
    {
        var app = GameLibrary.ParseEpicManifest(
            """{ "DisplayName": "Some Plugin", "bIsPlugin": true }""");
        Assert.NotNull(app);
        Assert.True(app.IsPlugin);
    }

    [Fact]
    public void CatalogCoverUrlNeedsBothIds()
    {
        var app = GameLibrary.ParseEpicManifest(
            """{ "DisplayName": "Fortnite", "CatalogNamespace": "fn", "CatalogItemId": "abc" }""")!;
        Assert.Contains("/namespace/fn/bulk/items?id=abc", GameLibrary.EpicCatalogCoverUrl(app));
        var bare = GameLibrary.ParseEpicManifest("""{ "DisplayName": "X" }""")!;
        Assert.Null(GameLibrary.EpicCatalogCoverUrl(bare));
    }

    [Fact]
    public void EpicKeyImagePrefersTallBoxArt()
    {
        const string json = """
            { "abc": { "keyImages": [
                { "type": "Thumbnail", "url": "https://cdn.example/thumb.jpg" },
                { "type": "DieselGameBoxTall", "url": "https://cdn.example/tall.jpg" },
                { "type": "OfferImageWide", "url": "https://cdn.example/wide.jpg" } ] } }
            """;
        Assert.Equal("https://cdn.example/tall.jpg", GameCovers.EpicKeyImageUrl(json));
        Assert.Null(GameCovers.EpicKeyImageUrl("{ broken"));
    }

    [Fact]
    public void SteamCoverCandidatesFallBackToHeader()
    {
        var game = new GameEntry("steam:570", "Dota 2", GameLibrary.SourceSteam,
            "steam://rungameid/570",
            CoverUrl: "https://cdn.cloudflare.steamstatic.com/steam/apps/570/library_600x900.jpg");
        var urls = GameCovers.CandidateUrls(game);
        Assert.EndsWith("library_600x900.jpg", urls[0]);
        Assert.EndsWith("header.jpg", urls[1]);
        Assert.Equal(urls.Count, urls.Distinct().Count());   // the CoverUrl is not repeated
    }

    [Fact]
    public void SteamCoverCandidatesCoverNewerGames()
    {
        // How to Fish (4001890) / Fart Together (5117550): the plain CDN names 404, the art
        // lives under a hashed store_item_assets path that only appdetails names
        var game = new GameEntry("steam:4001890", "How to Fish", GameLibrary.SourceSteam,
            "steam://rungameid/4001890",
            CoverUrl: "https://cdn.cloudflare.steamstatic.com/steam/apps/4001890/library_600x900.jpg");
        var urls = GameCovers.CandidateUrls(game);
        Assert.Contains(urls, u => u.EndsWith("capsule_616x353.jpg"));
        Assert.Contains(urls, u => u.EndsWith("library_hero.jpg"));
        Assert.Contains(urls, u => u.EndsWith("capsule_467x181.jpg"));
        // appdetails, then the by-name store search as the last resort
        var appDetails = urls.IndexOf("https://store.steampowered.com/api/appdetails?appids=4001890");
        Assert.True(appDetails >= 0);
        Assert.Contains("storesearch", urls[^1]);
        Assert.True(appDetails < urls.Count - 1);
    }

    [Fact]
    public void SteamHeaderImageFromAppDetails()
    {
        const string json = """
            { "4001890": { "success": true, "data": {
                "name": "How to Fish",
                "header_image": "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/4001890/abc/header.jpg?t=1",
                "capsule_image": "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/4001890/def/capsule_231x87.jpg?t=1" } } }
            """;
        Assert.Contains("/header.jpg", GameCovers.SteamHeaderImageUrl(json));
        Assert.Null(GameCovers.SteamHeaderImageUrl("""{ "5208630": { "success": false } }"""));
        Assert.Null(GameCovers.SteamHeaderImageUrl("{ broken"));
    }
}

public class GameLibraryDedupeTests
{
    private static GameEntry Entry(string name, string source, string? cover = null) =>
        new(Id: source + ":" + name, Name: name, Source: source,
            LaunchTarget: "target:" + name, CoverPath: cover);

    [Fact]
    public void DedupesByNameAndSourceCaseInsensitivelyAndSortsByName()
    {
        var result = GameLibrary.DedupeAndSort([
            Entry("Witcher 3", GameLibrary.SourceGog),
            Entry("dota 2", GameLibrary.SourceSteam),
            Entry("Dota 2", GameLibrary.SourceSteam),
            Entry("Dota 2", GameLibrary.SourceShortcut),   // same name, other source: kept
            Entry("Alan Wake", GameLibrary.SourceEpic),
        ]);
        Assert.Equal(
            ["Alan Wake", "dota 2", "Dota 2", "Witcher 3"],
            result.Select(e => e.Name).ToArray());
        Assert.Equal(
            [GameLibrary.SourceEpic, GameLibrary.SourceSteam, GameLibrary.SourceShortcut, GameLibrary.SourceGog],
            result.Select(e => e.Source).ToArray());
    }

    [Fact]
    public void PrefersTheCopyWithACoverAndDropsEmptyEntries()
    {
        var result = GameLibrary.DedupeAndSort([
            Entry("Hades", GameLibrary.SourceSteam),
            Entry("Hades", GameLibrary.SourceSteam, cover: @"C:\cache\1145360_library_600x900.jpg"),
            Entry("", GameLibrary.SourceSteam),
            new GameEntry("x", "No Target", GameLibrary.SourceManual, ""),
        ]);
        var only = Assert.Single(result);
        Assert.Equal(@"C:\cache\1145360_library_600x900.jpg", only.CoverPath);
    }
}

public class GameLibraryShortcutFolderTests
{
    [Theory]
    [InlineData(@"C:\Users\me\Desktop\Games\Hades.lnk", true)]
    [InlineData(@"C:\Users\me\Desktop\Игры\Hades.lnk", true)]
    [InlineData(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Steam\Dota 2.lnk", true)]
    [InlineData(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Epic Games\Fortnite.lnk", true)]
    [InlineData(@"C:\Users\me\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\GOG Galaxy\Witcher.lnk", true)]
    [InlineData(@"C:\Users\me\Desktop\Hades.lnk", false)]                    // loose on the desktop: not taken
    [InlineData(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Notepad.lnk", false)]
    [InlineData(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Games.lnk", false)]  // file name does not count
    public void OnlyGameFoldersCount(string path, bool expected) =>
        Assert.Equal(expected, GameLibrary.IsInGamesFolder(path));
}

public class GameLibraryXboxTests
{
    [Fact]
    public void ParsesMicrosoftGameConfig()
    {
        var config = GameLibrary.ParseMicrosoftGameConfig("""
            <?xml version="1.0" encoding="utf-8"?>
            <Game configVersion="1">
              <Identity Name="Microsoft.HaloInfinite" Publisher="CN=Microsoft" Version="1.0.0.0" />
              <ExecutableList>
                <Executable Name="HaloInfinite.exe" OverrideDisplayName="Halo Infinite" TargetDeviceFamily="PC" />
              </ExecutableList>
              <ShellVisuals DefaultDisplayName="Halo Infinite" PublisherDisplayName="Xbox Game Studios"
                            Square150x150Logo="Assets\Logo.png" Wide310x150Logo="Assets\WideLogo.png" />
            </Game>
            """);
        Assert.Equal("Halo Infinite", config.DisplayName);
        Assert.Equal("HaloInfinite.exe", config.Executable);   // not Identity's Name
        Assert.Equal(@"Assets\WideLogo.png", config.Logo);      // wide logo preferred
    }

    [Fact]
    public void MicrosoftGameConfigMissingPiecesStayNull()
    {
        var config = GameLibrary.ParseMicrosoftGameConfig("<Game><Identity Name=\"X\" /></Game>");
        Assert.Null(config.DisplayName);
        Assert.Null(config.Executable);
        Assert.Null(config.Logo);
        Assert.Null(GameLibrary.ParseMicrosoftGameConfig("").DisplayName);
    }

    [Theory]
    [InlineData("XboxGames", @"D:\", @"D:\XboxGames")]
    [InlineData("XboxGames\r\n", @"C:\", @"C:\XboxGames")]
    [InlineData(@"E:\My Games\Xbox", @"C:\", @"E:\My Games\Xbox")]
    [InlineData("", @"C:\", null)]
    [InlineData("  \n ", @"C:\", null)]
    public void GamingRootPointsAtTheGamesFolder(string content, string driveRoot, string? expected) =>
        Assert.Equal(expected, GameLibrary.ParseGamingRoot(content, driveRoot));

    [Theory]
    [InlineData(@"C:\XboxGames\Halo Infinite\Content", true)]
    [InlineData(@"d:\xboxgames\Forza Horizon 5", true)]
    [InlineData(@"C:\Program Files\WindowsApps\Microsoft.GamingApp_1.0_x64__8wekyb3d8bbwe", false)]
    [InlineData(@"C:\Games\XboxGamesBackup\Halo", false)]
    public void OnlyXboxGamesRootsCountAsXboxInstalls(string path, bool expected) =>
        Assert.Equal(expected, GameLibrary.IsXboxGamesPath(path));

    [Theory]
    [InlineData("Microsoft.HaloInfinite_1.0.0.0_x64__8wekyb3d8bbwe", "Microsoft.HaloInfinite_8wekyb3d8bbwe")]
    [InlineData("SomeGame_2.1_neutral_~_abc123publisher", "SomeGame_abc123publisher")]
    [InlineData("NotAPackageName", null)]
    [InlineData("", null)]
    public void PackageFamilyNameFromFullName(string fullName, string? expected) =>
        Assert.Equal(expected, GameLibrary.PackageFamilyName(fullName));

    [Fact]
    public void XboxAppItselfIsNotAGame()
    {
        Assert.True(GameLibrary.IsXboxAppPackage("Microsoft.GamingApp_2401.1001.0.0_x64__8wekyb3d8bbwe"));
        Assert.True(GameLibrary.IsXboxAppPackage("Microsoft.GamingServices_1.0_x64__8wekyb3d8bbwe"));
        Assert.False(GameLibrary.IsXboxAppPackage("Microsoft.HaloInfinite_1.0_x64__8wekyb3d8bbwe"));
    }

    [Fact]
    public void PicksTheBiggestRealExeAndSkipsHelpers()
    {
        var picked = GameLibrary.PickGameExecutable([
            (@"C:\XboxGames\Game\Content\CrashReporter.exe", 900_000_000),
            (@"C:\XboxGames\Game\Content\unins000.exe", 800_000_000),
            (@"C:\XboxGames\Game\Content\Game.exe", 50_000_000),
            (@"C:\XboxGames\Game\Content\Engine\EditorHelper.exe", 60_000_000),
        ]);
        Assert.Equal(@"C:\XboxGames\Game\Content\Game.exe", picked);
        Assert.Null(GameLibrary.PickGameExecutable([]));
        Assert.Null(GameLibrary.PickGameExecutable([(@"C:\x\setup.exe", 10)]));
    }
}


public class GameLibraryEpicDeepSearchTests
{
    [Fact]
    public void ManifestWithBomTrailingCommaAndStringBoolsParses()
    {
        var app = GameLibrary.ParseEpicManifest(
            "\uFEFF{ \"DisplayName\": \"Genshin Impact\", \"AppName\": \"Genshin\", " +
            "\"bIsIncompleteInstall\": \"false\", \"bIsPlugin\": 0, }");
        Assert.NotNull(app);
        Assert.Equal("Genshin Impact", app.DisplayName);
        Assert.False(app.IsIncompleteInstall);
        Assert.False(app.IsPlugin);

        var half = GameLibrary.ParseEpicManifest(
            """{ "DisplayName": "Half", "bIsIncompleteInstall": "true" }""");
        Assert.True(half!.IsIncompleteInstall);
    }

    [Fact]
    public void DisplayNameFallsBackToAppNameThenFolder()
    {
        Assert.Equal("Fortnite", GameLibrary.EpicDisplayName(
            GameLibrary.ParseEpicManifest("""{ "DisplayName": "", "AppName": "Fortnite" }""")));
        Assert.Equal("AlanWake2", GameLibrary.EpicDisplayName(
            GameLibrary.ParseEpicManifest(
                """{ "InstallLocation": "D:\\Epic Games\\AlanWake2" }""")));
        Assert.Null(GameLibrary.EpicDisplayName(
            GameLibrary.ParseEpicManifest("""{ "CatalogItemId": "abc" }""")));
        Assert.Null(GameLibrary.EpicDisplayName(null));
    }

    [Fact]
    public void ManifestDirsIncludeLocalAppData()
    {
        var dirs = GameLibrary.EpicManifestDirs([], @"C:\ProgramData", @"C:\Users\me\AppData\Local");
        Assert.Contains(@"C:\Users\me\AppData\Local\EpicGamesLauncher\Data\Manifests", dirs);
        Assert.Contains(@"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests", dirs);
    }

    [Fact]
    public void ManualFolderCandidatesCoverEveryLevel()
    {
        var dirs = GameLibrary.EpicManualDirs(@"D:\Epic Games");
        Assert.Contains(@"D:\Epic Games", dirs);
        Assert.Contains(@"D:\Epic Games\Manifests", dirs);
        Assert.Contains(@"D:\Epic Games\Data\Manifests", dirs);
        Assert.Contains(@"D:\Epic Games\EpicGamesLauncher\Data\Manifests", dirs);
        Assert.Equal(dirs.Count, dirs.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void ManifestFilesAreFoundInSubfolders()
    {
        var root = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "lagoon-epic-test-" + Guid.NewGuid().ToString("N")));
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "a.item"), "{}");
            var sub = Directory.CreateDirectory(Path.Combine(root.FullName, "nested", "deeper"));
            File.WriteAllText(Path.Combine(sub.FullName, "b.item"), "{}");
            File.WriteAllText(Path.Combine(sub.FullName, "not-a-manifest.json"), "{}");

            var files = GameLibrary.EpicManifestFiles(root.FullName);
            Assert.Equal(2, files.Count);
            Assert.Contains(files, f => f.EndsWith("a.item"));
            Assert.Contains(files, f => f.EndsWith("b.item"));
            Assert.Empty(GameLibrary.EpicManifestFiles(Path.Combine(root.FullName, "missing")));
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact]
    public void DedupePrefersLauncherUriOverBareExe()
    {
        var result = GameLibrary.DedupeAndSort([
            new GameEntry("epic-folder:x", "Fortnite", GameLibrary.SourceEpic,
                @"C:\Epic Games\Fortnite\Fortnite.exe"),
            new GameEntry("epic:Fortnite", "Fortnite", GameLibrary.SourceEpic,
                "com.epicgames.launcher://apps/fn%3Aabc%3AFortnite?action=launch&silent=true"),
        ]);
        var only = Assert.Single(result);
        Assert.StartsWith("com.epicgames.launcher://", only.LaunchTarget);
    }
}

public class GameCoversFallbackTests
{
    [Theory]
    [InlineData("Fortnite", "fortnite")]
    [InlineData("Alan Wake 2", "alan-wake-2")]
    [InlineData("Tom Clancy's Rainbow Six Siege", "tom-clancy-s-rainbow-six-siege")]
    [InlineData("  --Game!!  Name-- ", "game-name")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void SlugifyForEpicStoreContent(string? name, string expected) =>
        Assert.Equal(expected, GameCovers.Slugify(name));

    [Fact]
    public void EpicStoreContentPrefersPortraitHeroArt()
    {
        // shape of the live store-content answer for fortnite: no keyImages, the
        // portrait art hangs off pages[0].data.hero / about, ratings elsewhere
        const string json = """
            { "pages": [ { "data": {
                "hero": { "portraitBackgroundImageUrl":
                    "https://cdn2.unrealengine.com/fortnite-portrait-1200x1600-abc.jpg",
                    "logoImageUrl": "https://cdn2.unrealengine.com/fortnite-logo.png" },
                "about": { "image": { "src":
                    "https://cdn2.unrealengine.com/fortnite-about-1200x1600-def.jpg" } },
                "ageRating": { "image": "https://cdn2.unrealengine.com/esrb-rating-1200x1600.jpg" }
            } } ] }
            """;
        Assert.Equal("https://cdn2.unrealengine.com/fortnite-portrait-1200x1600-abc.jpg",
            GameCovers.EpicStoreContentImageUrl(json));
    }

    [Fact]
    public void EpicStoreContentFallsBackToAboutThenSizedJpg()
    {
        const string aboutOnly = """
            { "pages": [ { "data": { "about": { "image": { "src":
                "https://cdn2.unrealengine.com/game-about-1200x1600-def.jpg" } } } } ] }
            """;
        Assert.Equal("https://cdn2.unrealengine.com/game-about-1200x1600-def.jpg",
            GameCovers.EpicStoreContentImageUrl(aboutOnly));

        const string sizedOnly = """
            { "pages": [ { "data": {
                "ageRating": "https://cdn2.unrealengine.com/pegi-rating-1200x1600.jpg",
                "logo": "https://cdn2.unrealengine.com/game-logo-1200x1600.jpg",
                "gallery": [ "https://cdn2.unrealengine.com/game-keyart-1200x1600-xyz.jpg?h=1" ]
            } } ] }
            """;
        Assert.Equal("https://cdn2.unrealengine.com/game-keyart-1200x1600-xyz.jpg?h=1",
            GameCovers.EpicStoreContentImageUrl(sizedOnly));
        Assert.Null(GameCovers.EpicStoreContentImageUrl("{ broken"));
        Assert.Null(GameCovers.EpicStoreContentImageUrl("""{ "pages": [] }"""));
    }

    [Fact]
    public void EpicCandidatesWithoutCoverUrlUseStoreContentSlug()
    {
        // found only by its .egstore folder: no manifest, CoverUrl null — still covered
        var fromFolder = new GameEntry(
            @"epic-folder:C:\Program Files\Epic Games\Fortnite", "Fortnite",
            GameLibrary.SourceEpic, @"C:\Program Files\Epic Games\Fortnite\Fortnite.exe");
        var urls = GameCovers.CandidateUrls(fromFolder);
        Assert.Equal(
            "https://store-content-ipv4.ak.epicgames.com/api/en-US/content/products/fortnite",
            urls[0]);

        // with a manifest the catalog URL (401 today) stays, but after store-content
        var fromManifest = fromFolder with
        {
            Id = "epic:Fortnite",
            CoverUrl = "https://catalog-public-service-prod06.ol.epicgames.com/catalog/api/shared/namespace/fn/bulk/items?id=abc",
        };
        urls = GameCovers.CandidateUrls(fromManifest);
        Assert.Contains("store-content", urls[0]);
        Assert.Contains("catalog-public-service", urls[1]);
    }

    [Fact]
    public void SteamDemoSearchesFullNameThenBaseName()
    {
        var game = new GameEntry("steam:5208630", "Fart Together Demo",
            GameLibrary.SourceSteam, "steam://rungameid/5208630",
            CoverUrl: "https://cdn.cloudflare.steamstatic.com/steam/apps/5208630/library_600x900.jpg");
        var urls = GameCovers.CandidateUrls(game);
        var appDetails = urls.IndexOf("https://store.steampowered.com/api/appdetails?appids=5208630");
        var full = urls.FindIndex(u => u.Contains("term=Fart%20Together%20Demo"));
        var baseName = urls.FindIndex(u => u.Contains("term=Fart%20Together&"));
        Assert.True(appDetails >= 0 && appDetails < full && full < baseName,
            string.Join("\n", urls));
        Assert.Equal(["Fart Together Demo", "Fart Together"],
            GameCovers.SteamSearchTerms("Fart Together Demo"));
        Assert.Equal(["Game"], GameCovers.SteamSearchTerms("Game (Playtest)"));
    }

    [Fact]
    public void SteamSearchAcceptsBaseGameForDemoAndUpgradesTinyImage()
    {
        const string json = """
            { "total": 1, "items": [ {
                "type": "app", "name": "Fart Together", "id": 5117550,
                "tiny_image": "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/5117550/hashabc/capsule_231x87.jpg?t=1700000000"
            } ] }
            """;
        Assert.Equal(
            "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/5117550/hashabc/capsule_616x353.jpg",
            GameCovers.SteamSearchImageUrl(json, "Fart Together Demo"));
        var hit = GameCovers.SteamSearchMatch(json, "Fart Together Demo");
        Assert.Equal("5117550", hit?.AppId);
    }

    [Fact]
    public void SteamSearchPrefersExactNameAndRefusesStrangers()
    {
        const string json = """
            { "total": 2, "items": [
                { "type": "app", "name": "Fart Together", "id": 5117550,
                  "tiny_image": "https://cdn.example/apps/5117550/capsule_231x87.jpg" },
                { "type": "app", "name": "Fart Together Demo", "id": 5208630,
                  "tiny_image": "https://cdn.example/apps/5208630/capsule_231x87.jpg" } ] }
            """;
        // the demo's own art wins over the base game listed before it
        Assert.Contains("/5208630/", GameCovers.SteamSearchImageUrl(json, "Fart Together Demo"));
        // a different game is never substituted
        Assert.Null(GameCovers.SteamSearchImageUrl(json, "WARDOGS"));
        Assert.Null(GameCovers.SteamSearchImageUrl("""{ "total": 0, "items": [] }""", "WARDOGS"));
        Assert.Null(GameCovers.SteamSearchImageUrl("{ broken", "WARDOGS"));
    }

    [Fact]
    public void SteamSearchKeepsNonCapsuleTinyImageAsIs()
    {
        const string json = """
            { "total": 1, "items": [ { "name": "WARDOGS", "id": 1867240,
                "tiny_image": "https://cdn.example/apps/1867240/header.jpg?t=1" } ] }
            """;
        Assert.Equal("https://cdn.example/apps/1867240/header.jpg?t=1",
            GameCovers.SteamSearchImageUrl(json, "WARDOGS"));
    }

    [Fact]
    public void AnyGameWithoutCoverGetsTheByNameSearchFallback()
    {
        var gog = new GameEntry("gog:123", "Hades", GameLibrary.SourceGog, @"C:\Games\Hades\Hades.exe");
        var urls = GameCovers.CandidateUrls(gog);
        Assert.Single(urls);
        Assert.Contains("storesearch/?term=Hades", urls[0]);
    }

    [Fact]
    public void MissCacheIsVersionedPastTheOldMisses()
    {
        // WARDOGS 1867240 had a .miss2 from before its appdetails art was reachable;
        // the new suffix makes it (and every other old miss) retry at once
        Assert.Equal(".miss3", GameCovers.MissSuffix);
    }
}

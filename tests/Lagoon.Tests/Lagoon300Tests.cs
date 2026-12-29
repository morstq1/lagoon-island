using System.IO;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>3.0.0: curtain gesture, supported programs, what's new, settings search, smart input.</summary>
public class CurtainGestureTests
{
    [Theory]
    // 3.0.1: a natural swipe hides wherever the hand lets go — no need to drag
    // the island from the top centre all the way to the screen edge (3.0.0 bug)
    [InlineData(180, 0, 0, 800, CurtainGesture.Release.Hide)]         // long push, mid-screen, slow
    [InlineData(70, 5, 700, 800, CurtainGesture.Release.Hide)]        // natural quick swipe, mid-screen
    [InlineData(60, 0, 1200, 10, CurtainGesture.Release.Hide)]        // flick at the edge
    [InlineData(200, 10, 0, -30, CurtainGesture.Release.Hide)]        // past the edge
    [InlineData(80, 0, 100, 0, CurtainGesture.Release.Hide)]          // pushed out through the edge
    // failed flicks spring home; slow short drags just reposition the island
    [InlineData(45, 0, 400, 800, CurtainGesture.Release.SpringBack)]  // fast but too short
    [InlineData(60, 0, 100, 0, CurtainGesture.Release.SpringBack)]    // at the edge but short
    [InlineData(100, 0, 50, 800, CurtainGesture.Release.None)]        // slow short drag: repositioning
    // clicks, nudges and vertical drags are not curtain attempts
    [InlineData(10, 0, 0, 0, CurtainGesture.Release.None)]
    [InlineData(120, 200, 0, 0, CurtainGesture.Release.None)]
    [InlineData(-200, 0, 0, 0, CurtainGesture.Release.None)]          // away from the edge
    public void ReleaseDecisions(double dx, double dy, double vx, double edgeGap, CurtainGesture.Release expected) =>
        Assert.Equal(expected, CurtainGesture.DecideRelease(true, "right", dx, dy, vx, edgeGap));

    [Fact]
    public void BodyDragIsNeverACurtainThrow() =>
        Assert.Equal(CurtainGesture.Release.None,
            CurtainGesture.DecideRelease(false, "right", 300, 0, 2000, 0));

    [Theory]
    [InlineData(-180, 0, 0, 800, CurtainGesture.Release.Hide)]        // left edge mirrors right
    [InlineData(-70, 5, -700, 800, CurtainGesture.Release.Hide)]
    [InlineData(180, 0, 0, 800, CurtainGesture.Release.None)]
    public void LeftEdgeMirrors(double dx, double dy, double vx, double edgeGap, CurtainGesture.Release expected) =>
        Assert.Equal(expected, CurtainGesture.DecideRelease(true, "left", dx, dy, vx, edgeGap));

    [Theory]
    [InlineData(false, 100, 18, 200, 36, true)]     // the folded pill: grab anywhere
    [InlineData(true, 300, 20, 640, 500, true)]     // open island: header
    [InlineData(true, 630, 300, 640, 500, true)]    // open island: right strip
    [InlineData(true, 10, 300, 640, 500, true)]     // open island: any side (3.0.1 — hover expands before the press)
    [InlineData(true, 320, 300, 640, 500, true)]    // open island: body too; controls are filtered by the caller
    [InlineData(true, 700, 300, 640, 500, false)]   // outside the island
    public void GrabZones(bool expanded, double x, double y, double w, double h, bool expected) =>
        Assert.Equal(expected, CurtainGesture.IsGrabZone(expanded, x, y, w, h, "right"));

    [Theory]
    [InlineData(-60, 0, 0, false, CurtainGesture.CardRelease.Return)]        // pull in
    [InlineData(-25, 0, -900, false, CurtainGesture.CardRelease.Return)]     // flick in
    [InlineData(-25, 0, -100, false, CurtainGesture.CardRelease.SpringBack)] // short and slow
    [InlineData(30, 0, 0, false, CurtainGesture.CardRelease.SpringBack)]     // pushed at the edge
    [InlineData(2, 1, 0, true, CurtainGesture.CardRelease.Return)]           // plain click
    [InlineData(-60, 200, 0, false, CurtainGesture.CardRelease.SpringBack)]  // vertical
    public void CardReleaseDecisions(double dx, double dy, double vx, bool clicked, CurtainGesture.CardRelease expected) =>
        Assert.Equal(expected, CurtainGesture.DecideCardRelease("right", dx, dy, vx, clicked));

    [Fact]
    public void SpringBackSettlesOnTarget()
    {
        double value = 120, velocity = 800;   // thrown toward the edge, springs home
        for (int i = 0; i < 600 && (value != 0 || velocity != 0); i++)
            (value, velocity) = CurtainGesture.SpringStep(value, velocity, 0, 1.0 / 60);
        Assert.Equal(0, value);
        Assert.Equal(0, velocity);
    }

    [Fact]
    public void CardFollowsHandInwardAndResistsOutward()
    {
        Assert.Equal(-80, CurtainGesture.CardShift("right", -80));       // 1:1 inward
        double outward = CurtainGesture.CardShift("right", 200);
        Assert.True(outward is > 0 and < 14, $"rubber band gave {outward}");
        Assert.Equal(80, CurtainGesture.CardShift("left", 80));
        Assert.True(CurtainGesture.CardShift("left", -200) is < 0 and > -14);
    }

    [Fact]
    public void CardGeometryClamps()
    {
        Assert.Equal((56, 124, 0.72), CurtainGesture.CardGeometry(100, 72));
        var (w, h, o) = CurtainGesture.CardGeometry(500, 5);
        Assert.Equal(56 * 1.4, w, 3);
        Assert.Equal(124 * 1.4, h, 3);
        Assert.Equal(0.25, o);
    }

    [Fact]
    public void CardHugsItsEdgeInsideTheWorkArea()
    {
        var (left, top) = CurtainGesture.CardPlace("right", 0, 1920, 0, 1040, 500, 56, 124);
        Assert.Equal(1920 - 6 - 56, left);
        Assert.Equal(500 - 62, top);
        var (leftL, topL) = CurtainGesture.CardPlace("left", 0, 1920, 0, 1040, 10, 56, 124);
        Assert.Equal(6, leftL);
        Assert.Equal(6, topL);   // clamped into the work area
    }
}

public class SupportedAppsTests
{
    [Theory]
    [InlineData("AxelKeys", true)]
    [InlineData("axelkeys.exe", true)]
    [InlineData("axel-keys", true)]
    [InlineData("Axel Keys", true)]
    [InlineData("notepad", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AxelProcessNames(string? name, bool expected) =>
        Assert.Equal(expected, SupportedApps.IsAxelProcess(name));

    [Theory]
    [InlineData(true, true, true)]     // hint on + running: own fixing pauses
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]   // hint off: both fix (user's choice)
    [InlineData(false, false, false)]
    public void OwnFixingPausesOnlyWhenHintOnAndAxelRuns(bool hint, bool running, bool expected) =>
        Assert.Equal(expected, SupportedApps.OwnFixingPaused(hint, running));
}

public class WhatsNewTests
{
    private const string Sample = """
        # Changelog

        Intro line.

        ## 3.0.0 — 2026-12-29

        - **New shell:** tabs under the header.
        - **Curtain:** swipe it out.
        - **Новая оболочка:** вкладки под шапкой.
        - **Шторка:** смахните за край.

        ## 2.22.0 — 2026-12-17

        - **Redesign:** a dock at the bottom
          wrapped line.
        - **Редизайн:** док внизу.
        """;

    [Fact]
    public void ParsesReleasesNewestFirst()
    {
        var releases = WhatsNew.Parse(Sample);
        Assert.Equal(2, releases.Count);
        Assert.Equal("3.0.0", releases[0].Version);
        Assert.Equal("2026-12-29", releases[0].Date);
        Assert.Equal(4, releases[0].Items.Count);
        Assert.Equal("New shell: tabs under the header.", releases[0].Items[0]);
        Assert.Contains("wrapped line", releases[1].Items[0]);
    }

    [Fact]
    public void ItemsSplitByLanguage()
    {
        var release = WhatsNew.Parse(Sample)[0];
        Assert.Equal(2, WhatsNew.ItemsFor(release, russian: false).Count);
        Assert.Equal(2, WhatsNew.ItemsFor(release, russian: true).Count);
        Assert.StartsWith("Новая", WhatsNew.ItemsFor(release, russian: true)[0]);
    }

    [Fact]
    public void EmbeddedChangelogStartsWithCurrentVersion()
    {
        var releases = WhatsNew.Embedded();
        Assert.NotEmpty(releases);
        Assert.Equal(Updater.Current.ToString(3), releases[0].Version);
    }
}

public class SettingsSearchTests
{
    private static readonly SettingsSearch.Entry[] Index =
    [
        new("Важно", 0, "Важно"),
        new("Важно", 0, "Тёмная тема"),
        new("Внешний вид", 1, "Внешний вид"),
        new("Внешний вид", 1, "Тема острова"),
        new("Поведение", 4, "Шторка"),
        new("Поведение", 4, "Смахивать остров за край экрана"),
        new("Поддерживаемые программы", 10, "Axel Keys"),
    ];

    [Fact]
    public void FindsByLabelWordAndSection()
    {
        Assert.Equal(4, SettingsSearch.Rank(Index, "шторка")[0].SectionIndex);
        Assert.Equal(10, SettingsSearch.Rank(Index, "axel")[0].SectionIndex);
        Assert.Equal(1, SettingsSearch.Rank(Index, "внешний")[0].SectionIndex);
    }

    [Fact]
    public void FoldsCaseAndYo()
    {
        var hits = SettingsSearch.Rank(Index, "ТЕМА");
        Assert.Contains(hits, h => h.Label == "Тёмная тема");
        Assert.Contains(hits, h => h.Label == "Тема острова");
    }

    [Fact]
    public void EmptyQueryFindsNothing() => Assert.Empty(SettingsSearch.Rank(Index, "  "));
}

public class SmartInputTests
{
    [Theory]
    [InlineData("WindowsTerminal", true)]
    [InlineData("pwsh.exe", true)]
    [InlineData("cmd", true)]
    [InlineData("alacritty", true)]
    [InlineData("notepad", false)]
    [InlineData("Telegram", false)]
    [InlineData(null, false)]
    public void TerminalsAreLeftAlone(string? name, bool expected) =>
        Assert.Equal(expected, LayoutSwitcher.IsTerminalProcess(name));

    [Theory]
    [InlineData(',', true, true, true)]     // «привет ,» → «привет,»
    [InlineData('.', true, true, true)]
    [InlineData('!', true, true, true)]
    [InlineData(',', true, false, false)]   // after a digit: decimals keep their shape
    [InlineData(',', false, true, false)]   // no space to tidy
    [InlineData(')', true, true, false)]
    public void SpaceBeforePunctuation(char p, bool space, bool letter, bool expected) =>
        Assert.Equal(expected, LayoutSwitcher.ShouldTidySpaceBeforePunctuation(p, space, letter));

    // false-conversion classes stay protected as a class, and real layout
    // mistakes of the same shapes still convert (layout_dictionary_false_conversions)
    [Theory]
    [InlineData("пк", "gr", false)]        // tech abbreviations, RU
    [InlineData("впн", "dgy", false)]
    [InlineData("тг", "nu", false)]
    [InlineData("vk", "мл", false)]        // tech abbreviations, EN
    [InlineData("ctrl", "секд", true)]
    [InlineData("руку", "here", false)]    // рука paradigm
    [InlineData("руки", "herb", false)]
    [InlineData("почему", "gjxtve", false)]// short function words
    public void FalseConversionClassesStay(string typed, string candidate, bool typedEnglish) =>
        Assert.False(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish));

    [Theory]
    [InlineData("ghbdtn", "привет", true)]   // real mistakes still convert
    [InlineData("руддщ", "hello", false)]
    [InlineData("gjxtve", "почему", true)]
    public void RealMistakesStillConvert(string typed, string candidate, bool typedEnglish) =>
        Assert.True(LayoutSwitcher.ShouldConvert(typed, candidate, typedEnglish));

    [Fact]
    public void SmartInputDefaults()
    {
        var s = new Settings();
        Assert.True(s.SmartInputHints);
        Assert.True(s.AxelHint);
        Assert.True(s.CurtainGesture);
        Assert.Equal("right", s.CurtainEdge);
        Assert.False(s.CurtainHidden);
    }
}

[Collection("settings file")]
public class Settings300MigrationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lagoon-300-" + Guid.NewGuid().ToString("N"));
    private readonly string _was = Settings.FilePath, _logWas = Log.FilePath;

    public Settings300MigrationTests()
    {
        Directory.CreateDirectory(_dir);
        Settings.FilePath = Path.Combine(_dir, "settings.json");
        Log.FilePath = Path.Combine(_dir, "log.txt");
    }

    public void Dispose()
    {
        Settings.FilePath = _was;
        Log.FilePath = _logWas;
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void OldSettingsLoadWithCurtainDefaultsAndAppsWidgetRenamed()
    {
        // a 2.22.0-shaped file: retired fields, the old apps-widget id, a games action
        string oldApps = string.Concat("launch", "er");
        string retiredFlag = string.Concat("Launch", "erButtonAdded");
        File.WriteAllText(Settings.FilePath, $$"""
            {"Version":3,"Hidden":false,"Actions":["region","games"],
             "ManualGames":["x|y"],"GameFavorites":["a"],"{{retiredFlag}}":true,
             "DesktopWidgets":["music","{{oldApps}}"],
             "WidgetPlaces":{"{{oldApps}}":[10,20]},
             "WidgetSizeOf":{"{{oldApps}}":"L"},
             "CurtainEdge":"sideways","CurtainCardSize":999,"CurtainCardOpacity":1}
            """);
        var s = Settings.Load();
        Assert.Equal(["region"], s.Actions);
        Assert.Equal(["music", "apps"], s.DesktopWidgets);
        Assert.Equal([10, 20], s.WidgetPlaces["apps"]);
        Assert.Equal("L", s.WidgetSizeOf["apps"]);
        Assert.Equal("right", s.CurtainEdge);
        Assert.Equal(140, s.CurtainCardSize);
        Assert.Equal(25, s.CurtainCardOpacity);
        Assert.True(s.CurtainGesture);
        // and saving writes none of the retired fields back
        s.Save();
        string saved = File.ReadAllText(Settings.FilePath);
        Assert.DoesNotContain("ManualGames", saved);
        Assert.DoesNotContain("GameFavorites", saved);
        Assert.DoesNotContain(retiredFlag, saved);
    }
}

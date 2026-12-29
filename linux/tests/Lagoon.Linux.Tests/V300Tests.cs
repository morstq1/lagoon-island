using Lagoon.Services;
using Xunit;

namespace Lagoon.Linux.Tests;

// 3.0.0 pure logic: curtain gesture, smart input classes, supported apps,
// changelog parsing, updater asset rules, portal reply parsing, hotkey
// triggers, settings defaults/migration shape.
public class V300Tests
{
    // ---------------------------------------------------------------- curtain

    [Theory]
    // dx, dy, velX, edgeGap, edge, expected — Windows 3.0.1 parity thresholds
    [InlineData(70, 5, 700, 800, 1, CurtainGesture.Outcome.Tuck)]        // natural swipe mid-screen
    [InlineData(200, 10, 100, 800, 1, CurtainGesture.Outcome.Tuck)]      // long push, even slowly
    [InlineData(80, 5, 100, 10, 1, CurtainGesture.Outcome.Tuck)]         // shorter push ending at the edge
    [InlineData(50, 5, 400, 800, 1, CurtainGesture.Outcome.SpringBack)]  // failed flick springs home
    [InlineData(80, 5, 100, 800, 1, CurtainGesture.Outcome.Move)]        // slow short drag: repositioning
    [InlineData(30, 5, 2000, 10, 1, CurtainGesture.Outcome.Move)]        // too short: a nudge
    [InlineData(200, 200, 2000, 10, 1, CurtainGesture.Outcome.Move)]     // diagonal
    [InlineData(-70, 5, -700, 800, -1, CurtainGesture.Outcome.Tuck)]     // left edge mirror swipe
    [InlineData(-200, 10, -100, 800, -1, CurtainGesture.Outcome.Tuck)]   // left edge long push
    [InlineData(-200, 10, -2000, 800, 1, CurtainGesture.Outcome.Move)]   // wrong way
    public void CurtainDecide(double dx, double dy, double vel, double edgeGap, int edge,
        CurtainGesture.Outcome expected) =>
        Assert.Equal(expected, CurtainGesture.Decide(dx, dy, vel, edgeGap, edge));

    [Theory]
    [InlineData(false, 100, 18, 200, 36, 1, true)]    // pill body
    [InlineData(true, 300, 200, 608, 462, 1, true)]   // expanded island body, not only the header
    [InlineData(true, 10, 430, 608, 462, -1, true)]   // expanded, left edge
    [InlineData(true, 700, 200, 608, 462, 1, false)]  // outside the island
    [InlineData(false, 100, 18, 0, 36, 1, false)]     // degenerate size
    public void CurtainGrabZone(bool expanded, double x, double y, double w, double h, int edge, bool expected) =>
        Assert.Equal(expected, CurtainGesture.IsGrabZone(expanded, x, y, w, h, edge));

    [Theory]
    [InlineData(-60, 0, 1, true)]     // pulled far enough from the right edge
    [InlineData(-20, -800, 1, true)]  // flicked away
    [InlineData(-20, -100, 1, false)] // weak pull springs back
    [InlineData(10, 900, 1, false)]   // pushed into the edge
    [InlineData(60, 0, -1, true)]     // left edge mirror
    public void CardPull(double dx, double vel, int edge, bool expected) =>
        Assert.Equal(expected, CurtainGesture.CardPullCommits(dx, vel, edge));

    [Fact]
    public void CardPlaceFlushWithEdge()
    {
        var (x, y) = CurtainGesture.CardPlace(1920, 0, 1920, 1080, 72, 86, 1);
        Assert.Equal(1920 + 1920 - 72, x);
        Assert.InRange(y, 8, 1080 - 86 - 8);
        var (lx, _) = CurtainGesture.CardPlace(0, 0, 1920, 1080, 72, 86, -1);
        Assert.Equal(0, lx);
    }

    // ---------------------------------------------------------------- smart input

    [Theory]
    [InlineData("gnome-terminal", "Gnome-terminal", true)]
    [InlineData("konsole", "konsole", true)]
    [InlineData("Alacritty", "Alacritty", true)]
    [InlineData("kitty", "kitty", true)]
    [InlineData("wezterm", "org.wezfurlong.wezterm", true)]
    [InlineData("firefox", "Firefox", false)]
    [InlineData("code", "Code", false)]
    public void TerminalClasses(string instance, string cls, bool expected) =>
        Assert.Equal(expected, SmartInput.IsTerminalClass(instance, cls));

    [Theory]
    [InlineData("pinentry-gnome3", "Pinentry", true)]
    [InlineData("keepassxc", "KeePassXC", true)]
    [InlineData("bitwarden", "Bitwarden", true)]
    [InlineData("1password", "1Password", true)]
    [InlineData("gnome-keyring", "Gnome-keyring", true)]
    [InlineData("telegram", "TelegramDesktop", false)]
    public void SecretClasses(string instance, string cls, bool expected) =>
        Assert.Equal(expected, SmartInput.IsSecretClass(instance, cls));

    [Fact]
    public void FixUndo()
    {
        var fix = new SmartInput.Fix("ghbdtn", "привет", ' ', true, 1000);
        Assert.True(fix.CanUndo(1000));
        Assert.True(fix.CanUndo(1000 + SmartInput.Fix.UndoWindowMs));
        Assert.False(fix.CanUndo(1000 + SmartInput.Fix.UndoWindowMs + 1));
        Assert.Equal(7, fix.UndoBackspaces);
        Assert.Equal("ghbdtn ", fix.UndoText);
    }

    // ---------------------------------------------------------------- supported apps

    [Theory]
    [InlineData("AxelKeys", true)]
    [InlineData("axel-keys", true)]
    [InlineData("Axel Keys", true)]
    [InlineData("axelkeys-helper", false)]
    [InlineData("lagoon", false)]
    public void AxelProcessNames(string name, bool expected) =>
        Assert.Equal(expected, SupportedApps.NameMatches(name, SupportedApps.AxelKeys.ProcessNames));

    [Fact]
    public void AxelIsFirstAndLinksToReleases()
    {
        Assert.Equal("Axel Keys", SupportedApps.All[0].Name);
        Assert.Equal("https://github.com/ARTEMKOPIK/axel-keys/releases", SupportedApps.All[0].Url);
    }

    // ---------------------------------------------------------------- changelog

    private const string Sample = """
        # Changelog

        ## 3.0.0 — 2026-12-29

        - **New shell:** tabs in one row.
        - **Edge curtain:** swipe out.

        ### По-русски

        - **Новая оболочка:** вкладки одним рядом.
        - **Шторка:** смахнуть за край.

        ## 2.22.0 — 2026-12-17

        - Old entry, both languages together.
        - Старая запись, оба языка вместе.
        """;

    [Fact]
    public void ChangelogParsesBothLanguages()
    {
        var en = Changelog.Parse(Sample, russian: false);
        Assert.Equal(2, en.Count);
        Assert.Equal("3.0.0", en[0].Version);
        Assert.Equal("2026-12-29", en[0].Date);
        Assert.Equal(2, en[0].Lines.Count);
        Assert.Contains("New shell", en[0].Lines[0]);
        var ru = Changelog.Parse(Sample, russian: true);
        Assert.Contains("Новая оболочка", ru[0].Lines[0]);
        // old entries without the separator come back whole
        Assert.Equal(2, ru[1].Lines.Count);
    }

    // ---------------------------------------------------------------- updater

    [Theory]
    [InlineData("v3.0.0", true)]
    [InlineData("3.0.0", true)]
    [InlineData("v3.0.0-linux", true)]
    [InlineData("v3.0.0-linux-x64", true)]
    [InlineData("v3.0.0-linux-amd64", true)]
    [InlineData("v3.0.0-win", false)]
    [InlineData("v3.0.0-beta", false)]
    [InlineData("v3.0", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TagParsing(string? tag, bool expected)
    {
        Assert.Equal(expected, Updater.TryParseTag(tag, out var v));
        if (expected) Assert.Equal(new Version(3, 0, 0), v);
    }

    [Theory]
    [InlineData("Lagoon-x86_64.AppImage", true)]
    [InlineData("lagoon_3.0.0_amd64.deb", true)]
    [InlineData("lagoon-linux-x64.zip", true)]
    [InlineData("LagoonSetup.exe", false)]
    [InlineData("lagoon-win-x64.zip", false)]
    [InlineData("something.zip", false)]
    [InlineData("lagoon.dmg", false)]
    [InlineData("other_amd64.deb", false)]
    public void LinuxAssets(string name, bool expected) =>
        Assert.Equal(expected, Updater.IsLinuxAsset(name));

    [Fact]
    public void DebInstallUpdatesThroughPackage()
    {
        var info = new Updater.UpdateInfo(new Version(3, 0, 0), "v3.0.0", "https://x/Lagoon-x86_64.AppImage",
            1, "abc", "https://x", "https://x/lagoon-linux.zip", 1, "abc",
            "https://x/lagoon_3.0.0_amd64.deb", 1, "abc");
        Assert.Equal(Updater.Route.DebPackage, Updater.ChooseRoute(info, false, true, debInstall: true));
        Assert.Equal(Updater.Route.ZipSwap, Updater.ChooseRoute(info, false, true, debInstall: false));
        Assert.Equal(Updater.Route.ReleasePage, Updater.ChooseRoute(info, true, true, debInstall: true));
    }

    // ---------------------------------------------------------------- portals / hotkeys

    [Fact]
    public void PortalResponseParsing()
    {
        var line = "/org/freedesktop/portal/desktop/request/1_42/lagoonshot1: org.freedesktop.portal.Request.Response (uint32 0, {'uri': <'file:///tmp/shot.png'>})";
        var parsed = Portals.ParseResponse(line);
        Assert.NotNull(parsed);
        Assert.Equal(0u, parsed!.Value.Code);
        Assert.Equal("lagoonshot1", parsed.Value.Token);
        Assert.Equal("file:///tmp/shot.png", Portals.ResultString(parsed.Value.Results, "uri"));
        Assert.Null(Portals.ParseResponse("some unrelated monitor line"));
    }

    [Theory]
    [InlineData(0x2, 0x48, "CTRL+h")]        // Ctrl+H
    [InlineData(0x1, 0x20, "ALT+space")]     // Alt+Space
    [InlineData(0x6, 0x44, "CTRL+SHIFT+d")]
    public void PortalTriggerNames(uint mods, uint vk, string expected) =>
        Assert.Equal(expected, GlobalHotkeys.Trigger(mods, vk));

    // ---------------------------------------------------------------- settings

    [Fact]
    public void CurtainDefaults()
    {
        var s = new Settings();
        Assert.True(s.CurtainEnabled);
        Assert.Equal("right", s.CurtainEdge);
        Assert.Equal("Ctrl+Alt+H", s.CurtainHotkey);
        Assert.False(s.CurtainHidden);
        Assert.True(s.SupportedAppsHint);
        Assert.True(s.AxelPausesLayout);
        Assert.True(s.SmartInputHint);
        Assert.DoesNotContain("games", s.Actions);
    }
}

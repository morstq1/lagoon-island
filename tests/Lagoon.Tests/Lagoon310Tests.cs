using System.IO;
using Lagoon.Services;
using Lagoon.Views;
using Xunit;

namespace Lagoon.Tests;

/// <summary>3.1.0: look presets, the four glass sliders, the script line, Axel Keys, widget size cycling.</summary>
public class LookPresetTests
{
    // 2026-12-29 is a Tuesday; 2027-01-02 is a Saturday
    private static DateTime Tue(int h, int m = 0) => new(2026, 12, 29, h, m, 0);
    private static DateTime Sat(int h, int m = 0) => new(2027, 1, 2, h, m, 0);

    [Fact]
    public void FullscreenIsAlwaysTheGameLook()
    {
        Assert.Equal(LookPresets.Game, LookPresets.AutoPick(Tue(12), fullscreen: true, sunset: null));
        Assert.Equal(LookPresets.Game, LookPresets.AutoPick(Sat(23), fullscreen: true, sunset: null));
    }

    [Fact]
    public void WeekdayDaytimeIsWork()
    {
        Assert.Equal(LookPresets.Work, LookPresets.AutoPick(Tue(9), false, null));
        Assert.Equal(LookPresets.Work, LookPresets.AutoPick(Tue(17, 59), false, null));
        Assert.Equal(LookPresets.Normal, LookPresets.AutoPick(Tue(8, 59), false, null));
        Assert.Equal(LookPresets.Normal, LookPresets.AutoPick(Tue(18), false, null));   // the gap before evening
        Assert.Equal(LookPresets.Normal, LookPresets.AutoPick(Sat(12), false, null));   // weekend is not work
    }

    [Fact]
    public void EveningFromNineteenOrSunset()
    {
        Assert.Equal(LookPresets.Evening, LookPresets.AutoPick(Tue(19), false, null));
        Assert.Equal(LookPresets.Evening, LookPresets.AutoPick(Sat(21), false, null));
        // a summer sunset at 21:00 starts the evening then, not at 19:00
        Assert.Equal(LookPresets.Normal, LookPresets.AutoPick(Sat(20), false, Sat(21)));
        Assert.Equal(LookPresets.Evening, LookPresets.AutoPick(Sat(21, 5), false, Sat(21)));
        // a winter sunset at 16:30 waits for the work hours to end on a weekday…
        Assert.Equal(LookPresets.Work, LookPresets.AutoPick(Tue(17), false, Tue(16, 30)));
        Assert.Equal(LookPresets.Evening, LookPresets.AutoPick(Tue(18, 5), false, Tue(16, 30)));
        // …but starts the evening at once on a weekend
        Assert.Equal(LookPresets.Evening, LookPresets.AutoPick(Sat(17), false, Sat(16, 30)));
        // a stale sunset (another day) is ignored
        Assert.Equal(LookPresets.Normal, LookPresets.AutoPick(Tue(18, 30), false, Tue(16, 30).AddDays(-1)));
    }

    [Fact]
    public void PresetsAreCompleteAndShapesMapToRoundness()
    {
        Assert.Equal(4, LookPresets.All.Length);
        foreach (var p in LookPresets.All)
        {
            Assert.False(string.IsNullOrEmpty(p.ThemeId));
            Assert.Contains(CharacterView.All, c => c.Id == p.Character);
            Assert.InRange(p.Density, 80, 130);
            Assert.InRange(p.ClockSize, 80, 130);
        }
        Assert.Equal(100, LookPresets.RoundnessOf("capsule"));
        Assert.Equal(65, LookPresets.RoundnessOf("soft"));
        Assert.Equal(25, LookPresets.RoundnessOf("strict"));
        Assert.Equal("capsule", LookPresets.ShapeOf(100));
        Assert.Equal("soft", LookPresets.ShapeOf(65));
        Assert.Equal("strict", LookPresets.ShapeOf(25));
    }

    [Fact]
    public void FortyCharacters()
    {
        var real = CharacterView.All.Where(c => c.Id != "none").ToArray();
        Assert.Equal(40, real.Length);
        Assert.Equal(real.Length, real.Select(c => c.Id).Distinct().Count());
        foreach (var id in new[] { "turtle", "whale", "snail", "rocket" })
            Assert.Contains(real, c => c.Id == id);
    }
}

public class GlassFourSlidersTests
{
    [Fact]
    public void LensAndDepthAreIndependent()
    {
        // depth widens the zone; lens strengthens the pull inside it
        Assert.True(GlassRim.Bend(40, 100, false) > GlassRim.Bend(40, 0, false));
        Assert.True(GlassRim.Push(10, 100) > GlassRim.Push(10, 0));
        Assert.True(GlassRim.Push(10, 0) > 0);   // even at zero a whisper of bend stays
        // the same pull from a narrow zone with a strong lens as from a wide gentle one
        double narrowHard = GlassRim.Push(GlassRim.Bend(40, 0, false), 100);
        double wideGentle = GlassRim.Push(GlassRim.Bend(40, 100, false), 0);
        Assert.True(narrowHard > wideGentle);
    }

    [Fact]
    public void MigrationKeepsTheOldPicture()
    {
        // at the old merged value the pull is the old 0.9 × band, so nothing jumps
        Assert.Equal(9, GlassRim.Push(10, 60), 6);
    }

    [Fact]
    public void OldSettingsMigrateWithoutReset()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "lagoon310-" + Guid.NewGuid().ToString("N")));
        string was = Settings.FilePath;
        try
        {
            Settings.FilePath = Path.Combine(dir.FullName, "settings.json");
            File.WriteAllText(Settings.FilePath,
                """{"GlassLensDepth": 80, "GlassRainbow": 33, "Character": "cat", "City": "Казань"}""");
            var s = Settings.Load();
            Assert.Equal(80, s.GlassLens);          // both new sliders take the old value
            Assert.Equal(80, s.GlassDepth);
            Assert.Equal(33, s.GlassRainbow);       // …and nothing else is reset
            Assert.Equal("cat", s.Character);
            Assert.Equal("Казань", s.City);
            // a file that already has the split keeps its own values
            File.WriteAllText(Settings.FilePath,
                """{"GlassLensDepth": 80, "GlassLens": 20, "GlassDepth": 90}""");
            s = Settings.Load();
            Assert.Equal(20, s.GlassLens);
            Assert.Equal(90, s.GlassDepth);
        }
        finally
        {
            Settings.FilePath = was;
            dir.Delete(recursive: true);
        }
    }
}

public class ScriptLineTests
{
    [Fact]
    public void FirstNonEmptyLineWins()
    {
        Assert.Equal("привет", ScriptLine.Parse("\n  \n  привет  \nвторая строка"));
        Assert.Equal("one", ScriptLine.Parse("one\r\ntwo"));
        Assert.Null(ScriptLine.Parse(""));
        Assert.Null(ScriptLine.Parse("  \n \n"));
        Assert.Null(ScriptLine.Parse(null));
    }

    [Fact]
    public void LongLinesAreCapped()
    {
        var line = ScriptLine.Parse(new string('а', 500));
        Assert.NotNull(line);
        Assert.True(line!.Length <= ScriptLine.MaxLength + 1);
        Assert.EndsWith("…", line);
    }

    [Fact]
    public void StartInfoByExtension()
    {
        var bat = ScriptLine.StartInfo(@"C:\scripts\hi there.bat");
        Assert.Equal("cmd.exe", bat.FileName);
        Assert.Contains("\"C:\\scripts\\hi there.bat\"", bat.Arguments);

        var ps1 = ScriptLine.StartInfo(@"C:\scripts\hi.ps1");
        Assert.Equal("powershell.exe", ps1.FileName);
        Assert.Contains("-File", ps1.Arguments);

        var py = ScriptLine.StartInfo(@"C:\scripts\hi.py");
        Assert.Equal("python.exe", py.FileName);

        var exe = ScriptLine.StartInfo(@"C:\scripts\hi.exe");
        Assert.Equal(@"C:\scripts\hi.exe", exe.FileName);

        foreach (var psi in new[] { bat, ps1, py, exe })
        {
            Assert.False(psi.UseShellExecute);
            Assert.True(psi.CreateNoWindow);
            Assert.True(psi.RedirectStandardOutput);
        }
    }

    [Fact]
    public void ScriptFilesAndIntervals()
    {
        Assert.True(ScriptLine.IsScriptFile("a.BAT"));
        Assert.True(ScriptLine.IsScriptFile("a.ps1"));
        Assert.True(ScriptLine.IsScriptFile("a.py"));
        Assert.False(ScriptLine.IsScriptFile("a.txt"));
        Assert.False(ScriptLine.IsScriptFile("a.dll"));
        Assert.Equal(5, ScriptLine.ClampInterval(1));
        Assert.Equal(3600, ScriptLine.ClampInterval(99999));
        Assert.Equal(30, ScriptLine.ClampInterval(30));
    }
}

public class AxelKeysTests
{
    [Theory]
    [InlineData(1, AxelEvent.Typo)]
    [InlineData(2, AxelEvent.Layout)]
    [InlineData(3, AxelEvent.Spaces)]
    [InlineData(4, AxelEvent.Other)]
    [InlineData(10, AxelEvent.On)]
    [InlineData(11, AxelEvent.Paused)]
    [InlineData(12, AxelEvent.Closing)]
    [InlineData(0, AxelEvent.Unknown)]
    [InlineData(99, AxelEvent.Unknown)]
    public void WParamMapping(long wParam, AxelEvent expected) =>
        Assert.Equal(expected, AxelKeys.Map(wParam));

    [Fact]
    public void CorrectionsAreCreditedWithoutText()
    {
        foreach (var e in new[] { AxelEvent.Typo, AxelEvent.Layout, AxelEvent.Spaces, AxelEvent.Other })
        {
            Assert.True(AxelKeys.IsCorrection(e));
            Assert.Contains("Axel Keys", AxelKeys.CorrectionLabel(e));
        }
        Assert.False(AxelKeys.IsCorrection(AxelEvent.On));
    }

    [Fact]
    public void StateFollowsSignals()
    {
        var t = new DateTime(2026, 12, 29, 14, 0, 0);
        var state = new AxelState();
        Assert.False(state.Known);
        Assert.False(state.Fixing);

        state.OnEvent(AxelEvent.On, t);
        Assert.True(state.Known);
        Assert.True(state.Fixing);

        state.OnEvent(AxelEvent.Paused, t.AddSeconds(5));
        Assert.True(state.Running);
        Assert.False(state.Fixing);          // paused: Lagoon fixes again

        state.OnEvent(AxelEvent.Typo, t.AddSeconds(9));
        Assert.True(state.Fixing);           // a correction proves it is on

        state.OnEvent(AxelEvent.Closing, t.AddSeconds(12));
        Assert.False(state.Running);
        Assert.False(state.Fixing);
    }

    [Fact]
    public void QuerySilenceMeansNotRunning()
    {
        var t = new DateTime(2026, 12, 29, 14, 0, 0);
        var state = new AxelState();
        state.OnEvent(AxelEvent.On, t);
        state.OnQuery(t.AddSeconds(30));
        Assert.False(state.OnQuerySilence(t.AddSeconds(30.5)));   // too early to judge
        Assert.True(state.Running);
        Assert.True(state.OnQuerySilence(t.AddSeconds(31.5)));    // a second of silence
        Assert.False(state.Running);

        // an answer after the query keeps it running
        state.OnQuery(t.AddSeconds(60));
        state.OnEvent(AxelEvent.On, t.AddSeconds(60.2));
        Assert.False(state.OnQuerySilence(t.AddSeconds(62)));
        Assert.True(state.Running);
    }

    [Fact]
    public void LinksAreTheAuthorsOwn()
    {
        Assert.Equal("https://github.com/axelsadovv/Axel-Keys/releases/latest/download/AxelKeysSetup.exe", AxelKeys.DownloadUrl);
        Assert.Equal("https://axelsadovv.github.io/axelkeys/", AxelKeys.SiteUrl);
        Assert.Equal("https://t.me/AxelTech9", AxelKeys.TelegramUrl);
        Assert.Equal("https://www.tiktok.com/@axelsadov", AxelKeys.TikTokUrl);
    }
}

public class WidgetCycleAndNotifyTests
{
    [Fact]
    public void SizeCycleWraps()
    {
        Assert.Equal('M', WidgetSizes.Next(WidgetSizes.All, 'S'));
        Assert.Equal('S', WidgetSizes.Next(WidgetSizes.All, 'X'));
        Assert.Equal('T', WidgetSizes.Next("MTLWX", 'M'));
        Assert.Equal('M', WidgetSizes.Next("MTLWX", 'X'));
        Assert.Equal('M', WidgetSizes.Next("MTLWX", 'S'));   // not offered: back to the first
        Assert.Equal('M', WidgetSizes.Next("", 'S'));
    }

    [Fact]
    public void HideTextShowsOnlyTheApp()
    {
        var (title, body) = NotificationRules.Display("Telegram", "Мама", "секретный текст", hideText: true);
        Assert.Equal("Telegram", title);
        Assert.DoesNotContain("Мама", body);
        Assert.DoesNotContain("секретный", body);

        (title, body) = NotificationRules.Display("Telegram", "Мама", "привет", hideText: false);
        Assert.Equal("Мама", title);
        Assert.Equal("привет", body);

        (title, body) = NotificationRules.Display("Discord", "", "", hideText: false);
        Assert.Equal("Discord", title);
        Assert.Equal("Discord", body);
    }
}

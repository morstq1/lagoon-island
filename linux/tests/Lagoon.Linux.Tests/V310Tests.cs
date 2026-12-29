using Lagoon.Services;
using Xunit;

namespace Lagoon.Linux.Tests;

// 3.1.0 pure logic: profile auto-switching, four-slider glass, script line,
// CLI parsing, brightness parsing.
public class V310Tests
{
    // ---------------------------------------------------------------- profiles auto

    [Theory]
    // 2026-12-29 is a Tuesday, 2026-12-26 a Saturday
    [InlineData("2026-12-29 10:00", false, "work")]
    [InlineData("2026-12-29 09:00", false, "work")]
    [InlineData("2026-12-29 17:59", false, "work")]
    [InlineData("2026-12-29 18:00", false, "normal")]
    [InlineData("2026-12-29 08:59", false, "normal")]
    [InlineData("2026-12-29 19:00", false, "evening")]
    [InlineData("2026-12-29 23:30", false, "evening")]
    [InlineData("2026-12-26 10:00", false, "normal")]   // Saturday daytime
    [InlineData("2026-12-26 20:00", false, "evening")]  // Saturday evening still evening
    [InlineData("2026-12-29 10:00", true, "game")]      // fullscreen beats work
    [InlineData("2026-12-29 21:00", true, "game")]      // fullscreen beats evening
    public void ProfileAuto(string when, bool fullscreen, string expected) =>
        Assert.Equal(expected, Profiles.AutoId(DateTime.Parse(when), fullscreen));

    [Fact]
    public void ProfilesAreComplete()
    {
        Assert.Equal(4, Profiles.All.Length);
        Assert.All(Profiles.All, p =>
        {
            Assert.False(string.IsNullOrEmpty(p.ThemeId));
            Assert.Contains(p.IslandShape, new[] { "capsule", "soft", "strict" });
            Assert.Contains(p.CoverShape, new[] { "rounded", "circle", "disc" });
        });
    }

    // ---------------------------------------------------------------- glass

    [Fact]
    public void GlassMigrationKeepsTheOldLook()
    {
        // lens == depth == old combined value reproduces the old bend exactly
        foreach (int old in new[] { 0, 25, 60, 100 })
            Assert.Equal(GlassRim.Bend(36, old, false), GlassRim.Bend(36, old, old, false));
    }

    [Fact]
    public void GlassLensAndDepthAreSeparate()
    {
        double weak = GlassRim.Bend(36, 20, 80, false);
        double strong = GlassRim.Bend(36, 90, 80, false);
        Assert.True(strong > weak, "more lens bends more at the same depth");
        double shallow = GlassRim.Bend(36, 80, 20, false);
        double deep = GlassRim.Bend(36, 80, 90, false);
        Assert.True(deep > shallow, "more depth reaches further at the same lens");
        Assert.Equal(0, GlassRim.Bend(36, 0, 90, false));   // lens off = no bend
        Assert.True(GlassRim.Bend(36, 80, 80, true) < GlassRim.Bend(36, 80, 80, false));
    }

    [Fact]
    public void SettingsDefaults310()
    {
        var s = new Settings();
        Assert.False(s.ProfileAuto);   // auto look off by default, parity with Windows
        Assert.Equal(-1, s.GlassLens);    // migrated on load from the old combined value
        Assert.Equal(-1, s.GlassDepth);
        Assert.Equal("rounded", s.CoverShape);
        Assert.Equal("capsule", s.IslandShape);
        Assert.False(s.HideMessageText);
        Assert.False(s.DesktopSnow);
        Assert.True(s.TimerSidePill);
        Assert.False(s.ScriptLineEnabled);
    }

    // ---------------------------------------------------------------- CLI

    [Theory]
    [InlineData("--toggle", "--toggle", "")]
    [InlineData("--timer 10", "--timer", "10")]
    [InlineData("--screenshot full", "--screenshot", "full")]
    [InlineData("--profile work", "--profile", "work")]
    [InlineData("--tab system", "--tab", "system")]
    [InlineData("--open", "--expand", "")]
    [InlineData("-h", "--help", "")]
    public void CliParse(string line, string name, string arg)
    {
        var cmd = Cli.TryParse(line.Split(' '));
        Assert.NotNull(cmd);
        Assert.Equal(name, cmd!.Name);
        Assert.Equal(arg, cmd.Arg);
    }

    [Theory]
    [InlineData("")]
    [InlineData("--snapshot x")]   // tool runs are not CLI commands
    [InlineData("--lang ru")]
    public void CliIgnoresNonCommands(string line) =>
        Assert.Null(Cli.TryParse(line.Length == 0 ? [] : line.Split(' ')));

    [Theory]
    [InlineData("10", 600)]
    [InlineData("90s", 90)]
    [InlineData("5m", 300)]
    [InlineData("1h", 3600)]
    [InlineData("1.5h", 5400)]
    public void CliTimerLengths(string arg, double seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), Cli.ParseTimer(arg));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("100h")]
    public void CliTimerRejects(string arg) => Assert.Null(Cli.ParseTimer(arg));

    // ---------------------------------------------------------------- script line

    [Fact]
    public void ScriptFirstLine()
    {
        Assert.Equal("привет", ScriptLine.FirstLine("\n\n  привет  \nвторая"));
        Assert.Equal("", ScriptLine.FirstLine("\n \n"));
        Assert.True(ScriptLine.FirstLine(new string('а', 300)).Length <= 120);
    }

    [Fact]
    public async Task ScriptRunsAndTimesOut()
    {
        var dir = Directory.CreateTempSubdirectory("lagoon310");
        try
        {
            var ok = Path.Combine(dir.FullName, "ok.sh");
            await File.WriteAllTextAsync(ok, "echo первая\necho вторая\n");
            Assert.Equal("первая", await ScriptLine.RunAsync(ok, 5));
            Assert.Contains(ok, ScriptLine.ScriptsIn(dir.FullName));

            var slow = Path.Combine(dir.FullName, "slow.sh");
            await File.WriteAllTextAsync(slow, "sleep 10\necho поздно\n");
            var line = await ScriptLine.RunAsync(slow, 1);
            Assert.Contains("не ответил", line);
        }
        finally { dir.Delete(recursive: true); }
    }

    // ---------------------------------------------------------------- brightness

    [Theory]
    [InlineData("intel_backlight,backlight,450,45%,1000", 45)]
    [InlineData("amdgpu_bl0,backlight,255,100%,255\n", 100)]
    [InlineData("garbage", null)]
    [InlineData("", null)]
    public void BrightnessCtlParse(string output, int? expected) =>
        Assert.Equal(expected, Brightness.ParseBrightnessCtl(output));
}

using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>Motion/glass package: motion choice, spring constants, glass rim maths, player pick.</summary>
public class MotionGlassTests
{
    [Theory]
    [InlineData("expressive", false, MotionKind.Expressive)]
    [InlineData("calm", true, MotionKind.Calm)]
    [InlineData("off", true, MotionKind.Off)]
    [InlineData("", true, MotionKind.Expressive)]    // older Bouncy switch decides
    [InlineData("", false, MotionKind.Calm)]
    [InlineData(null, true, MotionKind.Expressive)]
    [InlineData("junk", false, MotionKind.Calm)]
    public void MotionFromSettings(string? mode, bool bouncy, MotionKind want) =>
        Assert.Equal(want, MotionChoice.FromSettings(mode, bouncy));

    [Fact]
    public void WindowsReducedAndStaticIslandAlwaysWin()
    {
        Assert.Equal(MotionKind.Off, MotionChoice.Effective("expressive", true, windowsReduced: true, staticIsland: false));
        Assert.Equal(MotionKind.Off, MotionChoice.Effective("expressive", true, windowsReduced: false, staticIsland: true));
        Assert.Equal(MotionKind.Expressive, MotionChoice.Effective("expressive", true, false, false));
    }

    [Fact]
    public void ExpressiveSpringsOvershootCalmDoNot()
    {
        var (wk, wc, hk, hc) = MotionChoice.Springs(MotionKind.Expressive, grow: true, fast: false);
        Assert.True(wc < 2 * Math.Sqrt(wk));   // underdamped
        Assert.True(hc < 2 * Math.Sqrt(hk));
        Assert.True(wk > hk);                  // width lands first
        var (wk2, wc2, hk2, hc2) = MotionChoice.Springs(MotionKind.Calm, grow: true, fast: false);
        Assert.Equal(2 * Math.Sqrt(wk2), wc2, 6);
        Assert.Equal(2 * Math.Sqrt(hk2), hc2, 6);
    }

    [Fact]
    public void SpringSettlesTheSameAt60And144Hz()
    {
        double Run(double hz)
        {
            var (wk, wc, _, _) = MotionChoice.Springs(MotionKind.Expressive, grow: true, fast: false);
            var s = new Spring(200) { Stiffness = wk, Damping = wc, Target = 640 };
            for (int i = 0; i < hz * 2; i++) s.Step(1 / hz);
            return s.Value;
        }
        Assert.Equal(640, Run(60), 1);
        Assert.Equal(640, Run(144), 1);
    }

    [Fact]
    public void GlassSlidersChangeThePicture()
    {
        Assert.True(GlassRim.Bend(40, 100, false) > GlassRim.Bend(40, 0, false));
        Assert.True(GlassRim.RainbowSplit(100) > GlassRim.RainbowSplit(0));
        Assert.Equal(1, GlassRim.RainbowSplit(0), 6);
        Assert.True(GlassRim.BlurRadius(100, true, false, false) > GlassRim.BlurRadius(0, true, false, false));
    }

    [Fact]
    public void GlassSimplifiesOnBatteryAndSaver()
    {
        Assert.True(GlassRim.Bend(40, 60, onBattery: true) < GlassRim.Bend(40, 60, onBattery: false));
        Assert.True(GlassRim.BlurRadius(50, true, onBattery: true, saver: false)
                    < GlassRim.BlurRadius(50, true, onBattery: false, saver: false));
        Assert.Equal(0, GlassRim.BlurRadius(50, true, false, saver: true));
    }

    [Fact]
    public void FastMotionFringesRestDoesNot()
    {
        Assert.Equal(0, GlassRim.SpeedBoost(0), 6);
        Assert.True(GlassRim.SpeedBoost(2000) > 0.4);
        Assert.True(GlassRim.RainbowSplit(0, GlassRim.SpeedBoost(2000)) > 1);
    }

    [Fact]
    public void PlayerPickFollowsChoiceThenPlaying()
    {
        var sessions = new List<(string, bool)> { ("Spotify.exe", false), ("chrome", true) };
        Assert.Equal("chrome", PlayerPick.Choose(sessions, ""));
        Assert.Equal("Spotify.exe", PlayerPick.Choose(sessions, "Spotify.exe"));   // chosen wins over playing
        Assert.Equal("chrome", PlayerPick.Choose(sessions, "gone.exe"));          // chosen gone: playing one
        Assert.Null(PlayerPick.Choose([], "Spotify.exe"));
        Assert.Equal("chrome", PlayerPick.Next(sessions, "Spotify.exe"));
        Assert.Equal("Spotify.exe", PlayerPick.Next(sessions, "chrome"));
        Assert.Null(PlayerPick.Next([("Spotify.exe", true)], "Spotify.exe"));
    }

    [Fact]
    public void YandexClientIdDefaultsButNeverOverwritesTheUsers()
    {
        var s = new Settings();
        Assert.Equal(Settings.DefaultYandexClientId, s.EffectiveYandexClientId);
        s.YandexClientId = "  my-own-id  ";
        Assert.Equal("my-own-id", s.EffectiveYandexClientId);
        s.YandexClientId = "   ";
        Assert.Equal(Settings.DefaultYandexClientId, s.EffectiveYandexClientId);
    }
}

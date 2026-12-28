using System.Text.Json.Nodes;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Linux.Tests;

public class LinuxRegressionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lagoon-tests-" + Guid.NewGuid().ToString("N"));
    public LinuxRegressionTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void PrivateAtomicReplacementLeavesOnlyPrivateFile()
    {
        var path = Path.Combine(_dir, "settings.json");
        LinuxEnv.WritePrivate(path, "first");
        LinuxEnv.WritePrivate(path, "second");
        Assert.Equal("second", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_dir));
        if (OperatingSystem.IsLinux())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
    }

    [Fact]
    public void VaultRoundTripAndUnboundedKdfRejection()
    {
        var path = Path.Combine(_dir, "vault.json");
        var vault = new PasswordVault(path);
        Assert.True(vault.Create("test-only-password"));
        vault.Lock();
        Assert.True(vault.Unlock("test-only-password"));
        vault.Lock();
        var root = JsonNode.Parse(File.ReadAllText(path))!;
        root["Iterations"] = int.MaxValue;
        File.WriteAllText(path, root.ToJsonString());
        Assert.False(vault.Unlock("test-only-password"));
    }

    [Theory]
    [InlineData(11, 30, false)]
    [InlineData(12, 1, true)]
    [InlineData(1, 15, true)]
    [InlineData(1, 16, false)]
    public void NewYearBoundary(int month, int day, bool expected) =>
        Assert.Equal(expected, NewYear.InSeason(new DateTime(2026, month, day)));
}

public class Parity2206Tests
{
    [Theory]
    [InlineData("Telegram Desktop", "telegram")]
    [InlineData("ayugram", "telegram")]
    [InlineData("Kotatogram", "telegram")]
    [InlineData("64Gram", "telegram")]
    [InlineData("Discord", "discord")]
    [InlineData("Some Other App", "some other app")]
    public void NoticeKeyCanonicalisesTelegramFamily(string app, string expected) =>
        Assert.Equal(expected, MainWindow.NoticeKey(app));

    [Theory]
    [InlineData("Chat – (3)", 3)]
    [InlineData("(12) Discord | general", 12)]
    [InlineData("Telegram", 0)]
    [InlineData("Chat (muted)", 0)]
    public void UnreadInTitleReadsBracketCounter(string title, int expected) =>
        Assert.Equal(expected, MainWindow.UnreadInTitle(title));

    [Fact]
    public void DefaultsLeaveMicrophoneAndNotchAlone()
    {
        var s = new Settings();
        Assert.False(s.RecordMicrophone);   // recording must not open the mic by default
        Assert.False(s.NotchBlack);
        Assert.False(s.Docked);
    }
}

public class Parity2210Tests
{
    [Fact]
    public void IslandHeightNeverExceedsStrictBudget()
    {
        // 360-tall work area: 82% minus margin, no 320 minimum pushing past the budget
        Assert.Equal(360 * 0.82 - 8, IslandSizing.ExpandedHeight(900, 360, 1, 8), precision: 6);
        Assert.Equal(200, IslandSizing.ExpandedHeight(200, 360, 1, 8));
        Assert.Equal(500, IslandSizing.ExpandedHeight(500, 1040, 1, 8));
    }

    [Fact]
    public void LagoonFilesHasNoBakedInOrRetiredRelay()
    {
        Assert.Equal("", LagoonFiles.DefaultServerUrl);
        Assert.Empty(LagoonFiles.CandidateUrls([]));
        Assert.Empty(LagoonFiles.CandidateUrls(
            ["https://cio-refine-sentence-discovered.trycloudflare.com",
             "https://performs-relax-assign-constitute.trycloudflare.com"]));
        Assert.Equal(["https://relay.example.com"],
            LagoonFiles.CandidateUrls(["https://relay.example.com/"]));
        Assert.Empty(LagoonFiles.RememberServerUrl([], "https://performs-relax-assign-constitute.trycloudflare.com"));
    }

    [Fact]
    public void TabIconsAreVectorWithRightMeanings()
    {
        // System = chip (E950), Smart home = house+arcs (F08C), Home = plain house (E80F): all distinct.
        // (Geometry.Parse itself needs a running Avalonia platform, so the data table is checked here;
        // the Xvfb stand render checks the actual Path drawing.)
        string? G(string s) => Lagoon.Views.VectorGeometry.DataFor(s);
        Assert.NotEqual(G("\uE950"), G("\uF08C"));
        Assert.NotEqual(G("\uF08C"), G("\uE80F"));
        Assert.Contains("M9 9 H15 V15 H9", G("\uE950"));   // chip body
        Assert.Contains("Q18 2 21 5", G("\uF08C"));        // signal arc
        Assert.NotNull(G("\uE7FC"));   // gamepad geometry still exists for games, just not for System
        Assert.NotNull(G("\uE715"));   // mail
    }

    [Fact]
    public void TabIconsVisibleByDefault()
    {
        Assert.Equal("always", new Settings().TabIcons);
    }
}

public class Parity2213Tests
{
    [Fact]
    public void DropIsTheMessageSound()
    {
        Assert.Contains("drop", EventFx.Sounds);
        Assert.True(EventFx.IsBuiltInSound("drop"));
        Assert.Equal("drop", EventFx.For(null, IslandEvent.Notification).Sound);
        var wav = EventFx.SynthesizeWav("drop");
        Assert.NotNull(wav);
        // 0.12 s + 0.20 s of 16-bit mono at 22050 Hz, plus the 44-byte WAV header
        Assert.Equal(44 + (int)((0.12 + 0.20) * 22050) * 2, wav!.Length);
    }

    [Fact]
    public void MessagesArriveInTheIslandByDefault()
    {
        Assert.Equal("island", new Settings().NotifyDisplay);
    }
}

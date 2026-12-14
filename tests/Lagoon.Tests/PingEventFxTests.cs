using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class PingStatsTests
{
    [Fact]
    public void EmptyHistoryHasNoAverageAndNoLoss()
    {
        var (average, loss) = PingMonitor.Stats([]);
        Assert.Null(average);
        Assert.Equal(0, loss);
    }

    [Fact]
    public void AllLostIsNullAverageAndFullLoss()
    {
        var (average, loss) = PingMonitor.Stats([null, null, null]);
        Assert.Null(average);
        Assert.Equal(100, loss);
    }

    [Fact]
    public void AverageCountsOnlyAnsweredSamples()
    {
        var (average, loss) = PingMonitor.Stats([10.0, null, 20.0, null]);
        Assert.Equal(15.0, average);
        Assert.Equal(50, loss);
    }

    [Fact]
    public void NoLossWhenEverythingAnswers()
    {
        var (average, loss) = PingMonitor.Stats([5.0, 15.0]);
        Assert.Equal(10.0, average);
        Assert.Equal(0, loss);
    }

    [Theory]
    [InlineData(1, 3, 33)]
    [InlineData(2, 3, 67)]
    [InlineData(1, 6, 17)]
    public void LossPercentRoundsToWholeNumber(int lost, int total, int expected)
    {
        var history = Enumerable.Range(0, total)
            .Select(i => i < lost ? (double?)null : 10.0)
            .ToList();
        Assert.Equal(expected, PingMonitor.Stats(history).LossPercent);
    }

    [Fact]
    public void FreshMonitorIsEmptyAndHonestAboutMethod()
    {
        using var monitor = new PingMonitor();
        Assert.False(monitor.IsRunning);
        Assert.Empty(monitor.History);
        Assert.Null(monitor.Last);
        Assert.Null(monitor.Average);
        Assert.Equal(0, monitor.LossPercent);
        Assert.Equal("ICMP", monitor.Method);
    }

    [Fact]
    public void StartRejectsEmptyHost()
    {
        using var monitor = new PingMonitor();
        Assert.Throws<ArgumentException>(() => monitor.Start("  "));
        Assert.False(monitor.IsRunning);
    }

    [Fact]
    public void DefaultGatewayNeverThrows()
    {
        // null is a fine answer offline; a value must look like an IP
        var gateway = PingMonitor.DefaultGateway();
        Assert.True(gateway is null || System.Net.IPAddress.TryParse(gateway, out _));
    }
}

public class EventFxTests
{
    [Fact]
    public void DefaultsCoverEveryEventWithValidChoices()
    {
        var defaults = EventFx.Defaults();
        foreach (var e in Enum.GetValues<IslandEvent>())
        {
            Assert.True(defaults.TryGetValue(e.ToString(), out var choice), $"missing {e}");
            Assert.True(choice!.Enabled);
            Assert.Contains(choice.Sound, EventFx.Sounds);
            Assert.NotEqual("none", choice.Sound);
            Assert.Contains(choice.Animation, EventFx.Animations);
            Assert.NotEqual("none", choice.Animation);
        }
        Assert.Equal(Enum.GetValues<IslandEvent>().Length, defaults.Count);
    }

    [Fact]
    public void DefaultsAreFreshEachCall()
    {
        var first = EventFx.Defaults();
        first[nameof(IslandEvent.TimerDone)].Sound = "none";
        first[nameof(IslandEvent.TimerDone)].Enabled = false;
        var second = EventFx.Defaults();
        Assert.Equal("ding", second[nameof(IslandEvent.TimerDone)].Sound);
        Assert.True(second[nameof(IslandEvent.TimerDone)].Enabled);
    }

    [Fact]
    public void ForReturnsACopyTheUiCanMutateAndPutBack()
    {
        var stored = new EventFxChoice { Enabled = false, Sound = "pop", Animation = "shake" };
        var map = new Dictionary<string, EventFxChoice> { [nameof(IslandEvent.Notification)] = stored };
        var copy = EventFx.For(map, IslandEvent.Notification);
        Assert.NotSame(stored, copy);
        Assert.False(copy.Enabled);
        Assert.Equal("pop", copy.Sound);
        Assert.Equal("shake", copy.Animation);
        // mutating the copy leaves the map alone until the UI puts it back
        copy.Sound = "ding";
        copy.Enabled = true;
        Assert.Equal("pop", map[nameof(IslandEvent.Notification)].Sound);
        map[nameof(IslandEvent.Notification)] = copy;
        Assert.Equal("ding", EventFx.For(map, IslandEvent.Notification).Sound);
        Assert.True(EventFx.For(map, IslandEvent.Notification).Enabled);
    }

    [Fact]
    public void ForFallsBackToDefaultWhenKeyMissing()
    {
        var map = new Dictionary<string, EventFxChoice>();
        var choice = EventFx.For(map, IslandEvent.DownloadDone);
        var expected = EventFx.Defaults()[nameof(IslandEvent.DownloadDone)];
        Assert.Equal(expected.Sound, choice.Sound);
        Assert.Equal(expected.Animation, choice.Animation);
        Assert.True(choice.Enabled);
    }

    [Fact]
    public void ForFallsBackOnNullMapAndNullEntry()
    {
        Assert.Equal("chime", EventFx.For(null, IslandEvent.BatteryFull).Sound);
        var map = new Dictionary<string, EventFxChoice> { [nameof(IslandEvent.BatteryFull)] = null! };
        Assert.Equal("chime", EventFx.For(map, IslandEvent.BatteryFull).Sound);
    }

    [Theory]
    [InlineData("default")]
    [InlineData("chime")]
    [InlineData("pop")]
    [InlineData("ding")]
    [InlineData("soft")]
    public void BuiltInSoundsSynthesizeToRealWav(string sound)
    {
        var wav = EventFx.SynthesizeWav(sound);
        Assert.NotNull(wav);
        Assert.True(wav!.Length > 44, "WAV must carry samples, not just a header");
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
        // data chunk size in the header matches the actual payload
        Assert.Equal(wav.Length - 44, BitConverter.ToInt32(wav, 40));
        Assert.True(EventFx.IsBuiltInSound(sound));
    }

    [Theory]
    [InlineData("none")]
    [InlineData("bogus")]
    [InlineData("")]
    [InlineData(null)]
    public void UnknownSoundsSynthesizeToNothing(string? sound)
    {
        Assert.Null(EventFx.SynthesizeWav(sound));
        Assert.False(EventFx.IsBuiltInSound(sound));
    }

    [Fact]
    public void PlaySoundNeverThrowsOnSilentOrBrokenChoices()
    {
        // none of these may throw — and none makes a sound, so the test stays quiet
        EventFx.PlaySound(null);
        EventFx.PlaySound(new EventFxChoice { Enabled = false, Sound = "ding" });
        EventFx.PlaySound(new EventFxChoice { Sound = "none" });
        EventFx.PlaySound(new EventFxChoice { Sound = "" });
        EventFx.PlaySound(new EventFxChoice { Sound = @"C:\no\such\file.wav" });
        EventFx.PlaySound(new EventFxChoice { Sound = @"C:\no\such\file.mp3" });
    }
}

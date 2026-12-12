using System.IO;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>Yandex/VK web players, the alarm snooze and the sleep timer choices.</summary>
public class MusicNightTests
{
    [Fact]
    public void YandexAndVkAreSitesOnTheirOwnHosts()
    {
        foreach (var id in new[] { "yandex", "vk" })
        {
            var p = MusicPlayers.ById(id);
            Assert.Equal(id, p.Id);
            Assert.True(p.IsSite);
            Assert.True(SafeShell.IsOnHost(p.Home, MusicPlayers.Hosts), p.Home);
            Assert.True(SafeShell.IsOnHost(p.Playlists, MusicPlayers.Hosts), p.Playlists);
            Assert.True(SafeShell.IsOnHost(MusicPlayers.AddressFor(p, "Кино Кукушка"), MusicPlayers.Hosts));
        }
        Assert.Equal("https://music.yandex.ru/search?text=%D0%9A%D0%B8%D0%BD%D0%BE",
            MusicPlayers.AddressFor(MusicPlayers.ById("yandex"), "Кино"));
    }

    [Fact]
    public void SnoozeRingsAgainInNineMinutes()
    {
        var now = new DateTime(2026, 12, 13, 7, 0, 0);
        var a = new Alarm { Time = new TimeSpan(7, 0, 0), Days = 0 };
        Assert.True(AlarmService.IsDue(a, now));
        AlarmService.Rang(a, now);
        Assert.False(a.Enabled);                       // one-time alarm is done…
        AlarmService.Snooze(a, now);                   // …but snooze still brings it back
        Assert.False(AlarmService.IsDue(a, now.AddMinutes(8)));
        Assert.True(AlarmService.IsDue(a, now.AddMinutes(9)));
        Assert.Equal(now.AddMinutes(9), AlarmService.Next(a, now));
        AlarmService.Rang(a, now.AddMinutes(9));
        Assert.False(AlarmService.IsDue(a, now.AddMinutes(18)));
    }

    private static WeatherData Weather(WeatherQuarter[] quarters, WeatherHour[] hours, double precipNow = 0) =>
        new("Москва", 0, 0, 0, true, 50, 750, 1, 0, DateTime.Today.AddHours(8), DateTime.Today.AddHours(16),
            1, -1, 0, precipNow, 0, 0, []) { Minutely = quarters, Hourly = hours };

    [Fact]
    public void RainWarningFromQuarters()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0);
        var starts = RainWarning.For(Weather(
            [new(now, 0), new(now.AddMinutes(15), 0), new(now.AddMinutes(30), 0.4)], []), now);
        Assert.Equal(RainWarning.Kind.StartsIn, starts!.Kind);
        Assert.Equal(30, starts.Minutes);

        var raining = RainWarning.For(Weather(
            [new(now, 0.5), new(now.AddMinutes(15), 0.5), new(now.AddMinutes(30), 0)], []), now);
        Assert.Equal(RainWarning.Kind.RainingUntil, raining!.Kind);
        Assert.Equal(30, raining.Minutes);

        var chance = RainWarning.For(Weather([],
            [new(now.AddHours(2), 5, 0, 80, 1, 0, 61, true)]), now);
        Assert.Equal(RainWarning.Kind.Chance, chance!.Kind);

        Assert.Null(RainWarning.For(Weather([new(now, 0)], []), now));
    }

    [Fact]
    public void DiskScanFindsOnlyBigFiles()
    {
        var dir = Directory.CreateTempSubdirectory("lagoon-disk").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "big.bin"), new byte[2048]);
            File.WriteAllBytes(Path.Combine(dir, "small.bin"), new byte[10]);
            var found = DiskScan.Biggest([dir], 1024);
            Assert.Single(found);
            Assert.Equal("big.bin", Path.GetFileName(found[0].Path));
            Assert.Equal("2 КБ", DiskScan.SizeText(2048));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void NetworkGroupingAndSpeed()
    {
        var programs = NetworkMonitor.Group([1, 1, 2, 3], pid => pid == 3 ? null : "app" + pid);
        Assert.Equal([new NetworkMonitor.ProgramUse("app1", 2), new NetworkMonitor.ProgramUse("app2", 1)], programs);
        var (down, up) = NetworkMonitor.Speed(new(1000, 500), new(3000, 900), 2);
        Assert.Equal(1000, down);
        Assert.Equal(200, up);
    }

    [Fact]
    public void YtDlpHashIsReadFromTheSumsFile()
    {
        var hash = new string('a', 64);
        Assert.Equal(hash, YtDlp.ExpectedHash($"{hash}  yt-dlp.exe\n{new string('b', 64)}  yt-dlp_linux\n"));
        Assert.Null(YtDlp.ExpectedHash("nothing here"));
        Assert.True(YtDlp.IsLink("https://www.youtube.com/watch?v=x"));
        Assert.False(YtDlp.IsLink("file:///C:/video.mp4"));
    }

    [Fact]
    public void SleepTimerCyclesAndWrapsToOff()
    {
        Assert.Equal(15, SleepTimer.Next(0));
        Assert.Equal(30, SleepTimer.Next(15));
        Assert.Equal(90, SleepTimer.Next(60));
        Assert.Equal(0, SleepTimer.Next(90));
        Assert.Equal(0, SleepTimer.MinutesLeft(DateTime.Now, DateTime.Now.AddMinutes(5)));
    }
}

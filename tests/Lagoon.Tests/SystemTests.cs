using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class SystemHistoryTests
{
    [Fact]
    public void SeriesKeepsTheLastValuesOldestFirst()
    {
        var s = new Series(3);
        Assert.Empty(s.ToArray());
        Assert.Equal(0, s.Last);
        s.Add(1); s.Add(2);
        Assert.Equal([1.0, 2.0], s.ToArray());
        s.Add(3); s.Add(4); s.Add(5);
        Assert.Equal([3.0, 4.0, 5.0], s.ToArray());
        Assert.Equal(5, s.Last);
        Assert.Equal(3, s.Count);
    }
}

public class OverheatTests
{
    private static readonly DateTime T = new(2026, 11, 19, 12, 0, 0);

    [Fact]
    public void WarnsOnlyAfterHalfAMinuteOfHeat()
    {
        var w = new OverheatWatch();
        Assert.False(w.Update(92, T));
        Assert.False(w.Update(93, T.AddSeconds(20)));
        Assert.False(w.Warning);
        Assert.True(w.Update(91, T.AddSeconds(31)));   // starts: told once
        Assert.True(w.Warning);
        Assert.False(w.Update(95, T.AddSeconds(40)));  // still on, not told again
        Assert.True(w.Warning);
    }

    [Fact]
    public void AShortPeakIsNoWarning()
    {
        var w = new OverheatWatch();
        w.Update(94, T);
        w.Update(80, T.AddSeconds(10));               // cooled down: the half minute starts over
        Assert.False(w.Update(94, T.AddSeconds(35)));
        Assert.False(w.Warning);
    }

    [Fact]
    public void ClearsBelowEightyFiveOnly()
    {
        var w = new OverheatWatch();
        w.Update(92, T); w.Update(92, T.AddSeconds(31));
        w.Update(88, T.AddSeconds(40));
        Assert.True(w.Warning);                        // 88°: between the lines, stays (no blinking)
        w.Update(84, T.AddSeconds(50));
        Assert.False(w.Warning);
    }

    [Fact]
    public void NoSensorNoWarning()
    {
        var w = new OverheatWatch();
        w.Update(95, T); w.Update(95, T.AddSeconds(40));
        Assert.True(w.Warning);
        w.Update(null, T.AddSeconds(41));
        Assert.False(w.Warning);
    }
}

public class CpuTopTests
{
    private static Dictionary<int, (string, TimeSpan)> Snap(params (int Pid, string Name, double Sec)[] p) =>
        p.ToDictionary(x => x.Pid, x => (x.Name, TimeSpan.FromSeconds(x.Sec)));

    [Fact]
    public void SharesOfAllCoresPerProgramName()
    {
        var before = Snap((1, "chrome", 10), (2, "chrome", 5), (3, "game", 100), (4, "idle-ish", 1));
        var after = Snap((1, "chrome", 11), (2, "chrome", 6), (3, "game", 104), (4, "idle-ish", 1));
        // 2 s on 4 cores = 8 core-seconds: game 4 → 50%, chrome 1+1 → 25%
        var top = CpuTop.Top(before, after, 2, 4, 5);
        Assert.Equal("game", top[0].Name); Assert.Equal(50, top[0].Percent, 6);
        Assert.Equal("chrome", top[1].Name); Assert.Equal(25, top[1].Percent, 6);
        Assert.Equal(2, top.Count);   // nothing used: not listed
    }

    [Fact]
    public void NewProcessesAndReusedIdsAreSkipped()
    {
        var before = Snap((1, "old", 5));
        var after = Snap((1, "new-with-old-id", 50), (2, "fresh", 3));
        Assert.Empty(CpuTop.Top(before, after, 2, 4, 5));
    }

    [Fact]
    public void LimitsAndGuards()
    {
        var before = Snap((1, "a", 0), (2, "b", 0), (3, "c", 0));
        var after = Snap((1, "a", 3), (2, "b", 2), (3, "c", 1));
        Assert.Equal(["a", "b"], CpuTop.Top(before, after, 1, 8, 2).Select(e => e.Name));
        Assert.Empty(CpuTop.Top(before, after, 0, 8, 2));
        Assert.Equal(100, CpuTop.Top(before, Snap((1, "a", 100)), 1, 1, 1)[0].Percent);   // capped
    }
}

public class DriverRestartAndMicGateTests
{
    [Fact]
    public void GraphicsDriverKeysAreWinCtrlShiftBDownThenUp()
    {
        var keys = WindowsFix.GraphicsDriverKeys();
        Assert.Equal(8, keys.Length);
        // modifiers down first: Win, Ctrl, Shift, then B
        Assert.Equal(new ushort[] { 0x5B, 0x11, 0x10, 0x42 }, keys.Take(4).Select(k => k.Vk).ToArray());
        Assert.All(keys.Take(4), k => Assert.False(k.Up));
        // releases in reverse: B, Shift, Ctrl, Win
        Assert.Equal(new ushort[] { 0x42, 0x10, 0x11, 0x5B }, keys.Skip(4).Select(k => k.Vk).ToArray());
        Assert.All(keys.Skip(4), k => Assert.True(k.Up));
        Assert.True(keys[0].Extended && keys[7].Extended);   // Win is an extended key
    }

    [Fact]
    public void MicrophoneIsNotProbedInPeace()
    {
        // opt-in off (the default): never, even if the registry names Discord mid-call
        Assert.False(MainWindow.DiscordProbeWanted(detectOptIn: false, inCall: false, micUsers: ["Discord"]));
        Assert.False(MainWindow.DiscordProbeWanted(detectOptIn: false, inCall: true, micUsers: ["Discord"]));
        // opted in but nobody uses the microphone: capture devices are never enumerated
        Assert.False(MainWindow.DiscordProbeWanted(detectOptIn: true, inCall: false, micUsers: []));
        // someone else uses the microphone: no reason to probe for Discord
        Assert.False(MainWindow.DiscordProbeWanted(detectOptIn: true, inCall: false, micUsers: ["Zoom"]));
        // the registry names Discord itself: confirm the live stream
        Assert.True(MainWindow.DiscordProbeWanted(detectOptIn: true, inCall: false, micUsers: ["Discord"]));
        // a running call is watched so its end is noticed
        Assert.True(MainWindow.DiscordProbeWanted(detectOptIn: true, inCall: true, micUsers: []));
    }

    [Fact]
    public void TelegramTitleCounterIsRead()
    {
        // Telegram Desktop writes the unread count into its window title; with its own
        // popups (the default) this is the only signal Windows gives the island
        Assert.Equal(3, MainWindow.UnreadInTitle("(3) Telegram"));
        Assert.Equal(12, MainWindow.UnreadInTitle("Saved Messages – (12)"));
        Assert.Equal(0, MainWindow.UnreadInTitle("Telegram"));
    }

    [Fact]
    public void ToastAndTitlePathsDedupToOneMessenger()
    {
        // the same Telegram message seen as a Windows toast and as a title counter
        // must claim one notice, whichever path arrives first; forks are Telegram too
        Assert.Equal("telegram", MainWindow.NoticeKey("Telegram Desktop"));
        Assert.Equal("telegram", MainWindow.NoticeKey("Telegram"));
        Assert.Equal("telegram", MainWindow.NoticeKey("AyuGram"));
        Assert.Equal("discord", MainWindow.NoticeKey("Discord"));
    }

    [Fact]
    public void DiscordCallDetectionIsOptInByDefault()
    {
        // a fresh settings object (and an old file without the new key) must not probe:
        // the legacy ShowDiscordCall=true must not resurrect microphone access
        var settings = new Lagoon.Services.Settings();
        Assert.False(settings.DetectDiscordCall);
    }
}

public class AudioOutputTests
{
    private static AudioOutput.Device Dev(string id, string name, bool isDefault = false) => new(id, name, isDefault);

    [Fact]
    public void NormalizeDropsNamelessAndDuplicates()
    {
        var list = AudioOutput.Normalize(
        [
            Dev("a", "  Speakers (Realtek)  ", isDefault: true),
            Dev("A", "Speakers again"),          // same endpoint, listed twice
            Dev("", "No id"),
            Dev("b", "   "),
            Dev("c", "Headphones (USB)"),
        ]);
        Assert.Equal(["a", "c"], list.Select(d => d.Id));
        Assert.Equal("Speakers (Realtek)", list[0].Name);   // trimmed
        Assert.True(list[0].IsDefault);
    }

    [Fact]
    public void PickByKindFindsHeadphonesAndSpeakersByName()
    {
        var devices = new[]
        {
            Dev("1", "Динамики (Realtek(R) Audio)", isDefault: true),
            Dev("2", "Наушники (Logitech G435)"),
            Dev("3", "DELL U2723QE (NVIDIA High Definition Audio)"),
        };
        Assert.Equal("2", AudioOutput.PickByKind(devices, AudioOutput.Kind.Headphones)?.Id);
        Assert.Equal("1", AudioOutput.PickByKind(devices, AudioOutput.Kind.Speakers)?.Id);
    }

    [Fact]
    public void PickByKindPrefersSwitchingOverStaying()
    {
        // already on one pair of headphones, another pair exists: «наушники» means switch to it
        var devices = new[]
        {
            Dev("1", "Headphones (USB)", isDefault: true),
            Dev("2", "AirPods Pro"),
            Dev("3", "Speakers"),
        };
        Assert.Equal("2", AudioOutput.PickByKind(devices, AudioOutput.Kind.Headphones)?.Id);
        // the only match already is the default: returned, so the caller can say «already selected»
        Assert.Equal("3", AudioOutput.PickByKind(
            [Dev("3", "Speakers", isDefault: true), Dev("1", "Headphones")],
            AudioOutput.Kind.Speakers)?.Id);
    }

    [Fact]
    public void PickByKindNoMatchIsNull()
    {
        var devices = new[] { Dev("1", "DELL U2723QE (NVIDIA High Definition Audio)", isDefault: true) };
        Assert.Null(AudioOutput.PickByKind(devices, AudioOutput.Kind.Headphones));
        Assert.Null(AudioOutput.PickByKind(devices, AudioOutput.Kind.Speakers));
        Assert.Null(AudioOutput.PickByKind([], AudioOutput.Kind.Headphones));
    }
}

public class ThermalSensorTests
{
    [Fact]
    public void KelvinBecomesCelsiusOnlyWhenPlausible()
    {
        Assert.Equal(61, ThermalZone.KelvinToCelsius(334.15)!.Value, 6);
        Assert.Null(ThermalZone.KelvinToCelsius(0));          // no zone
        Assert.Null(ThermalZone.KelvinToCelsius(273.15));     // the 0 °C placeholder
        Assert.Null(ThermalZone.KelvinToCelsius(40));         // celsius-looking stub, not kelvin
        Assert.Null(ThermalZone.KelvinToCelsius(500));        // nonsense
    }

    [Fact]
    public void HottestPlausibleZoneWins()
    {
        Assert.Equal(72, ThermalZone.Hottest([0, 313.15, 345.15, 273.15])!.Value, 6);
        Assert.Null(ThermalZone.Hottest([0, 273.15]));
        Assert.Null(ThermalZone.Hottest([]));
    }

    [Fact]
    public void GpuFanZeroIsNotAReading()
    {
        // a stopped 0-RPM fan and a missing fan sensor look the same: neither is shown as «0»
        Assert.Null(GpuSensor.PlausibleFan(0));
        Assert.Equal(1200, GpuSensor.PlausibleFan(1200));
        Assert.Null(GpuSensor.PlausibleFan(99999));
    }

    [Fact]
    public void GpuTemperatureTenthsAreValidated()
    {
        Assert.Equal(61.5, GpuSensor.PlausibleTemperature(615)!.Value, 6);
        Assert.Null(GpuSensor.PlausibleTemperature(0));
        Assert.Null(GpuSensor.PlausibleTemperature(2000));   // 200 °C: not a reading
    }
}

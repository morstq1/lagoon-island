using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>Quick reminders, translate direction, screen time, speed test maths, phone sync names.</summary>
public class QuickReminderTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 15, 0, 0);   // a Saturday afternoon

    [Theory]
    [InlineData("через 20 минут позвонить", 20, "позвонить")]
    [InlineData("через 1 час обед", 60, "обед")]
    [InlineData("позвонить через 2 часа", 120, "позвонить")]
    [InlineData("напомни через 30 секунд выключить духовку", 0.5, "выключить духовку")]
    [InlineData("через полчаса созвон", 30, "созвон")]
    [InlineData("через час выйти", 60, "выйти")]
    [InlineData("через 1 день оплатить счёт", 1440, "оплатить счёт")]
    public void RelativeLinesParse(string line, double minutes, string title)
    {
        var parsed = QuickReminder.Parse(line, Now);
        Assert.NotNull(parsed);
        Assert.Equal(Now.AddMinutes(minutes), parsed!.When);
        Assert.Equal(title, parsed.Title);
    }

    [Theory]
    [InlineData("в 18:30 созвон", 12, 18, 30, "созвон")]
    [InlineData("созвон в 18:30", 12, 18, 30, "созвон")]
    [InlineData("завтра в 9:00 к врачу", 13, 9, 0, "к врачу")]
    [InlineData("послезавтра в 10:15 рейс", 14, 10, 15, "рейс")]
    [InlineData("в 9:00 подъём", 13, 9, 0, "подъём")]          // already past today: tomorrow
    [InlineData("напомни в 16:00 позвонить маме", 12, 16, 0, "позвонить маме")]
    public void ClockLinesParse(string line, int day, int hour, int minute, string title)
    {
        var parsed = QuickReminder.Parse(line, Now);
        Assert.NotNull(parsed);
        Assert.Equal(new DateTime(2026, 12, day, hour, minute, 0), parsed!.When);
        Assert.Equal(title, parsed.Title);
    }

    [Theory]
    [InlineData("")]
    [InlineData("позвонить маме")]            // no time at all
    [InlineData("через 20 минут")]            // a time but nothing to remind about
    [InlineData("в 25:00 созвон")]            // not a real time
    [InlineData("купить 2 билета")]           // a stray number is not a time
    public void LinesWithoutATimeOrTitleDoNotParse(string line) =>
        Assert.Null(QuickReminder.Parse(line, Now));
}

public class TranslateDirectionTests
{
    [Theory]
    [InlineData("Привет, как дела?", "ru", "en")]
    [InlineData("Hello, how are you?", "en", "ru")]
    [InlineData("Съешь ещё этих мягких французских булок", "ru", "en")]
    [InlineData("The quick brown fox jumps over the lazy dog", "en", "ru")]
    [InlineData("привет hello", "ru", "en")]   // more Cyrillic than Latin
    public void DirectionFollowsTheText(string text, string from, string to) =>
        Assert.Equal((from, to), TranslateDirection.Detect(text));

    [Theory]
    [InlineData("")]
    [InlineData("12345 !!!")]
    [InlineData(null)]
    public void NoLettersNoDirection(string? text) => Assert.Null(TranslateDirection.Detect(text));

    [Fact]
    public void TheNewHotkeysHaveDefaults()
    {
        var s = new Settings();
        Assert.Equal("Ctrl+Alt+L", s.TranslateHotkey);
        Assert.Equal("Ctrl+Alt+P", s.PinHotkey);
        Assert.Contains("translate", s.Actions);
        Assert.Contains("pin", s.Actions);
    }
}

public class ScreenTimeTests
{
    private static readonly DateTime Today = new(2026, 12, 12);

    [Fact]
    public void TimeAddsUpPerAppPerDay()
    {
        var data = new ScreenTimeData();
        data.Add(Today, "Chrome", 600);
        data.Add(Today, "Chrome", 300);
        data.Add(Today, "Code", 1200);
        data.Add(Today.AddDays(-1), "Chrome", 3600);

        var today = data.Top(Today, Today);
        Assert.Equal(("Code", 1200L), today[0]);
        Assert.Equal(("Chrome", 900L), today[1]);
        Assert.Equal(2100, data.Total(Today, Today));

        var week = data.Top(Today.AddDays(-6), Today);
        Assert.Equal(("Chrome", 4500L), week[0]);
        Assert.Equal(5700, data.Total(Today.AddDays(-6), Today));
    }

    [Fact]
    public void OldDaysArePruned()
    {
        var data = new ScreenTimeData();
        data.Add(Today.AddDays(-40), "Chrome", 60);
        data.Add(Today.AddDays(-29), "Chrome", 60);
        data.Add(Today, "Chrome", 60);
        data.Prune(Today, keepDays: 30);
        Assert.Equal(2, data.Days.Count);
        Assert.False(data.Days.ContainsKey(ScreenTimeData.DayKey(Today.AddDays(-40))));
    }

    [Theory]
    [InlineData(30, "30 сек")]
    [InlineData(45 * 60, "45 мин")]
    [InlineData(2 * 3600, "2 ч")]
    [InlineData(2 * 3600 + 15 * 60, "2 ч 15 мин")]
    public void DurationsReadNaturally(long seconds, string shown) =>
        Assert.Equal(shown, ScreenTimeData.Format(seconds));
}

public class SpeedTestTests
{
    [Fact]
    public void MegabitsPerSecond()
    {
        Assert.Equal(80, SpeedTest.Mbps(10_000_000, 1), precision: 6);
        Assert.Equal(8, SpeedTest.Mbps(10_000_000, 10), precision: 6);
        Assert.Equal(0, SpeedTest.Mbps(10_000_000, 0));
    }

    [Fact]
    public void PingIsTheMedian()
    {
        Assert.Equal(12, SpeedTest.Median([30, 10, 12]));
        Assert.Equal(11, SpeedTest.Median([10, 12]));
        Assert.Equal(0, SpeedTest.Median([]));
    }

    [Theory]
    [InlineData(87.4, "87 Мбит/с")]
    [InlineData(9.64, "9,6 Мбит/с")]
    [InlineData(0.64, "640 Кбит/с")]
    [InlineData(1240, "1,2 Гбит/с")]
    public void SpeedsReadNaturally(double mbps, string shown) =>
        Assert.Equal(shown, SpeedTest.Format(mbps));
}

public class PhoneSyncTests
{
    [Theory]
    [InlineData("lagoon-note-20261212-150000.txt", PhoneSync.Kind.Note)]
    [InlineData("lagoon-note.txt", PhoneSync.Kind.Note)]
    [InlineData("lagoon-clip-20261212-150000.txt", PhoneSync.Kind.Clip)]
    [InlineData("Lagoon-Note.TXT", PhoneSync.Kind.Note)]
    [InlineData("photo.jpg", PhoneSync.Kind.None)]
    [InlineData("notes.txt", PhoneSync.Kind.None)]
    [InlineData("", PhoneSync.Kind.None)]
    [InlineData(null, PhoneSync.Kind.None)]
    public void ReceivedFilesAreClassifiedByName(string? name, PhoneSync.Kind kind) =>
        Assert.Equal(kind, PhoneSync.Classify(name));

    [Fact]
    public void SentNamesClassifyBack()
    {
        var at = new DateTime(2026, 12, 12, 15, 0, 0);
        Assert.Equal(PhoneSync.Kind.Note, PhoneSync.Classify(PhoneSync.NoteFileName(at)));
        Assert.Equal(PhoneSync.Kind.Clip, PhoneSync.Classify(PhoneSync.ClipFileName(at)));
    }
}

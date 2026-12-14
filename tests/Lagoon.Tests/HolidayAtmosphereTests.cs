using System.IO;
using System.Text.Json;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>The atmosphere package's pure logic: New Year season, morning/evening cards, notification rules.</summary>
public class HolidayAtmosphereTests
{
    // ------------------------------------------------------------------ New Year

    [Theory]
    [InlineData(2026, 12, 1, true)]
    [InlineData(2026, 12, 31, true)]
    [InlineData(2027, 1, 1, true)]
    [InlineData(2027, 1, 15, true)]
    [InlineData(2027, 1, 16, false)]
    [InlineData(2026, 11, 30, false)]
    [InlineData(2026, 6, 15, false)]
    public void The_season_runs_from_1_December_to_15_January(int y, int m, int d, bool expected) =>
        Assert.Equal(expected, NewYear.InSeason(new DateTime(y, m, d)));

    [Fact]
    public void The_mode_switch_beats_the_season()
    {
        var june = new DateTime(2026, 6, 15);
        var december = new DateTime(2026, 12, 20);
        Assert.False(NewYear.Effective("auto", june));
        Assert.True(NewYear.Effective("auto", december));
        Assert.True(NewYear.Effective("on", june));
        Assert.False(NewYear.Effective("off", december));
        Assert.True(NewYear.Effective("nonsense", december));   // unknown = auto
        Assert.False(NewYear.Effective(null, june));
    }

    [Fact]
    public void Fireworks_are_due_only_in_the_first_minutes_of_1_January_once_a_year()
    {
        Assert.True(NewYear.FireworksDue(new DateTime(2027, 1, 1, 0, 0, 30), 2026));
        Assert.True(NewYear.FireworksDue(new DateTime(2027, 1, 1, 0, 4, 59), 0));
        Assert.False(NewYear.FireworksDue(new DateTime(2027, 1, 1, 0, 5, 0), 2026));   // slept through it
        Assert.False(NewYear.FireworksDue(new DateTime(2027, 1, 1, 9, 0, 0), 2026));   // not at breakfast
        Assert.False(NewYear.FireworksDue(new DateTime(2026, 12, 31, 23, 59, 59), 2025));
        Assert.False(NewYear.FireworksDue(new DateTime(2027, 1, 1, 0, 1, 0), 2027));   // already fired
    }

    [Theory]
    [InlineData(2026, 12, 31, 1)]
    [InlineData(2026, 12, 30, 2)]
    [InlineData(2027, 1, 1, 0)]
    [InlineData(2026, 12, 15, 17)]
    [InlineData(2026, 6, 15, 200)]
    public void Days_to_the_new_year(int y, int m, int d, int expected) =>
        Assert.Equal(expected, NewYear.DaysToNewYear(new DateTime(y, m, d)));

    [Fact]
    public void Ornament_slots_are_cleaned_to_real_unique_ones()
    {
        Assert.Equal([0, 3, 17], NewYear.CleanOrnaments([17, -1, 3, 3, 18, 0, 99]));
        Assert.Empty(NewYear.CleanOrnaments(null));
        Assert.All(NewYear.DefaultOrnaments(), s => Assert.InRange(s, 0, NewYear.OrnamentSlots - 1));
    }

    // ------------------------------------------------------------------ morning / evening

    private static DayCard Due(int hour, bool morning = true, bool evening = true, string morningOn = "", string eveningOn = "") =>
        DayRhythm.Due(new DateTime(2026, 12, 15, hour, 30, 0), morning, evening, morningOn, eveningOn);

    [Fact]
    public void The_morning_card_is_due_in_the_morning_once()
    {
        Assert.Equal(DayCard.Morning, Due(5));
        Assert.Equal(DayCard.Morning, Due(8));
        Assert.Equal(DayCard.Morning, Due(11));
        Assert.Equal(DayCard.None, Due(4));    // the middle of the night is not morning
        Assert.Equal(DayCard.None, Due(12));   // first opened at lunch: no stale morning card
        Assert.Equal(DayCard.None, Due(8, morningOn: "2026-12-15"));   // already shown today
        Assert.Equal(DayCard.Morning, Due(8, morningOn: "2026-12-14")); // yesterday does not count
        Assert.Equal(DayCard.None, Due(8, morning: false));
    }

    [Fact]
    public void The_evening_card_is_due_in_the_evening_once()
    {
        Assert.Equal(DayCard.Evening, Due(18));
        Assert.Equal(DayCard.Evening, Due(23));
        Assert.Equal(DayCard.None, Due(17));
        Assert.Equal(DayCard.None, Due(20, eveningOn: "2026-12-15"));
        Assert.Equal(DayCard.None, Due(20, evening: false));
    }

    [Fact]
    public void Never_both_cards_at_once_and_none_in_the_afternoon()
    {
        Assert.Equal(DayCard.None, Due(15));
        // first appearance in the evening: the evening card, not a late morning one
        Assert.Equal(DayCard.Evening, Due(19));
    }

    // ------------------------------------------------------------------ notification rules

    [Theory]
    [InlineData(23, true)]
    [InlineData(0, true)]
    [InlineData(7, true)]
    [InlineData(8, false)]
    [InlineData(12, false)]
    [InlineData(22, false)]
    public void Quiet_hours_wrap_past_midnight(int hour, bool expected) =>
        Assert.Equal(expected, NotificationRules.InQuietHours(new DateTime(2026, 12, 15, hour, 0, 0), 23, 8));

    [Fact]
    public void Quiet_hours_inside_one_day_and_the_empty_window()
    {
        var noon = new DateTime(2026, 12, 15, 12, 0, 0);
        Assert.True(NotificationRules.InQuietHours(noon, 9, 17));
        Assert.False(NotificationRules.InQuietHours(noon, 13, 17));
        Assert.False(NotificationRules.InQuietHours(noon, 12, 12));   // equal hours: no window
        Assert.True(NotificationRules.InQuietHours(new DateTime(2026, 12, 15, 23, 30, 0), 23, 24));
    }

    [Fact]
    public void A_muted_app_matches_by_display_name_and_by_process_name()
    {
        string[] muted = ["Telegram Desktop", "Discord"];
        Assert.True(NotificationRules.IsMuted("Telegram Desktop", muted));
        Assert.True(NotificationRules.IsMuted("Telegram", muted));        // the blinking-button path
        Assert.True(NotificationRules.IsMuted("discord", muted));
        Assert.False(NotificationRules.IsMuted("WhatsApp", muted));
        Assert.False(NotificationRules.IsMuted("", muted));
        Assert.False(NotificationRules.IsMuted("Telegram", []));
        Assert.False(NotificationRules.IsMuted("Telegram", null));
    }

    [Fact]
    public void Muted_beats_quiet_and_quiet_beats_show()
    {
        var night = new DateTime(2026, 12, 15, 23, 30, 0);
        var day = new DateTime(2026, 12, 15, 12, 0, 0);
        string[] muted = ["Discord"];
        Assert.Equal(NotifyVerdict.Muted, NotificationRules.Decide("Discord", night, true, 23, 8, muted));
        Assert.Equal(NotifyVerdict.Muted, NotificationRules.Decide("Discord", day, false, 23, 8, muted));
        Assert.Equal(NotifyVerdict.Quiet, NotificationRules.Decide("Telegram", night, true, 23, 8, muted));
        Assert.Equal(NotifyVerdict.Show, NotificationRules.Decide("Telegram", night, false, 23, 8, muted));
        Assert.Equal(NotifyVerdict.Show, NotificationRules.Decide("Telegram", day, true, 23, 8, muted));
    }

    [Fact]
    public void App_colours_are_the_brand_colour_or_stable_from_the_name()
    {
        Assert.Equal("#2AABEE", NotificationRules.AppColorHex("Telegram Desktop"));
        Assert.Equal("#5865F2", NotificationRules.AppColorHex("Discord"));
        Assert.Equal("#25D366", NotificationRules.AppColorHex("WhatsApp"));
        var a = NotificationRules.AppColorHex("Some Obscure App");
        Assert.Equal(a, NotificationRules.AppColorHex("Some Obscure App"));   // stable
        Assert.Matches("^#[0-9A-F]{6}$", a);
        Assert.Matches("^#[0-9A-F]{6}$", NotificationRules.AppColorHex(""));
        Assert.Matches("^#[0-9A-F]{6}$", NotificationRules.AppColorHex(null));
    }

    // ------------------------------------------------------------------ languages

    [Fact]
    public void All_six_language_tables_have_the_same_keys()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Assets", "lang", "en.json")))
            dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var tables = new[] { "en", "uk", "es", "de", "pt", "zh" }
            .Select(code => JsonSerializer.Deserialize<Dictionary<string, string>>(
                File.ReadAllText(Path.Combine(dir!, "Assets", "lang", code + ".json")))!).ToList();
        var keys = tables[0].Keys.ToHashSet();
        Assert.All(tables, t => Assert.Equal(keys, t.Keys.ToHashSet()));
        // the atmosphere strings are in every table
        foreach (var key in new[] { "Новогодний режим", "Ёлка", "Доброе утро", "Итог дня", "Тихие часы для уведомлений" })
            Assert.Contains(key, keys);
    }
}

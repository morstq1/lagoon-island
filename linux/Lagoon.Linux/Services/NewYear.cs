namespace Lagoon.Services;

/// <summary>
/// The New Year mode's calendar (pure, unit-tested): when the garland season runs, when the
/// midnight fireworks are due, and how many days are left to 1 January (the tree widget).
/// The season follows the Santa hat's end (see <see cref="HolidayHat"/>: to 15 January) but
/// starts with December, when people decorate.
/// </summary>
public static class NewYear
{
    /// <summary>1 December … 15 January.</summary>
    public static bool InSeason(DateTime date) =>
        date.Month == 12 || (date.Month == 1 && date.Day <= 15);

    /// <summary>The setting ("auto" / "on" / "off"; anything else is auto) against the date.</summary>
    public static bool Effective(string? mode, DateTime date) => mode switch
    {
        "on" => true,
        "off" => false,
        _ => InSeason(date),
    };

    /// <summary>
    /// The fireworks of 1 January at midnight are due: the first minutes of the year, once a
    /// year. A computer that slept through midnight does not get them at breakfast.
    /// </summary>
    public static bool FireworksDue(DateTime now, int lastFiredYear) =>
        now.Month == 1 && now.Day == 1 && now.Hour == 0 && now.Minute < 5 && lastFiredYear != now.Year;

    /// <summary>Days to 1 January: 0 on the day itself, 1 on 31 December.</summary>
    public static int DaysToNewYear(DateTime date)
    {
        var jan1 = new DateTime(date.Month == 1 && date.Day == 1 ? date.Year : date.Year + 1, 1, 1);
        return (jan1 - date.Date).Days;
    }

    /// <summary>The first days of January: the tree says "happy New Year" instead of counting to the next one.</summary>
    public static bool JustCelebrated(DateTime date) => date.Month == 1 && date.Day <= 15;

    /// <summary>The tree widget's ornament slots, and which of them a fresh tree wears.</summary>
    public const int OrnamentSlots = 18;

    public static int[] DefaultOrnaments() => [0, 2, 4, 6, 8, 10, 12, 14, 16];

    /// <summary>Only real slots, each once, in order — whatever an old or hand-edited settings file holds.</summary>
    public static List<int> CleanOrnaments(IEnumerable<int>? slots) =>
        (slots ?? []).Where(s => s is >= 0 and < OrnamentSlots).Distinct().OrderBy(s => s).ToList();
}

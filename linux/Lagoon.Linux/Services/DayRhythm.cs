namespace Lagoon.Services;

/// <summary>Which card of the day is due, if any.</summary>
public enum DayCard { None, Morning, Evening }

/// <summary>
/// Morning / evening cards (pure, unit-tested): the plan of the day at the first appearance
/// in the morning, the day's summary in the evening — each at most once a day, never stale
/// (a computer first opened at lunch gets no morning card), never both at once.
/// </summary>
public static class DayRhythm
{
    public const int MorningFromHour = 5;
    public const int MorningToHour = 12;    // exclusive: before noon
    public const int EveningFromHour = 18;

    /// <param name="morningShownOn">The day ("yyyy-MM-dd") the morning card was last shown, "" = never.</param>
    /// <param name="eveningShownOn">The same for the evening card.</param>
    public static DayCard Due(DateTime now, bool morningOn, bool eveningOn, string? morningShownOn, string? eveningShownOn)
    {
        string today = now.ToString("yyyy-MM-dd");
        if (morningOn && now.Hour is >= MorningFromHour and < MorningToHour && morningShownOn != today)
            return DayCard.Morning;
        if (eveningOn && now.Hour >= EveningFromHour && eveningShownOn != today)
            return DayCard.Evening;
        return DayCard.None;
    }
}

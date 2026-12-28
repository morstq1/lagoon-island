namespace Lagoon.Services;

/// <summary>The festive accessory the character wears today (drawn in code over any character).</summary>
public enum HatKind { None, Santa, Witch, Heart, Flower, BunnyEars, SunCap, Party }

/// <summary>Which hat, if any, belongs to a date (pure, unit-tested).</summary>
public static class HolidayHat
{
    public static HatKind For(DateTime date)
    {
        var d = date.Date;
        // New Year season: mid-December to mid-January
        if ((d.Month == 12 && d.Day >= 15) || (d.Month == 1 && d.Day <= 15)) return HatKind.Santa;
        if (d.Month == 10 && d.Day >= 25) return HatKind.Witch;                    // Halloween week
        if (d.Month == 2 && d.Day is >= 13 and <= 15) return HatKind.Heart;        // Valentine's
        if (d.Month == 3 && d.Day is >= 7 and <= 9) return HatKind.Flower;         // 8 March
        if (d.Month == 9 && d.Day == 1) return HatKind.Party;                      // Knowledge Day
        if (d.Month == 5 && d.Day == 1) return HatKind.Flower;                     // May Day
        if (d.Month is >= 6 and <= 8) return HatKind.SunCap;                       // summer cap
        var easter = OrthodoxEaster(d.Year);
        if (d >= easter.AddDays(-2) && d <= easter.AddDays(1)) return HatKind.BunnyEars;
        return HatKind.None;
    }

    /// <summary>Orthodox Easter Sunday (Meeus computus, Julian result shifted to Gregorian).</summary>
    public static DateTime OrthodoxEaster(int year)
    {
        int a = year % 4, b = year % 7, c = year % 19;
        int d = (19 * c + 15) % 30;
        int e = (2 * a + 4 * b - d + 34) % 7;
        int month = (d + e + 114) / 31;          // 3 = March, 4 = April (Julian)
        int day = (d + e + 114) % 31 + 1;
        return new DateTime(year, month, day).AddDays(13);   // Julian → Gregorian in 1900–2099
    }
}

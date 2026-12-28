using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// One-line reminders in plain Russian: «через 20 минут позвонить»,
/// «позвонить через 1 час», «в 18:30 созвон», «завтра в 9:00 к врачу»,
/// «напомни через полчаса выключить духовку». Pure parsing: the caller gives
/// the current time, gets back when to ring and what about. The reminder
/// itself lives in Settings.Reminders and rings through the calendar check,
/// exactly like the ones made on the Calendar page.
/// </summary>
public static partial class QuickReminder
{
    public sealed record Parsed(DateTime When, string Title);

    [GeneratedRegex(@"^(?:напомни(?:ть)?(?:\s+мне)?|remind(?:\s+me)?)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex Prefix();

    // «через 20 минут», «через 1 час», «через 2 дня», «через 30 секунд»
    [GeneratedRegex(@"через\s+(\d+)\s*(секунд\w*|сек|минут\w*|мин|час\w*|ч|дн\w*|день|недел\w*)", RegexOptions.IgnoreCase)]
    private static partial Regex Relative();

    // «через полчаса», «через час», «через минуту»
    [GeneratedRegex(@"через\s+(полчаса|час|минуту|день)\b", RegexOptions.IgnoreCase)]
    private static partial Regex RelativeWord();

    // «в 18:30», «в 18.30», «в 18» (hour only, but only with «в» so a stray
    // number in the title is never taken for a time)
    [GeneratedRegex(@"\bв\s+(\d{1,2})(?:[:.](\d{2}))?\b", RegexOptions.IgnoreCase)]
    private static partial Regex AtTime();

    [GeneratedRegex(@"\b(послезавтра|завтра|сегодня)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DayWord();

    /// <summary>Parse one line, or null when there is no time or nothing to remind about.</summary>
    public static Parsed? Parse(string? line, DateTime now)
    {
        var s = (line ?? "").Trim();
        if (s.Length == 0) return null;
        s = Prefix().Replace(s, "", 1).Trim();
        if (s.Length == 0) return null;

        DateTime? when = null;
        var rest = s;

        var rel = Relative().Match(rest);
        if (rel.Success)
        {
            int n = int.Parse(rel.Groups[1].Value);
            if (n <= 0) return null;
            var unit = rel.Groups[2].Value.ToLowerInvariant();
            var span = unit.StartsWith("сек") ? TimeSpan.FromSeconds(n)
                : unit.StartsWith("мин") ? TimeSpan.FromMinutes(n)
                : unit.StartsWith("час") || unit == "ч" ? TimeSpan.FromHours(n)
                : unit.StartsWith("недел") ? TimeSpan.FromDays(7.0 * n)
                : TimeSpan.FromDays(n);   // дн… / день
            if (span > TimeSpan.FromDays(366)) return null;
            when = now + span;
            rest = Cut(rest, rel);
        }
        else if (RelativeWord().Match(rest) is { Success: true } word)
        {
            when = now + word.Groups[1].Value.ToLowerInvariant() switch
            {
                "полчаса" => TimeSpan.FromMinutes(30),
                "час" => TimeSpan.FromHours(1),
                "минуту" => TimeSpan.FromMinutes(1),
                _ => TimeSpan.FromDays(1),
            };
            rest = Cut(rest, word);
        }
        else
        {
            var at = AtTime().Match(rest);
            if (!at.Success) return null;
            int h = int.Parse(at.Groups[1].Value);
            int m = at.Groups[2].Success ? int.Parse(at.Groups[2].Value) : 0;
            if (h > 23 || m > 59) return null;
            rest = Cut(rest, at);

            var day = now.Date;
            bool named = false;
            if (DayWord().Match(rest) is { Success: true } dw)
            {
                named = true;
                day = dw.Groups[1].Value.ToLowerInvariant() switch
                {
                    "завтра" => day.AddDays(1),
                    "послезавтра" => day.AddDays(2),
                    _ => day,
                };
                rest = Cut(rest, dw);
            }
            when = day.AddHours(h).AddMinutes(m);
            // «в 9:00» said in the evening means tomorrow morning, not the past;
            // a named day («сегодня в 9:00») is taken as said
            if (!named && when <= now) when = when.Value.AddDays(1);
        }

        var title = Regex.Replace(rest, @"\s{2,}", " ").Trim(' ', ',', '.', ';', ':', '-', '—');
        if (title.Length == 0) return null;
        return new Parsed(when!.Value, title);
    }

    private static string Cut(string s, Match m) => s.Remove(m.Index, m.Length);
}

/// <summary>
/// Which way a piece of text should be translated: Russian text goes to
/// English, English (or anything mostly Latin) goes to Russian. The island's
/// selection translator uses this; the text tools keep the language from the
/// settings, as before.
/// </summary>
public static class TranslateDirection
{
    /// <summary>("ru","en") or ("en","ru"); null when there are no letters to judge by.</summary>
    public static (string From, string To)? Detect(string? text)
    {
        int cyrillic = 0, latin = 0;
        foreach (var c in text ?? "")
        {
            if (c is >= 'А' and <= 'я' or 'Ё' or 'ё') cyrillic++;
            else if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z') latin++;
        }
        if (cyrillic == 0 && latin == 0) return null;
        return cyrillic >= latin ? ("ru", "en") : ("en", "ru");
    }
}

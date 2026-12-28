namespace Lagoon.Services;

/// <summary>
/// Settings search, pure ranking: an index of section names and the labels inside
/// them, matched case-insensitively with ё folded to е. A hit knows its section, so
/// picking it just opens that section — no fake deep links into individual rows.
/// </summary>
public static class SettingsSearch
{
    public sealed record Entry(string Section, int SectionIndex, string Label);

    /// <summary>Fold case and ё so «тема», «ТЁМА» and «тёма» all find the same rows.</summary>
    internal static string Normalize(string? text) =>
        (text ?? "").Trim().ToLowerInvariant().Replace('ё', 'е');

    /// <summary>
    /// Rank entries for a query: exact section name first, then label prefixes, then
    /// word prefixes, then plain substring. One row per (section, label), best first.
    /// </summary>
    internal static IReadOnlyList<Entry> Rank(IEnumerable<Entry> entries, string query, int limit = 8)
    {
        string q = Normalize(query);
        if (q.Length == 0) return [];
        var scored = new List<(int Score, int Order, Entry Entry)>();
        int order = 0;
        var seen = new HashSet<string>();
        foreach (var e in entries)
        {
            order++;
            string label = Normalize(e.Label), section = Normalize(e.Section);
            if (label.Length == 0 || !seen.Add(e.SectionIndex + "|" + label)) continue;
            int score =
                section == q && label == section ? 0 :
                label.StartsWith(q) ? 1 :
                label.Split(' ', '·', '—', '-', '(', ')').Any(w => w.StartsWith(q)) ? 2 :
                label.Contains(q) ? 3 :
                section.Contains(q) ? 4 : -1;
            if (score >= 0) scored.Add((score, order, e));
        }
        return scored.OrderBy(s => s.Score).ThenBy(s => s.Order)
                     .Take(Math.Max(1, limit)).Select(s => s.Entry).ToList();
    }
}

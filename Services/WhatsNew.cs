using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// The «What's new» page data: the changelog embedded in the app (CHANGELOG.md is
/// compiled in as Lagoon.CHANGELOG.md), parsed into releases. Pure parsing, so the
/// page shows exactly what shipped in this build — nothing fetched, nothing invented.
/// </summary>
public static partial class WhatsNew
{
    public sealed record Release(string Version, string Date, IReadOnlyList<string> Items);

    public const string ChannelUrl = "https://t.me/Lagoon1sland";
    public const string SupportUrl = "https://t.me/lagoonhelp_bot";

    [GeneratedRegex(@"^##\s+(\d+\.\d+\.\d+)\s*(?:—|-)?\s*(\d{4}-\d{2}-\d{2})?\s*$")]
    private static partial Regex Heading();

    /// <summary>
    /// Parse the changelog: «## X.Y.Z — YYYY-MM-DD» headings, «- » bullets under them.
    /// Bold markers are stripped for display; wrapped bullet lines are joined.
    /// </summary>
    internal static IReadOnlyList<Release> Parse(string markdown)
    {
        var releases = new List<Release>();
        string? version = null, date = "";
        var items = new List<string>();
        void Flush()
        {
            if (version != null) releases.Add(new Release(version, date ?? "", items.ToList()));
            items.Clear();
        }
        foreach (var raw in (markdown ?? "").Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            var m = Heading().Match(line.Trim());
            if (m.Success)
            {
                Flush();
                version = m.Groups[1].Value;
                date = m.Groups[2].Value;
                continue;
            }
            if (version == null) continue;
            string trimmed = line.Trim();
            if (trimmed.StartsWith("- "))
                items.Add(Clean(trimmed[2..]));
            else if (trimmed.Length > 0 && items.Count > 0 && !trimmed.StartsWith('#'))
                items[^1] = items[^1] + " " + Clean(trimmed);   // a wrapped bullet
        }
        Flush();
        return releases;
    }

    private static string Clean(string text) =>
        text.Replace("**", "").Replace("`", "").Trim();

    /// <summary>The embedded changelog of this build, newest release first.</summary>
    public static IReadOnlyList<Release> Embedded()
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Lagoon.CHANGELOG.md");
            if (s == null) return [];
            using var reader = new StreamReader(s);
            return Parse(reader.ReadToEnd());
        }
        catch (Exception ex)
        {
            Log.Write("what's new: " + ex.GetType().Name);
            return [];
        }
    }

    /// <summary>Items of one version in the reader's language: the changelog carries an
    /// English block and a Russian block per release, told apart by script.</summary>
    internal static IReadOnlyList<string> ItemsFor(Release release, bool russian)
    {
        static bool LooksRussian(string s)
        {
            int cyr = s.Count(c => c is >= 'а' and <= 'я' or >= 'А' and <= 'Я' or 'ё' or 'Ё');
            int lat = s.Count(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');
            return cyr > lat;
        }
        var picked = release.Items.Where(s => LooksRussian(s) == russian).ToList();
        return picked.Count > 0 && picked.Count < release.Items.Count ? picked : release.Items;
    }
}

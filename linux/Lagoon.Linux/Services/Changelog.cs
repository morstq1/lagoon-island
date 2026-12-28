using System.IO;
using System.Reflection;

namespace Lagoon.Services;

/// <summary>
/// The shipped CHANGELOG.md, parsed for the "What's new" page and card.
/// Format: "## 3.0.0 — date", English "- " bullets, then "### По-русски" and
/// the Russian bullets. Older entries interleave the two languages without
/// the separator; those are returned whole rather than guessed at.
/// </summary>
public static class Changelog
{
    public sealed record Release(string Version, string Date, List<string> Lines);

    public static string Text()
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Lagoon.CHANGELOG.md");
            if (s == null) return "";
            using var r = new StreamReader(s);
            return r.ReadToEnd();
        }
        catch (Exception ex)
        {
            Log.Write("changelog: " + ex.Message);
            return "";
        }
    }

    public static List<Release> All(bool russian) => Parse(Text(), russian);

    /// <summary>Every release in the text, newest first, in the reader's language.</summary>
    internal static List<Release> Parse(string text, bool russian)
    {
        var releases = new List<Release>();
        var lines = text.Replace("\r", "").Split('\n');
        string? version = null, date = "";
        var english = new List<string>();
        var russianLines = new List<string>();
        bool inRussian = false, hasRussian = false;

        void Flush()
        {
            if (version == null) return;
            var chosen = russian && hasRussian ? russianLines : english;
            releases.Add(new Release(version, date ?? "", chosen));
        }

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Flush();
                var head = line[3..].Trim();
                var parts = head.Split('—', 2);
                version = parts[0].Trim();
                date = parts.Length > 1 ? parts[1].Trim() : "";
                english = [];
                russianLines = [];
                inRussian = false;
                hasRussian = false;
                continue;
            }
            if (version == null) continue;
            if (line.StartsWith("### По-русски", StringComparison.Ordinal))
            {
                inRussian = true;
                hasRussian = true;
                continue;
            }
            if (!line.StartsWith("- ", StringComparison.Ordinal)) continue;
            var item = line[2..].Replace("**", "").Replace("`", "").Trim();
            if (item.Length == 0) continue;
            (inRussian ? russianLines : english).Add(item);
        }
        Flush();
        return releases;
    }

    /// <summary>One release's lines (empty when the version is not in the log).</summary>
    internal static List<string> ForVersion(string text, string version, bool russian) =>
        Parse(text, russian).FirstOrDefault(r => r.Version == version)?.Lines ?? [];
}

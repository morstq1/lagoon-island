namespace Lagoon.Services;

/// <summary>
/// The sound output devices (speakers, headphones, a monitor…) and switching the default
/// between them in one click, through PipeWire/PulseAudio: <c>pactl</c> first
/// (<c>list sinks</c> / <c>get-default-sink</c> / <c>set-default-sink</c>), <c>wpctl</c>
/// (<c>status</c> / <c>set-default</c>) when pactl is not installed.
///
/// Sinks only, ever: sources are not enumerated here at all (the microphone is not this
/// feature's business). Switching also moves the streams that are already playing to the
/// new sink, so music that is on moves with the click, and the result is verified by
/// reading the default back — a refusal is reported honestly instead of pretending.
///
/// Call from a background thread: pactl/wpctl must not stutter the island.
/// </summary>
public static class AudioOutput
{
    public sealed record Device(string Id, string Name, bool IsDefault);

    public enum Kind { Headphones, Speakers }

    /// <summary>Why the list is empty, when it is a missing tool rather than no devices ("" = fine).</summary>
    public static string ToolHint => LinuxEnv.Has("pactl") || LinuxEnv.Has("wpctl")
        ? ""
        : L.T("Не нашёл pactl и wpctl — поставьте pulseaudio-utils или wireplumber, чтобы переключать вывод звука.");

    /// <summary>Active output devices, the current default marked. Empty when none / no tool.</summary>
    public static List<Device> List()
    {
        try
        {
            if (LinuxEnv.Has("pactl"))
            {
                var sinks = LinuxEnv.Run("pactl", ["list", "sinks"], 4000);
                if (!sinks.Ok) return [];
                var def = LinuxEnv.Run("pactl", ["get-default-sink"], 3000);
                return Normalize(ParsePactlSinks(sinks.Out, def.Ok ? def.Out.Trim() : ""));
            }
            if (LinuxEnv.Has("wpctl"))
            {
                var status = LinuxEnv.Run("wpctl", ["status"], 4000);
                return status.Ok ? Normalize(ParseWpctlStatus(status.Out)) : [];
            }
        }
        catch (Exception ex) { Log.Write("audio output: list: " + ex.GetType().Name + ": " + ex.Message); }
        return [];
    }

    /// <summary>
    /// Pure: parse <c>pactl list sinks</c>. Monitor sources never appear here (they are
    /// sources), but a sink whose name ends in ".monitor" would be one — dropped anyway.
    /// The friendly name is the sink's Description; the id is its Name.
    /// </summary>
    public static List<Device> ParsePactlSinks(string text, string defaultName)
    {
        var found = new List<Device>();
        string name = "", description = "";
        void Flush()
        {
            if (name.Length > 0 && !name.EndsWith(".monitor", StringComparison.OrdinalIgnoreCase))
                found.Add(new Device(name, description.Length > 0 ? description : name,
                    name.Equals(defaultName, StringComparison.Ordinal)));
            name = ""; description = "";
        }
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("Sink #", StringComparison.Ordinal)) { Flush(); continue; }
            if (line.StartsWith("Name:", StringComparison.Ordinal)) name = line[5..].Trim();
            else if (line.StartsWith("Description:", StringComparison.Ordinal)) description = line[12..].Trim();
        }
        Flush();
        return found;
    }

    /// <summary>
    /// Pure: parse the Sinks section of <c>wpctl status</c>:
    /// <c> │  *   52. Built-in Audio Analog Stereo [vol: 0.50]</c> — the star is the default.
    /// The id is the PipeWire node id wpctl set-default takes.
    /// </summary>
    public static List<Device> ParseWpctlStatus(string text)
    {
        var found = new List<Device>();
        bool inSinks = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim().TrimStart('│', '├', '└', '─', ' ');
            if (line.StartsWith("Sinks:", StringComparison.Ordinal)) { inSinks = true; continue; }
            if (!inSinks) continue;
            if (line.Length == 0 || line.EndsWith(':')) break;   // the next section (Sources:, …)
            bool isDefault = line.StartsWith('*');
            var rest = line.TrimStart('*', ' ');
            int dot = rest.IndexOf('.');
            if (dot <= 0 || !int.TryParse(rest[..dot].Trim(), out int id)) continue;
            var name = rest[(dot + 1)..].Trim();
            int bracket = name.IndexOf(" [", StringComparison.Ordinal);
            if (bracket > 0) name = name[..bracket].Trim();
            if (name.Length > 0) found.Add(new Device(id.ToString(), name, isDefault));
        }
        return found;
    }

    /// <summary>Pure: drop nameless/id-less rows and duplicates (the same endpoint can be listed twice).</summary>
    public static List<Device> Normalize(IEnumerable<Device> devices)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<Device>();
        foreach (var d in devices)
        {
            if (string.IsNullOrWhiteSpace(d.Id) || string.IsNullOrWhiteSpace(d.Name)) continue;
            if (!seen.Add(d.Id)) continue;
            result.Add(d with { Name = d.Name.Trim() });
        }
        return result;
    }

    private static readonly string[] HeadphoneWords =
        ["headphone", "headset", "earbud", "earphone", "airpods", "buds", "наушник", "гарнитур", "вкладыш"];
    private static readonly string[] SpeakerWords =
        ["speaker", "колонк", "динамик", "акустик"];

    /// <summary>
    /// Pure: the device a typed «наушники» / «колонки» means, by its name. A matching
    /// device that is not the current default wins (the user asked to switch); if the only match
    /// already is the default, that one is returned so the caller can say so. Null = no match.
    /// </summary>
    public static Device? PickByKind(IReadOnlyList<Device> devices, Kind kind)
    {
        var words = kind == Kind.Headphones ? HeadphoneWords : SpeakerWords;
        var matches = devices.Where(d => words.Any(w => d.Name.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        return matches.FirstOrDefault(d => !d.IsDefault) ?? matches.FirstOrDefault();
    }

    /// <summary>
    /// Make <paramref name="deviceId"/> the default output and move the streams that are
    /// already playing onto it. Verified by reading the default back.
    /// </summary>
    public static (bool Ok, string Error) SetDefault(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return (false, "empty device id");
        try
        {
            if (LinuxEnv.Has("pactl"))
            {
                var set = LinuxEnv.Run("pactl", ["set-default-sink", deviceId], 4000);
                if (!set.Ok) return (false, FirstLine(set.Err + "\n" + set.Out, "pactl set-default-sink failed"));
                // streams already playing keep their old sink unless moved one by one
                var inputs = LinuxEnv.Run("pactl", ["list", "short", "sink-inputs"], 4000);
                if (inputs.Ok)
                    foreach (var id in ParseShortIds(inputs.Out))
                        LinuxEnv.Run("pactl", ["move-sink-input", id, deviceId], 3000);
                var def = LinuxEnv.Run("pactl", ["get-default-sink"], 3000);
                if (def.Ok && def.Out.Trim().Equals(deviceId, StringComparison.Ordinal)) return (true, "");
                return (false, "default did not change");
            }
            if (LinuxEnv.Has("wpctl"))
            {
                var set = LinuxEnv.Run("wpctl", ["set-default", deviceId], 4000);
                if (!set.Ok) return (false, FirstLine(set.Err + "\n" + set.Out, "wpctl set-default failed"));
                var status = LinuxEnv.Run("wpctl", ["status"], 4000);
                if (status.Ok && ParseWpctlStatus(status.Out).Any(d => d.Id == deviceId && d.IsDefault))
                    return (true, "");
                return (false, "default did not change");
            }
            return (false, "no pactl / wpctl");
        }
        catch (Exception ex)
        {
            Log.Write("audio output: switch: " + ex.GetType().Name + ": " + ex.Message);
            return (false, ex.GetType().Name);
        }
    }

    /// <summary>Pure: the stream ids of <c>pactl list short sink-inputs</c> (first column).</summary>
    public static List<string> ParseShortIds(string text)
    {
        var ids = new List<string>();
        foreach (var raw in text.Split('\n'))
        {
            var first = raw.Trim().Split('\t', ' ')[0];
            if (int.TryParse(first, out _)) ids.Add(first);
        }
        return ids;
    }

    private static string FirstLine(string text, string fallback)
    {
        var line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        return string.IsNullOrEmpty(line) ? fallback : line;
    }
}

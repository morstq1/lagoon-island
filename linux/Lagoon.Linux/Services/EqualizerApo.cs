using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Lagoon.Services;

/// <summary>
/// The equaliser on Linux. An app cannot change other programs' sound by
/// itself; PipeWire can, through a filter-chain sink, and EasyEffects can
/// through its preset. Apply writes both (whichever the system has):
/// ~/.config/pipewire/filter-chain.conf.d/lagoon-eq.conf (ten peaking
/// biquads; PipeWire picks it up on restart — said plainly in Status) and
/// an EasyEffects preset "Lagoon" loaded at once when EasyEffects is there.
/// WidgetEQ.txt keeps the Windows format as the record of the bands.
/// Class name kept from Windows so the UI compiles unchanged.
/// </summary>
public sealed class EqualizerApo
{
    public const string FileName = "WidgetEQ.txt";
    public const string IncludeLine = "Include: " + FileName;
    public const double MaxGain = 12;

    /// <summary>The ten bands, Hz.</summary>
    public static readonly int[] Bands = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];

    /// <summary>Built-in presets (dB per band). Names are Russian source strings, translated when shown.</summary>
    public static readonly IReadOnlyList<(string Name, double[] Gains)> Presets =
    [
        ("Плоский", [0, 0, 0, 0, 0, 0, 0, 0, 0, 0]),
        ("Бас", [6, 5.5, 4, 2, 0, 0, 0, 0, 0, 0]),
        ("Вокал", [-2, -2, -1, 1, 3, 4, 3, 1.5, 0, -1]),
        ("Рок", [5, 4, 2, -1, -2, -1, 2, 3, 4, 4]),
        ("Синти-поп", [4, 3, 1, 0, -1, 1, 2, 3, 4, 3]),
    ];

    public string ConfigDir { get; }
    public string WidgetFile => Path.Combine(ConfigDir, FileName);
    public string ConfigFile => Path.Combine(ConfigDir, "config.txt");

    public EqualizerApo(string configDir) => ConfigDir = configDir;

    /// <summary>Our EQ folder when a backend exists (PipeWire or EasyEffects), else null.</summary>
    public static string? Find() =>
        LinuxEnv.Has("pw-cli") || LinuxEnv.Has("pipewire") || LinuxEnv.Has("easyeffects") || LinuxEnv.Has("pactl")
            ? Path.Combine(LinuxEnv.ConfigDir, "eq")
            : null;

    public string? Hint => Find() == null
        ? L.T("Нет PipeWire/EasyEffects: поставьте pipewire или easyeffects, чтобы эквалайзер работал.")
        : null;

    /// <summary>What the last Apply did, in words for the panel.</summary>
    public string Status { get; private set; } = "";

    /// <summary>
    /// The text of WidgetEQ.txt. The preamp is minus the largest boost, so a boosted band can't clip;
    /// "bypass" keeps the file but makes it do nothing.
    /// </summary>
    public static string Build(IReadOnlyList<double> gains, bool bypass)
    {
        if (gains.Count != Bands.Length) throw new ArgumentException($"need {Bands.Length} gains", nameof(gains));
        var g = gains.Select(x => Math.Round(Math.Clamp(x, -MaxGain, MaxGain), 1)).ToArray();
        var sb = new StringBuilder();
        sb.Append("# Lagoon widget equaliser. Written by the app; edits here are overwritten.\r\n");
        if (bypass || g.All(x => x == 0))
        {
            sb.Append(bypass ? "# bypassed\r\n" : "# flat\r\n");
            return sb.ToString();
        }
        double preamp = 0 - Math.Max(0, g.Max());   // "0", never "-0"
        sb.Append("Preamp: ").Append(F(preamp)).Append(" dB\r\n");
        sb.Append("GraphicEQ: ").Append(string.Join("; ", Bands.Select((b, i) => $"{b} {F(g[i])}"))).Append("\r\n");
        return sb.ToString();
    }

    /// <summary>The config with our Include line added at the end, or null when it is already there.</summary>
    public static string? WithInclude(string config)
    {
        foreach (var line in config.Split('\n'))
        {
            var t = line.Trim();
            if (t.StartsWith("Include:", StringComparison.OrdinalIgnoreCase) &&
                t["Include:".Length..].Trim().Equals(FileName, StringComparison.OrdinalIgnoreCase)) return null;
        }
        var nl = config.Contains("\r\n") ? "\r\n" : "\n";
        var sep = config.Length == 0 || config.EndsWith('\n') ? "" : nl;
        return config + sep + IncludeLine + nl;
    }

    public enum Result { Ok, NoAccess, Failed }

    /// <summary>Writes the bands to every backend present. Never touches the user's own configs.</summary>
    public Result Apply(IReadOnlyList<double> gains, bool bypass)
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            WriteAtomic(WidgetFile, Build(gains, bypass));
            var done = new List<string>();
            if (WritePipeWire(gains, bypass)) done.Add(L.T("PipeWire (применится после перезапуска PipeWire)"));
            if (WriteEasyEffects(gains, bypass)) done.Add("EasyEffects");
            if (done.Count == 0)
            {
                Status = Hint ?? L.T("Не нашёлся ни PipeWire, ни EasyEffects.");
                return Result.Failed;
            }
            Status = L.F("Применено: {0}.", string.Join(", ", done));
            return Result.Ok;
        }
        catch (UnauthorizedAccessException) { return Result.NoAccess; }
        catch (Exception e) { Log.Write("eq: write: " + e.Message); Status = e.Message; return Result.Failed; }
    }

    /// <summary>True when our PipeWire filter-chain config is in place.</summary>
    public bool Included => File.Exists(PipeWireConf);

    private static string PipeWireConf => Path.Combine(
        LinuxEnv.Home, ".config/pipewire/filter-chain.conf.d/lagoon-eq.conf");

    private bool WritePipeWire(IReadOnlyList<double> gains, bool bypass)
    {
        if (!LinuxEnv.Has("pipewire") && !LinuxEnv.Has("pw-cli")) return false;
        var g = gains.Select(x => bypass ? 0 : Math.Round(Math.Clamp(x, -MaxGain, MaxGain), 1)).ToArray();
        double preamp = 0 - Math.Max(0, g.Max());
        var sb = new StringBuilder();
        sb.AppendLine("# Lagoon equaliser (filter-chain sink). Written by the app; edits are overwritten.");
        sb.AppendLine("context.modules = [");
        sb.AppendLine("  { name = libpipewire-module-filter-chain");
        sb.AppendLine("    args = {");
        sb.AppendLine("      node.description = \"Lagoon EQ\"");
        sb.AppendLine("      media.name = \"Lagoon EQ\"");
        sb.AppendLine("      filter.graph = {");
        sb.AppendLine("        nodes = [");
        sb.AppendLine($"          {{ type = builtin label = linear name = preamp control = {{ \"Gain\" = {Math.Pow(10, preamp / 20).ToString("0.000", CultureInfo.InvariantCulture)} }} }}");
        for (int i = 0; i < Bands.Length; i++)
            sb.AppendLine($"          {{ type = builtin label = bq_peaking name = eq{i} control = {{ \"Freq\" = {Bands[i]} \"Q\" = 1.0 \"Gain\" = {g[i].ToString("0.#", CultureInfo.InvariantCulture)} }} }}");
        sb.AppendLine("        ]");
        sb.AppendLine("        links = [");
        sb.AppendLine("          { output = \"preamp:Out\" input = \"eq0:In\" }");
        for (int i = 0; i + 1 < Bands.Length; i++)
            sb.AppendLine($"          {{ output = \"eq{i}:Out\" input = \"eq{i + 1}:In\" }}");
        sb.AppendLine("        ]");
        sb.AppendLine("        inputs = [ \"preamp:In\" ]");
        sb.AppendLine($"        outputs = [ \"eq{Bands.Length - 1}:Out\" ]");
        sb.AppendLine("      }");
        sb.AppendLine("      capture.props = { node.name = \"lagoon_eq\" media.class = Audio/Sink audio.channels = 2 }");
        sb.AppendLine("      playback.props = { node.name = \"lagoon_eq_out\" node.passive = true }");
        sb.AppendLine("    }");
        sb.AppendLine("  }");
        sb.AppendLine("]");
        Directory.CreateDirectory(Path.GetDirectoryName(PipeWireConf)!);
        WriteAtomic(PipeWireConf, sb.ToString());
        return true;
    }

    private bool WriteEasyEffects(IReadOnlyList<double> gains, bool bypass)
    {
        if (!LinuxEnv.Has("easyeffects")) return false;
        var g = gains.Select(x => bypass ? 0 : Math.Round(Math.Clamp(x, -MaxGain, MaxGain), 1)).ToArray();
        var bands = new Dictionary<string, object>();
        for (int i = 0; i < Bands.Length; i++)
            bands["band" + i] = new Dictionary<string, object>
            {
                ["frequency"] = Bands[i],
                ["gain"] = g[i],
                ["mode"] = "RLC (BT)",
                ["mute"] = false,
                ["q"] = 1.0,
                ["slope"] = "x1",
                ["solo"] = false,
                ["type"] = "Bell",
                ["width"] = 4.0,
            };
        var preset = new Dictionary<string, object>
        {
            ["output"] = new Dictionary<string, object>
            {
                ["blocklist"] = Array.Empty<string>(),
                ["equalizer"] = new Dictionary<string, object>
                {
                    ["bypass"] = bypass,
                    ["input-gain"] = 0 - Math.Max(0, g.Max()),
                    ["left"] = bands,
                    ["mode"] = "IIR",
                    ["num-bands"] = Bands.Length,
                    ["output-gain"] = 0.0,
                    ["pitch-left"] = 0.0,
                    ["pitch-right"] = 0.0,
                    ["right"] = bands,
                    ["split-channels"] = false,
                },
                ["plugins_order"] = new[] { "equalizer" },
            },
        };
        var dir = Path.Combine(LinuxEnv.Home, ".config/easyeffects/output");
        Directory.CreateDirectory(dir);
        WriteAtomic(Path.Combine(dir, "Lagoon.json"),
            JsonSerializer.Serialize(preset, new JsonSerializerOptions { WriteIndented = true }));
        LinuxEnv.Run("easyeffects", ["-l", "Lagoon"], 8000);
        return true;
    }

    private static void WriteAtomic(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>No elevation exists or is needed on Linux: configs are the user's own.</summary>
    public bool GrantAccess() => true;

    /// <summary>Kept for the CLI shape (--eq-access): nothing to grant.</summary>
    public static int RunGrant(string[] args) => 0;

    /// <summary>
    /// The response of the bands as APO's GraphicEQ draws it: gains joined smoothly over a log-frequency scale.
    /// x in 0..1 from 20 Hz to 20 kHz; returns dB.
    /// </summary>
    public static double ResponseAt(IReadOnlyList<double> gains, double x)
    {
        double f = 20 * Math.Pow(1000, Math.Clamp(x, 0, 1));
        double lf = Math.Log(f);
        if (f <= Bands[0]) return gains[0];
        if (f >= Bands[^1]) return gains[^1];
        int i = 0;
        while (i < Bands.Length - 2 && f > Bands[i + 1]) i++;
        double t = (lf - Math.Log(Bands[i])) / (Math.Log(Bands[i + 1]) - Math.Log(Bands[i]));
        double s = t * t * (3 - 2 * t);   // smooth between the two points, flat at each point (no overshoot)
        return gains[i] + (gains[i + 1] - gains[i]) * s;
    }

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}

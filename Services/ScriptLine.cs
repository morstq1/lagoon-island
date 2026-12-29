using System.Diagnostics;
using System.IO;

namespace Lagoon.Services;

/// <summary>One user script of the script line (3.1.0): what runs, how often, whether it runs.</summary>
public sealed class ScriptItem
{
    public string Path { get; set; } = "";
    /// <summary>Seconds between runs (5…3600).</summary>
    public int IntervalSec { get; set; } = 30;
    public bool Enabled { get; set; } = true;

    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>
/// The script line — Lagoon's honest take on plugins: a script the user put in the
/// scripts folder (or added by hand) prints one line to stdout and the island shows it.
/// Pure helpers: how a file is started and how its output becomes the line. The runner
/// (timeout, no UI hang) lives in MainWindow.Scripts.
/// </summary>
public static class ScriptLine
{
    /// <summary>The longest line the island will show.</summary>
    public const int MaxLength = 120;

    /// <summary>Files the scripts folder offers: anything runnable by double-click or by an interpreter we know.</summary>
    public static bool IsScriptFile(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".bat" or ".cmd" or ".ps1" or ".py" or ".exe" or ".com";

    /// <summary>
    /// How to start a script without a console window: batch files through cmd, PowerShell
    /// scripts through powershell, Python through python, everything else directly.
    /// </summary>
    public static ProcessStartInfo StartInfo(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        var psi = ext switch
        {
            ".bat" or ".cmd" => new ProcessStartInfo("cmd.exe", $"/c \"{path}\""),
            ".ps1" => new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{path}\""),
            ".py" => new ProcessStartInfo("python.exe", $"\"{path}\""),
            _ => new ProcessStartInfo(path),
        };
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.WorkingDirectory = Path.GetDirectoryName(path) ?? "";
        return psi;
    }

    /// <summary>
    /// The line to show from a script's stdout: the first non-empty line, trimmed and
    /// capped. Null when the script printed nothing (the island shows nothing then).
    /// </summary>
    public static string? Parse(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout)) return null;
        foreach (var raw in stdout.Split('\n'))
        {
            var line = raw.Trim().TrimEnd('\r');
            if (line.Length == 0) continue;
            return line.Length <= MaxLength ? line : line[..MaxLength].TrimEnd() + "…";
        }
        return null;
    }

    /// <summary>The interval, clamped to something sane (5 s … 1 h).</summary>
    public static int ClampInterval(int seconds) => Math.Clamp(seconds, 5, 3600);
}

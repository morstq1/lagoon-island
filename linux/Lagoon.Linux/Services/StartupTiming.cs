using System.Diagnostics;

namespace Lagoon.Services;

/// <summary>
/// Startup marks for the log: how long the road to the first pill frame is and
/// where it goes, then how long the deferred (after-the-pill) init takes.
/// Marks are milliseconds since the process started; the summary line lists
/// each stage's own cost, so a slow start on a user's machine can be read
/// straight from log.txt ("start: ..."). Overhead is a few Stopwatch reads.
/// </summary>
public static class StartupTiming
{
    private static readonly List<(string Name, double AtMs)> Marks = [];
    private static readonly object Gate = new();

    /// <summary>Milliseconds since the process started (the same origin the old "pill ready" line used).</summary>
    public static double NowMs => (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;

    public static void Mark(string name)
    {
        lock (Gate) Marks.Add((name, NowMs));
    }

    /// <summary>One log line: total to <paramref name="until"/> plus every stage's own milliseconds.</summary>
    public static void LogSummary(string until)
    {
        List<(string Name, double AtMs)> marks;
        lock (Gate) marks = [.. Marks];
        var parts = new List<string>();
        double prev = 0;
        foreach (var (name, at) in marks)
        {
            parts.Add($"{name} {at - prev:0}");
            prev = at;
            if (name == until) break;
        }
        Log.Write($"start: {until} {prev:0} ms after process start [{string.Join(", ", parts)}]");
    }
}

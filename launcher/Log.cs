using System.IO;

namespace Lagoon.Services;

/// <summary>
/// Minimal stand-in for the island's Log, in the same namespace, so the linked
/// GameLibrary.cs compiles here without dragging the island's dependencies in.
/// Writes to the launcher's own bounded diagnostic log.
/// </summary>
public static class Log
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lagoon", "launcher.log");

    private static readonly object Gate = new();

    public static void Write(string message)
    {
        lock (Gate) try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 512 * 1024) File.Delete(FilePath);
            File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
        }
        catch { /* the log itself never breaks the app */ }
    }

    public static void Error(string where, Exception e) =>
        Write($"{where}: {e.GetType().Name}: {e.Message}");
}

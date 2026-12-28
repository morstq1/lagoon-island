using System.IO;
using System.Threading;

namespace Lagoon.Services;

/// <summary>Serializes read/modify/replace of the settings file and replaces it atomically.</summary>
internal static class SharedSettingsFile
{
    internal static void WithLock(Action action)
    {
        using var mutex = new Mutex(false, @"Local\Lagoon.Settings.v1");
        bool held = false;
        try
        {
            try { held = mutex.WaitOne(TimeSpan.FromSeconds(2)); }
            catch (AbandonedMutexException) { held = true; }
            if (!held) throw new TimeoutException("Lagoon settings are busy.");
            action();
        }
        finally { if (held) mutex.ReleaseMutex(); }
    }

    internal static void Replace(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, json);
            File.Move(tmp, path, overwrite: true);
        }
        finally { try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}

using System.Diagnostics;
using System.IO;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The island's one games button: opens Lagoon Launcher, the separate games app.
/// There is no games tab in the island — this button (Home, Alt+Space «лаунчер»)
/// starts LagoonLauncher.exe beside the island, or downloads it from the latest
/// GitHub release first (SHA-256 verified, see Updater.DownloadLauncherAsync),
/// puts it beside the island and starts it.
/// </summary>
public partial class MainWindow
{
    private bool _launcherBusy;

    private static string LauncherBesideIsland =>
        Path.Combine(AppContext.BaseDirectory, "LagoonLauncher.exe");

    private static string LauncherFallback =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     "Lagoon", "LagoonLauncher.exe");

    private async Task OpenLauncherAsync()
    {
        if (_launcherBusy) return;
        _launcherBusy = true;
        try
        {
            // already here: beside the island (installer/portable put it there), or the
            // fallback folder a previous download landed in when beside was not writable
            foreach (var path in new[] { LauncherBesideIsland, LauncherFallback })
                if (File.Exists(path)) { StartLauncher(path); return; }

            ShowToast("\uE7FC", L.T("Открыть Lagoon Launcher"),
                      L.T("Скачиваю лаунчер…"), ms: 60000, keep: true);
            int shown = -1;
            var progress = new Progress<double>(p =>
            {
                int pct = (int)(p * 100);
                if (pct == shown) return;
                shown = pct;
                ShowToast("\uE7FC", L.T("Открыть Lagoon Launcher"),
                          L.F("Скачиваю лаунчер… {0}%", pct), ms: 60000, keep: true);
            });
            var downloaded = await Updater.DownloadLauncherAsync(progress);

            string target = LauncherBesideIsland;
            try { File.Move(downloaded, target, overwrite: true); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                // the island's folder is not writable (e.g. Program Files): keep the
                // launcher in the user's own Lagoon folder instead, and say so honestly
                Log.Write("launcher: beside the island not writable (" + ex.GetType().Name + "), using AppData");
                target = LauncherFallback;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(downloaded, target, overwrite: true);
                ShowToast("\uE7FC", L.T("Открыть Lagoon Launcher"),
                          L.T("Лаунчер сохранён в папку Lagoon в AppData"), ms: 5000);
            }
            StartLauncher(target);
        }
        catch (Exception ex)
        {
            Log.Write("launcher open: " + ex);
            ShowToast("\uE7BA", L.T("Не удалось открыть лаунчер"),
                      L.T("Нет связи с GitHub или лаунчера нет в релизе"), ms: 6000);
        }
        finally { _launcherBusy = false; }
    }

    private void StartLauncher(string path)
    {
        Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(path) ?? AppContext.BaseDirectory,
        });
        Log.Write("launcher: started " + path);
        if (_mode != Mode.Compact) SetMode(Mode.Compact);
    }
}

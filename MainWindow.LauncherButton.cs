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
                if (File.Exists(path)) { await StartLauncherAsync(path); return; }

            ShowToast("\uE7FC", L.T("Открыть Lagoon Launcher"),
                      L.T("Скачиваю лаунчер…"), ms: 60000, keep: true);
            int shown = -1;
            var progress = new Progress<double>(p =>
            {
                int pct = (int)(p * 100) / 5 * 5;   // every 5%: a toast rebuild per percent churned the UI
                if (pct == shown) return;
                shown = pct;
                ShowToast("\uE7FC", L.T("Открыть Lagoon Launcher"),
                          L.F("Скачиваю лаунчер… {0}%", pct), ms: 60000, keep: true);
            });
            using var downloadCts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var downloaded = await Updater.DownloadLauncherAsync(progress, downloadCts.Token);

            // moving a 65 MB exe can take a while (antivirus scans it): never on the UI thread
            var (target, fellBack) = await Task.Run(() =>
            {
                try { File.Move(downloaded, LauncherBesideIsland, overwrite: true); return (LauncherBesideIsland, false); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    Log.Write("launcher: beside the island not writable (" + ex.GetType().Name + "), using AppData");
                    Directory.CreateDirectory(Path.GetDirectoryName(LauncherFallback)!);
                    File.Move(downloaded, LauncherFallback, overwrite: true);
                    return (LauncherFallback, true);
                }
            });
            if (fellBack)
                ShowToast("\uE7FC", L.T("Открыть Lagoon Launcher"),
                          L.T("Лаунчер сохранён в папку Lagoon в AppData"), ms: 5000);
            await StartLauncherAsync(target);
        }
        catch (Exception ex)
        {
            Log.Write("launcher open: " + ex);
            ShowToast("\uE7BA", L.T("Не удалось открыть лаунчер"),
                      L.T("Нет связи с GitHub или лаунчера нет в релизе"), ms: 6000);
        }
        finally { _launcherBusy = false; }
    }

    private async Task StartLauncherAsync(string path)
    {
        // Process.Start with UseShellExecute can block for seconds while Windows and the
        // antivirus inspect a 65 MB exe — on the UI thread that froze the whole island
        // («Lagoon не отвечает»). Start it in the background; the island stays alive.
        await Task.Run(() => Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(path) ?? AppContext.BaseDirectory,
        }));
        Log.Write("launcher: started " + path);
        if (_mode != Mode.Compact) SetMode(Mode.Compact);
    }
}

using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace LagoonLauncher;

public partial class App : Application
{
    private bool _errorShown;

    public App()
    {
        // Never die silently: every unhandled exception lands in
        // %LOCALAPPDATA%\Lagoon\launcher.log and in an honest error window.
        DispatcherUnhandledException += OnDispatcherUnhandled;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Report(e.ExceptionObject as Exception, fatal: true);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Report(e.Exception, fatal: false);
            e.SetObserved();
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        UnfreezeBrushes(Resources);
        new MainWindow().Show();
    }

    /// <summary>
    /// Brushes declared in App.xaml are frozen by WPF; ThemeSync recolours them in
    /// place, and setting Color on a frozen brush throws — that killed the launcher
    /// in the MainWindow constructor before the window ever showed. Replace every
    /// brush resource with an unfrozen clone before the window (and its
    /// StaticResource references) exists.
    /// </summary>
    internal static void UnfreezeBrushes(ResourceDictionary resources)
    {
        foreach (var key in resources.Keys.Cast<object>().ToList())
        {
            if (resources[key] is Brush brush && brush.IsFrozen)
                resources[key] = brush.Clone();
        }
    }

    private void OnDispatcherUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Report(e.Exception, fatal: MainWindow == null || !MainWindow.IsVisible);
        e.Handled = true;
        if (MainWindow == null || !MainWindow.IsVisible) Shutdown(1);
    }

    private void Report(Exception? ex, bool fatal)
    {
        if (ex == null) return;
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lagoon");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "launcher.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {(fatal ? "FATAL" : "error")} {ex}\n\n");
        }
        catch { /* the log must never take the app down with it */ }
        if (_errorShown) return;
        _errorShown = true;
        try
        {
            MessageBox.Show(
                "Lagoon Launcher столкнулся с ошибкой" + (fatal ? " и закроется." : ".") +
                "\n\n" + ex.Message +
                "\n\nПодробности: %LOCALAPPDATA%\\Lagoon\\launcher.log",
                "Lagoon Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch { /* no UI left to show it on */ }
        _errorShown = false;
    }
}

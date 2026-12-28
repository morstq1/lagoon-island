using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Приложение Avalonia (Linux-порт App.xaml.cs из Windows-версии).
/// Логика та же: один экземпляр, краш-лог, язык, тема, главное окно;
/// UAC-шаги и WebView2-окружение на Linux не нужны.
/// </summary>
public partial class App : Application
{
    private Mutex? _mutex;
    private IClassicDesktopStyleApplicationLifetime? _desktop;

    public override void RegisterServices()
    {
        base.RegisterServices();
        StartupTiming.Mark("avalonia platform");
        // WebKitGTK (web chats) starts lazily at the first web control
        // (Compat/WebView2Shim.cs), not on the road to the first pill frame
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        StartupTiming.Mark("app xaml");
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Smoother text in every window (island, widgets, dialogs):
        // subpixel antialiasing instead of Avalonia's grayscale default.
        // RenderOptions.TextRenderingMode has no AvaloniaProperty field,
        // so it cannot be set from a XAML style — class handler instead.
        Avalonia.Controls.Window.WindowOpenedEvent.AddClassHandler<Avalonia.Controls.Window>(
            (w, _) => Avalonia.Media.RenderOptions.SetTextRenderingMode(
                w, Avalonia.Media.TextRenderingMode.SubpixelAntialias));
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;
            Startup(desktop.Args ?? []);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void Startup(string[] args)
    {
        WatchCrashes();

        if (args.Contains("--uninstall"))
        {
            // remove Claude Code hooks and autostart, nothing else on screen
            Uninstaller.RemoveRegistrations();
            Shutdown();
            return;
        }

        int au = Array.IndexOf(args, "--apply-update");
        if (au >= 0 && au + 3 < args.Length)
        {
            // the portable updater helper: no window, no single-instance lock; swaps the files
            // once the old island exits and starts the new version (see PortableUpdate)
            string staging = args[au + 1], target = args[au + 2];
            int.TryParse(args[au + 3], out int pid);
            new Thread(() => { PortableUpdate.Run(staging, target, pid); Avalonia.Threading.Dispatcher.UIThread.Post(Shutdown); }) { IsBackground = true }.Start();
            return;
        }

        _mutex = new Mutex(true, "Lagoon.SingleInstance", out bool created);
        if (!created && args.Contains("--restart"))
        {
            // relaunched after a language change: wait for the old instance to let go
            try { created = _mutex.WaitOne(TimeSpan.FromSeconds(8)); }
            catch (AbandonedMutexException) { created = true; }
        }
        if (!created)
        {
            Shutdown();
            return;
        }

        if (!TestRun)
            new Thread(() => PortableUpdate.CleanupOldFiles(AppContext.BaseDirectory))
            { IsBackground = true }.Start();

        if (!TestRun)
            StartupGuard.Begin();
        else
            MagCapture.UseGuard = false;

        var settings = Settings.Current;
        StartupTiming.Mark("settings");
        if (args.Contains("--safe")) settings.EnterSafeMode();
        // "--lang de" previews another language without touching the saved setting
        int langArg = Array.IndexOf(args, "--lang");
        Loc.Init(langArg >= 0 && langArg + 1 < args.Length ? args[langArg + 1] : settings.Language);
        StartupTiming.Mark("loc");
        Services.Theme.Apply(settings.DarkTheme, settings.IslandColor, settings.GlassOpacity, settings.AccentColor);
        StartupTiming.Mark("theme");

        var window = new MainWindow(args);
        StartupTiming.Mark("window ctor");
        if (_desktop != null) _desktop.MainWindow = window;
        window.Closed += (_, _) => Shutdown();
        window.Show();
        StartupTiming.Mark("show");
    }

    /// <summary>A test, picture or demo run (--run, --cover, --snapshot…): it must not touch the user's state.</summary>
    public static bool TestRun => Lagoon.MainWindow.IsToolRun || Environment.GetCommandLineArgs().Contains("--run");

    private static readonly Dictionary<string, int> Crashes = [];

    private static void WatchCrashes()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Crash(e.IsTerminating ? "fatal" : "background", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Crash("task", e.Exception);
            e.SetObserved();
        };
    }

    /// <summary>Logs an error caught at a boundary (a timer, a frame handler) with the same limit.</summary>
    public static void Crash(string where, Exception? e)
    {
        if (e == null) return;
        var key = e.GetType().FullName + " " + e.TargetSite;
        int n;
        lock (Crashes) Crashes[key] = n = Crashes.GetValueOrDefault(key) + 1;
        if (n > 3 && n % 100 != 0) return;
        var text = e.ToString();
        if (text.Length > 3000) text = text[..3000] + "…";
        Log.Write($"unhandled ({where}, #{n}): {text}");
    }

    /// <summary>Give up the "only one island" lock early, so a relaunched copy can start while this one closes.</summary>
    public void ReleaseSingleInstance()
    {
        try { _mutex?.ReleaseMutex(); } catch { /* not held any more */ }
        _mutex?.Dispose();
        _mutex = null;
    }

    public void Shutdown()
    {
        if (_desktop?.MainWindow is Lagoon.MainWindow) Settings.Current.Flush();
        _mutex?.Dispose();
        _desktop?.Shutdown();
    }
}

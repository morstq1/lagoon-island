using Avalonia;

namespace Lagoon;

/// <summary>
/// Точка входа Linux-порта. Как и в Windows-версии, "--hook" (хуки Claude Code и Codex)
/// отвечается до старта UI, чтобы агент ждал как можно меньше; всё остальное — остров.
/// Windows-шаги с UAC (--perf-log-users, --eq-access, --zapret-*) на Linux не нужны:
/// FPS идёт через MangoHud, эквалайзер — PipeWire, Zapret управляется из острова.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        Services.StartupTiming.Mark("runtime+main");
        if (args.Length > 0 && args[0] == "--hook") return Services.HookRelay.Run(args);
        // Settings (file + JSON) and the language table are the slowest pure-CPU
        // steps before the pill and need no UI: read them on a background thread
        // while Avalonia brings the platform up, instead of after it. The
        // no-window helper modes keep not touching the user's settings at all.
        if (!args.Contains("--uninstall") && !args.Contains("--apply-update"))
            _ = Task.Run(() =>
            {
                try
                {
                    var s = Services.Settings.Current;
                    int langArg = Array.IndexOf(args, "--lang");
                    Services.Loc.Preload(langArg >= 0 && langArg + 1 < args.Length ? args[langArg + 1] : s.Language);
                }
                catch { /* Startup reads them again on the UI thread and reports there */ }
            });
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}

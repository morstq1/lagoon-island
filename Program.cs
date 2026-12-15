namespace Lagoon;

/// <summary>
/// The entry point. "--hook" (Claude Code's and Codex's hooks) is answered before WPF starts, so the agent waits as
/// little as possible; everything else is the island.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--hook") return Services.HookRelay.Run(args);
        // the two steps that need administrator rights, started through UAC by the app itself
        if (args.Length > 0 && args[0] == "--perf-log-users") return Services.FpsMeter.RunGrant(args);
        if (args.Length > 0 && args[0] == "--eq-access") return Services.EqualizerApo.RunGrant(args);
        if (args.Length > 0 && args[0].StartsWith("--zapret-")) return Services.Zapret.RunElevated(args);
        // multicore JIT: remember what the first seconds compile, so the next autostart
        // JITs it in parallel on idle cores instead of one by one on the UI thread
        try
        {
            var profileDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lagoon");
            System.IO.Directory.CreateDirectory(profileDir);
            System.Runtime.ProfileOptimization.SetProfileRoot(profileDir);
            System.Runtime.ProfileOptimization.StartProfile("lagoon.startup");
        }
        catch { /* a profile is a bonus, never a reason not to start */ }
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}

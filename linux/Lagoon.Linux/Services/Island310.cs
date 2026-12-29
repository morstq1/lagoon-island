using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;

namespace Lagoon.Services;

/// <summary>
/// 3.1.0 pure logic + small services: CLI commands for desktop-environment hotkeys,
/// look profiles, the script line and screen brightness. Nothing here blocks the
/// UI thread: sockets and tools all run async / on background threads.
/// </summary>

// ------------------------------------------------------------------ CLI

/// <summary>
/// Commands a second launch can hand to the running island, so a hotkey bound in
/// the desktop environment (GNOME Wayland included, where apps cannot grab keys)
/// still works: `lagoon --toggle`, `lagoon --timer 10`, …
/// Transport: a Unix socket in $XDG_RUNTIME_DIR (per-user, tmpfs, cleaned by the
/// session), falling back to /tmp/lagoon-&lt;uid&gt;.sock.
/// </summary>
public static class Cli
{
    public sealed record Command(string Name, string Arg);

    private static readonly string[] Known =
    [
        "--toggle", "--show", "--hide", "--expand", "--open", "--fold", "--close",
        "--command", "--screenshot", "--timer", "--pomodoro", "--stopwatch",
        "--theme", "--settings", "--profile", "--snow", "--tab", "--quit", "--help", "-h",
    ];

    public const string Help =
        "Lagoon — команды для горячих клавиш окружения (второй запуск передаёт команду живому острову):\n" +
        "  lagoon --toggle            показать / спрятать остров\n" +
        "  lagoon --expand            раскрыть остров      lagoon --fold      свернуть\n" +
        "  lagoon --command           командная строка     lagoon --settings  настройки\n" +
        "  lagoon --screenshot        снимок области       lagoon --screenshot full — весь экран\n" +
        "  lagoon --timer 10          таймер на 10 минут (90s, 1h — тоже можно)\n" +
        "  lagoon --pomodoro          помодоро             lagoon --stopwatch секундомер\n" +
        "  lagoon --theme             сменить тему         lagoon --profile work|game|evening|normal\n" +
        "  lagoon --snow              снег на рабочий стол вкл/выкл\n" +
        "  lagoon --tab system        открыть вкладку (home, music, weather, chat, timer, clip, files, notes, passwords, calendar, system, smarthome, widgets, settings)\n" +
        "  lagoon --quit              выйти\n" +
        "GNOME (Wayland): Параметры → Клавиатура → Сочетания клавиш → Дополнительные → команда вида «lagoon --toggle».";

    /// <summary>Parse the first argument as a CLI command; null = not one (normal start / tool run).</summary>
    public static Command? TryParse(string[] args)
    {
        if (args.Length == 0 || !Known.Contains(args[0])) return null;
        string name = args[0] switch
        {
            "-h" => "--help", "--open" => "--expand", "--close" => "--fold", var n => n,
        };
        string arg = args.Length > 1 ? string.Join(" ", args.Skip(1)) : "";
        return new Command(name, arg.Trim());
    }

    /// <summary>"10" = 10 minutes, "90s", "5m", "1h", "1.5h" — a timer length, or null.</summary>
    public static TimeSpan? ParseTimer(string arg)
    {
        arg = arg.Trim().ToLowerInvariant().Replace(',', '.');
        if (arg.Length == 0) return null;
        double mult = 60;   // bare number = minutes
        if (arg.EndsWith('s')) { mult = 1; arg = arg[..^1]; }
        else if (arg.EndsWith('m')) { mult = 60; arg = arg[..^1]; }
        else if (arg.EndsWith('h')) { mult = 3600; arg = arg[..^1]; }
        if (!double.TryParse(arg, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var n) || n <= 0) return null;
        var span = TimeSpan.FromSeconds(n * mult);
        return span <= TimeSpan.FromHours(24) ? span : null;
    }

    public static string SocketPath
    {
        get
        {
            var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            if (!string.IsNullOrEmpty(runtime) && Directory.Exists(runtime))
                return Path.Combine(runtime, "lagoon-linux.sock");
            return Path.Combine(Path.GetTempPath(), $"lagoon-{Environment.UserName}.sock");
        }
    }

    /// <summary>Hand the command to the running island. False = nobody is listening.</summary>
    public static bool TrySend(Command cmd)
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.SendTimeout = socket.ReceiveTimeout = 1500;
            var connect = socket.ConnectAsync(new UnixDomainSocketEndPoint(SocketPath));
            if (!connect.Wait(1500)) return false;
            var bytes = Encoding.UTF8.GetBytes(cmd.Name + "\t" + cmd.Arg + "\n");
            socket.Send(bytes);
            var buf = new byte[16];
            int got = socket.Receive(buf);
            return got > 0 && buf[0] == (byte)'o';   // "ok"
        }
        catch { return false; }
    }

    private static Socket? _server;

    /// <summary>Listen for CLI commands (background thread). The callback gets (name, arg)
    /// on that thread — the caller marshals to the UI thread itself.</summary>
    public static void StartServer(Action<string, string> onCommand)
    {
        if (_server != null) return;
        try
        {
            try { File.Delete(SocketPath); } catch { /* stale socket of a dead island */ }
            _server = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _server.Bind(new UnixDomainSocketEndPoint(SocketPath));
            _server.Listen(4);
        }
        catch (Exception ex) { Log.Write("cli socket: " + ex.Message); _server = null; return; }
        new Thread(() =>
        {
            while (_server != null)
            {
                Socket? client = null;
                try
                {
                    client = _server.Accept();
                    client.ReceiveTimeout = 2000;
                    var buf = new byte[4096];
                    int got = client.Receive(buf);
                    var line = Encoding.UTF8.GetString(buf, 0, got).Trim();
                    var parts = line.Split('\t', 2);
                    if (parts.Length > 0 && Known.Contains(parts[0]))
                        onCommand(parts[0], parts.Length > 1 ? parts[1] : "");
                    client.Send(Encoding.UTF8.GetBytes("ok\n"));
                }
                catch { /* a broken client must not kill the listener */ }
                finally { try { client?.Dispose(); } catch { } }
            }
        }) { IsBackground = true, Name = "lagoon-cli" }.Start();
    }
}

// ------------------------------------------------------------------ profiles

/// <summary>Look profiles («образы»): one tap sets theme, clock font, island shape,
/// cover shape, frame and character together, like on Windows.</summary>
public static class Profiles
{
    public sealed record Profile(string Id, string Name, string ThemeId, string ClockFont,
        string IslandShape, string CoverShape, string BorderColor, double BorderWidth, string Character);

    public static readonly Profile[] All =
    [
        new("normal", "Обычный", "midnight", "", "capsule", "rounded", "", 1, "clawd"),
        new("work", "Работа", "graphite", "Inter", "soft", "rounded", "#0A84FF", 1, "owl"),
        new("game", "Игра", "neon", "Cascadia Code", "strict", "disc", "#00F0FF", 2, "robot"),
        new("evening", "Вечер", "sunset", "Georgia", "capsule", "circle", "#FF9F0A", 1, "moon"),
    ];

    public static Profile? ById(string id) => All.FirstOrDefault(p => p.Id == id);

    /// <summary>
    /// Which profile the clock and the screen ask for: a fullscreen program is a game,
    /// weekday 9:00–18:00 is work, from 19:00 is evening, everything else is normal.
    /// </summary>
    public static string AutoId(DateTime now, bool fullscreen)
    {
        if (fullscreen) return "game";
        if (now.Hour >= 19) return "evening";
        bool weekday = now.DayOfWeek is >= DayOfWeek.Monday and <= DayOfWeek.Friday;
        if (weekday && now.Hour is >= 9 and < 18) return "work";
        return "normal";
    }
}

// ------------------------------------------------------------------ script line

/// <summary>
/// The script line: scripts from the user's folder run in turn (async, with a
/// timeout), the first non-empty stdout line shows on the island and in the
/// «Скрипт» section of Settings. Only files the user put there ever run.
/// </summary>
public static class ScriptLine
{
    /// <summary>Runnable scripts in a folder: executable files and *.sh, by name.</summary>
    public static List<string> ScriptsIn(string folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return [];
            return Directory.EnumerateFiles(folder)
                .Where(f => f.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) || IsExecutable(f))
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .Take(20).ToList();
        }
        catch { return []; }
    }

    private static bool IsExecutable(string path)
    {
        try
        {
            return OperatingSystem.IsLinux()
                && (File.GetUnixFileMode(path) & UnixFileMode.UserExecute) != 0;
        }
        catch { return false; }
    }

    /// <summary>First non-empty line of a script's output, trimmed to a pill-sized string.</summary>
    public static string FirstLine(string output)
    {
        foreach (var line in output.Split('\n'))
        {
            var t = line.Trim();
            if (t.Length == 0) continue;
            return t.Length > 120 ? t[..119].TrimEnd() + "…" : t;
        }
        return "";
    }

    /// <summary>Run one script (never on the UI thread) and return its first stdout line,
    /// or an honest error line. Kills the whole tree on timeout.</summary>
    public static async Task<string> RunAsync(string script, int timeoutSec)
    {
        bool shell = script.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) || !IsExecutable(script);
        var psi = new ProcessStartInfo(shell ? "/bin/sh" : script)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(script) ?? LinuxEnv.Home,
        };
        if (shell) psi.ArgumentList.Add(script);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Clamp(timeoutSec, 1, 60)));
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("did not start");
            var outTask = p.StandardOutput.ReadToEndAsync(timeout.Token);
            var errTask = p.StandardError.ReadToEndAsync(timeout.Token);
            try
            {
                await Task.WhenAll(p.WaitForExitAsync(timeout.Token), outTask, errTask).WaitAsync(timeout.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                try { p.Kill(entireProcessTree: true); } catch { /* already gone */ }
                return L.F("Скрипт {0} не ответил за {1} с", Path.GetFileName(script), timeoutSec);
            }
            var line = FirstLine(outTask.Result);
            if (line.Length > 0) return line;
            var err = FirstLine(errTask.Result);
            return err.Length > 0 ? err : L.F("Скрипт {0} ничего не вывел", Path.GetFileName(script));
        }
        catch (Exception ex)
        {
            return L.F("Скрипт {0} не запустился: {1}", Path.GetFileName(script), ex.Message);
        }
    }
}

// ------------------------------------------------------------------ brightness

/// <summary>
/// Screen brightness control for the control centre: brightnessctl when present,
/// else systemd-logind's SetBrightness through busctl (no root, session-scoped),
/// else an honest "cannot" with the reason. All calls async, off the UI thread.
/// </summary>
public static class Brightness
{
    public sealed record State(int Percent, string Backend, string? Problem);

    private static string? BacklightDir()
    {
        try
        {
            var dirs = Directory.EnumerateDirectories("/sys/class/backlight").ToList();
            return dirs.FirstOrDefault(d => Path.GetFileName(d).Contains("intel", StringComparison.OrdinalIgnoreCase))
                   ?? dirs.FirstOrDefault();
        }
        catch { return null; }
    }

    /// <summary>Parse `brightnessctl -m` machine output: device,class,current,percent%,max.</summary>
    public static int? ParseBrightnessCtl(string output)
    {
        foreach (var line in output.Split('\n'))
        {
            var parts = line.Trim().Split(',');
            if (parts.Length >= 4 && parts[3].EndsWith('%')
                && int.TryParse(parts[3].TrimEnd('%'), out var pct))
                return Math.Clamp(pct, 0, 100);
        }
        return null;
    }

    public static async Task<State> GetAsync()
    {
        if (LinuxEnv.Has("brightnessctl"))
        {
            var r = await LinuxEnv.RunAsync("brightnessctl", ["-m"], 4000).ConfigureAwait(false);
            if (r.Ok && ParseBrightnessCtl(r.Out) is { } pct) return new State(pct, "brightnessctl", null);
        }
        var dir = BacklightDir();
        if (dir == null)
            return new State(-1, "", L.T("Подсветки экрана не нашлось (/sys/class/backlight пуст) — на настольном мониторе яркость крутится кнопками самого монитора."));
        try
        {
            int cur = int.Parse((await File.ReadAllTextAsync(Path.Combine(dir, "brightness")).ConfigureAwait(false)).Trim());
            int max = int.Parse((await File.ReadAllTextAsync(Path.Combine(dir, "max_brightness")).ConfigureAwait(false)).Trim());
            if (max > 0) return new State((int)Math.Round(100.0 * cur / max), "logind", null);
        }
        catch { /* fall through to the honest problem */ }
        return new State(-1, "", L.T("Не удалось прочитать яркость экрана."));
    }

    /// <summary>Set brightness 1…100 %. Returns null on success, else the honest reason.</summary>
    public static async Task<string?> SetAsync(int percent)
    {
        percent = Math.Clamp(percent, 1, 100);
        if (LinuxEnv.Has("brightnessctl"))
        {
            var r = await LinuxEnv.RunAsync("brightnessctl", ["set", percent + "%"], 4000).ConfigureAwait(false);
            if (r.Ok) return null;
            // no permission on the backlight device is the usual story: say it, then try logind
            if (await SetViaLogindAsync(percent).ConfigureAwait(false)) return null;
            return L.T("brightnessctl не смог изменить яркость (нет прав на устройство подсветки). Добавьте себя в группу video и перелогиньтесь, либо поставьте правило udev для backlight.");
        }
        if (await SetViaLogindAsync(percent).ConfigureAwait(false)) return null;
        return L.T("Нечем менять яркость: нет brightnessctl, а logind не ответил. Поставьте brightnessctl: sudo apt install brightnessctl");
    }

    private static async Task<bool> SetViaLogindAsync(int percent)
    {
        var dir = BacklightDir();
        if (dir == null || !LinuxEnv.Has("busctl")) return false;
        try
        {
            int max = int.Parse((await File.ReadAllTextAsync(Path.Combine(dir, "max_brightness")).ConfigureAwait(false)).Trim());
            int value = Math.Max(1, (int)Math.Round(max * percent / 100.0));
            var r = await LinuxEnv.RunAsync("busctl",
            [
                "call", "org.freedesktop.login1", "/org/freedesktop/login1/session/auto",
                "org.freedesktop.login1.Session", "SetBrightness", "ssu",
                "backlight", Path.GetFileName(dir), value.ToString(),
            ], 4000).ConfigureAwait(false);
            return r.Ok;   // caller phrases the failure
        }
        catch { return false; }
    }
}

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Lagoon.Services;

/// <summary>
/// Quick fixes for Windows glitches: restart Explorer (the taskbar/desktop shell) and the audio
/// service. Explorer restarts without admin rights; the audio service usually needs them, and the
/// refusal is reported honestly instead of pretending it worked.
/// </summary>
public static class WindowsFix
{
    /// <summary>Kill explorer.exe and start it again. Open Explorer windows close — the UI warns first.</summary>
    public static bool RestartExplorer()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("explorer"))
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { /* already gone */ }
                p.Dispose();
            }
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
            return true;
        }
        catch (Exception e) { Log.Write("restart explorer: " + e.Message); return false; }
    }

    /// <summary>
    /// Restart the Windows Audio service (Audiosrv) via sc.exe. Returns null on success, or the
    /// readable reason (usually: needs administrator rights).
    /// </summary>
    public static string? RestartAudio()
    {
        var stop = RunSc("stop", "Audiosrv");
        if (stop != null && !stop.Contains("1062"))   // 1062 = not started, fine, start it below
            return stop;
        return RunSc("start", "Audiosrv");
    }

    /// <summary>
    /// The Win+Ctrl+Shift+B sequence (restart the graphics driver) as key presses and releases,
    /// modifiers first down and last up. Pure, so the order is unit-tested.
    /// </summary>
    internal static (ushort Vk, bool Up, bool Extended)[] GraphicsDriverKeys() =>
    [
        (0x5B, false, true),    // Win down (extended key)
        (0x11, false, false),   // Ctrl down
        (0x10, false, false),   // Shift down
        (0x42, false, false),   // B down
        (0x42, true, false),    // B up
        (0x10, true, false),    // Shift up
        (0x11, true, false),    // Ctrl up
        (0x5B, true, true),     // Win up
    ];

    /// <summary>
    /// Restart the graphics driver the Windows way: send Win+Ctrl+Shift+B. The screen blinks for a
    /// second; the UI warns first and asks for a second press. False when Windows refused the input.
    /// </summary>
    public static bool RestartGraphicsDriver()
    {
        try
        {
            var keys = GraphicsDriverKeys();
            var inputs = new INPUT[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                inputs[i].type = 1;   // INPUT_KEYBOARD
                inputs[i].ki.wVk = keys[i].Vk;
                inputs[i].ki.dwFlags = (keys[i].Up ? 0x0002u : 0u) | (keys[i].Extended ? 0x0001u : 0u);
            }
            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>()) == inputs.Length;
        }
        catch (Exception e) { Log.Write("restart graphics driver: " + e.Message); return false; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public KEYBDINPUT ki; public uint pad1, pad2; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk, wScan;
        public uint dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    private static string? RunSc(string verb, string service)
    {
        try
        {
            var psi = new ProcessStartInfo("sc.exe", $"{verb} {service}")
            {
                UseShellExecute = false, RedirectStandardOutput = true,
                RedirectStandardError = true, CreateNoWindow = true,
            };
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("sc.exe did not start");
            var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            if (output.Contains("FAILED 5") || output.Contains("Access is denied"))
                return L.T("Windows отказала: перезапуск службы звука требует прав администратора.");
            if (output.Contains("FAILED"))
            {
                var line = output.Split('\n').FirstOrDefault(l => l.Contains("FAILED"))?.Trim();
                return L.F("Служба звука не перезапустилась ({0}).", line ?? "?");
            }
            return null;
        }
        catch (Exception e)
        {
            Log.Write("restart audio: " + e.Message);
            return L.T("Не получилось перезапустить службу звука.");
        }
    }
}

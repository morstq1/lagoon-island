using System.Diagnostics;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Громкость и яркость экрана (Linux-порт MainWindow.Levels.cs): пока что-то меняется
/// (клавиши, микшер, колесо гарнитуры), рядом с островом показывается маленькая пилюля уровня.
/// Windows: NAudio OnVolumeNotification + IOCTL яркости. Linux: `pactl subscribe` +
/// опрос pactl (PipeWire/PulseAudio) и /sys/class/backlight.
/// </summary>
public partial class MainWindow
{
    private float _volumeWas = -1;
    private bool _muteWas;
    private string _volumeProblem = "";
    private Process? _pactlSubscribe;
    private bool _volumeBusy;

    /// <summary>Каждые несколько секунд: следим за выходом по умолчанию и слушаем его громкость.</summary>
    private void WatchVolumeDevice()
    {
        if (!_settings.ShowLevels || _demoMedia != null) return;
        EnsurePactlSubscribe();
        PollVolume(first: _volumeWas < 0);
    }

    private void EnsurePactlSubscribe()
    {
        if (_pactlSubscribe is { HasExited: false }) return;
        try
        {
            _pactlSubscribe = Process.Start(new ProcessStartInfo("pactl", "subscribe")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (_pactlSubscribe == null) return;
            var proc = _pactlSubscribe;
            _ = Task.Run(async () =>
            {
                try
                {
                    while (await proc.StandardOutput.ReadLineAsync() is { } line)
                    {
                        if (line.Contains("sink") || line.Contains("server"))
                            Avalonia.Threading.Dispatcher.UIThread.Post(() => PollVolume(first: false));
                    }
                }
                catch { /* pactl ушёл — опрос в WatchVolumeDevice остаётся запасным путём */ }
            });
        }
        catch (Exception e)
        {
            if (_volumeProblem != e.Message) Log.Write("levels: pactl subscribe: " + e.Message);
            _volumeProblem = e.Message;
        }
    }

    private void PollVolume(bool first)
    {
        if (_volumeBusy || !_settings.ShowLevels) return;
        _volumeBusy = true;
        Task.Run(() =>
        {
            try
            {
                string volOut = RunCapture("pactl", "get-sink-volume @DEFAULT_SINK@");
                string muteOut = RunCapture("pactl", "get-sink-mute @DEFAULT_SINK@");
                // "Volume: front-left: 65536 / 100% / 0.00 dB, ..."
                var m = System.Text.RegularExpressions.Regex.Match(volOut, @"(\d+)%");
                if (!m.Success) return;
                float vol = int.Parse(m.Groups[1].Value) / 100f;
                bool mute = muteOut.Contains("yes", StringComparison.OrdinalIgnoreCase);
                Avalonia.Threading.Dispatcher.UIThread.Post(() => OnVolumeLinux(vol, mute, first));
            }
            catch (Exception e)
            {
                if (_volumeProblem != e.Message) Log.Write("levels: no default output device: " + e.Message);
                _volumeProblem = e.Message;
            }
            finally { _volumeBusy = false; }
        });
    }

    private static string RunCapture(string file, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(file, args)
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        }) ?? throw new InvalidOperationException(file + " не запустился");
        // read with a deadline: ReadToEnd first would wait forever on a hung pactl
        var read = p.StandardOutput.ReadToEndAsync();
        if (!read.Wait(3000)) { try { p.Kill(true); } catch { } return ""; }
        p.WaitForExit(1000);
        return read.Result;
    }

    private void OnVolumeLinux(float vol, bool mute, bool first)
    {
        if (!_settings.ShowLevels) return;
        if (first || _volumeWas < 0) { _volumeWas = vol; _muteWas = mute; return; }
        if (Math.Abs(vol - _volumeWas) < 0.004 && mute == _muteWas) return;
        _volumeWas = vol;
        _muteWas = mute;
        ShowLevel(mute || vol < 0.005 ? "\uE74F" : vol < 0.34 ? "\uE993" : vol < 0.67 ? "\uE994" : "\uE995",
                  mute ? L.T("Звук выключен") : L.T("Громкость"), mute ? 0 : vol, "volume");
    }

    private void ShowLevel(string glyph, string title, double level, string kind) =>
        ShowKeyPill(glyph, title, $"{Math.Round(level * 100):0}%", null, level, kind);

    // ------------------------------------------------------------------ яркость экрана (ноутбуки)

    private bool _noLcd;
    private int _brightnessWas = -1;
    private bool _brightnessBusy;
    private string? _backlightDir;

    /// <summary>Яркость встроенного экрана 0…100 или -1 (у внешнего монитора спрашивать некого).</summary>
    private int ReadBrightness()
    {
        if (_noLcd) return -1;
        try
        {
            _backlightDir ??= Directory.GetDirectories("/sys/class/backlight").FirstOrDefault();
            if (_backlightDir == null) { _noLcd = true; return -1; }
            int cur = int.Parse(File.ReadAllText(System.IO.Path.Combine(_backlightDir, "brightness")).Trim());
            int max = int.Parse(File.ReadAllText(System.IO.Path.Combine(_backlightDir, "max_brightness")).Trim());
            return max > 0 ? (int)Math.Round(cur * 100.0 / max) : -1;
        }
        catch { _noLcd = true; return -1; }
    }

    private void WatchBrightness()
    {
        if (!_settings.ShowLevels || _noLcd || _demoMedia != null || _brightnessBusy) return;
        _brightnessBusy = true;
        Task.Run(ReadBrightness).ContinueWith(t =>
        {
            _brightnessBusy = false;
            if (t.IsFaulted || t.Result < 0 || !_settings.ShowLevels) return;
            int b = t.Result;
            if (_brightnessWas >= 0 && b != _brightnessWas) ShowLevel("\uE706", L.T("Яркость"), b / 100.0, "brightness");
            _brightnessWas = b;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }
}

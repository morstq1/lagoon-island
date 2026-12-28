using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// System tab → sound output: every output device (speakers, headphones, a monitor) as a
/// chip, the current default sink marked, one click switches. Sinks only — the microphone
/// is never enumerated here. Listing and switching run in the background (pactl/wpctl must
/// not stutter the island); see <see cref="AudioOutput"/> for how the default is set and verified.
/// </summary>
public partial class MainWindow
{
    private string _outputKey = "";
    private long _outputAt;
    private bool _outputBusy, _outputSwitching;

    /// <summary>While the System tab is open, at most every three seconds (or at once when forced,
    /// e.g. right after a switch): a headset plugged in shows up by itself.</summary>
    private void RefreshAudioOutput(bool force = false)
    {
        long now = Environment.TickCount64;
        if (_outputBusy || _outputSwitching) return;
        if (!force && now - _outputAt < 3000) return;
        _outputAt = now;
        _outputBusy = true;
        _ = Task.Run(() => _demoMedia != null
                ? new List<AudioOutput.Device>   // screenshots show nobody's real devices
                    { new("demo-speakers", L.T("Колонки"), true), new("demo-headphones", L.T("Наушники"), false) }
                : AudioOutput.List())
            .ContinueWith(t =>
            {
                _outputBusy = false;
                if (!t.IsFaulted) RenderAudioOutput(t.Result);
            }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void RenderAudioOutput(List<AudioOutput.Device> devices)
    {
        var key = string.Join("|", devices.Select(d => d.Id + (d.IsDefault ? "*" : "") + d.Name));
        if (key == _outputKey) return;
        _outputKey = key;
        OutputDevices.Children.Clear();
        foreach (var device in devices)
        {
            var label = new TextBlock
            {
                Text = (device.IsDefault ? "✓ " : "") + device.Name,
                MaxWidth = 270, TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var chip = Tip(new Button
            {
                Theme = (Avalonia.Styling.ControlTheme)this.FindResource(device.IsDefault ? "AccentPill" : "ToolChip"),
                Content = label, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 6, 6),
            }, device.Name);
            var chosen = device;
            chip.Click += (_, _) => SwitchAudioOutput(chosen);
            OutputDevices.Children.Add(chip);
        }
        OutputStatus.Text = devices.Count switch
        {
            0 => AudioOutput.ToolHint is { Length: > 0 } hint ? hint
                : L.T("PipeWire/PulseAudio не видит активных устройств вывода."),
            1 => L.T("Только одно устройство вывода — переключать не на что."),
            _ => L.T("Нажмите устройство — звук сразу пойдёт через него."),
        };
        Remeasure();
    }

    /// <summary>One click on a device chip (or «наушники»/«колонки» in Alt+Space).</summary>
    private void SwitchAudioOutput(AudioOutput.Device device)
    {
        if (device.IsDefault)
        {
            ShowToast("", L.T("Вывод звука"), L.F("Уже выбрано: {0}", device.Name));
            return;
        }
        if (_demoMedia != null || _outputSwitching) return;
        _outputSwitching = true;
        _ = Task.Run(() => AudioOutput.SetDefault(device.Id)).ContinueWith(t =>
        {
            _outputSwitching = false;
            var (ok, error) = t.IsFaulted ? (false, t.Exception?.InnerException?.GetType().Name ?? "") : t.Result;
            if (ok)
                ShowToast("", L.T("Вывод звука"), device.Name);
            else
                ShowToast("", L.T("Не удалось переключить вывод звука"),
                    L.F("PipeWire/PulseAudio отказал ({0}). Прежнее устройство осталось выбранным.", error), ms: 5000, keep: true);
            _outputKey = "";   // the mark must move (or honestly stay) right away
            RefreshAudioOutput(force: true);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>Alt+Space «наушники» / «колонки»: switch to the matching output by name, or open
    /// the System tab with the list when no device name matches.</summary>
    private void SwitchAudioKind(AudioOutput.Kind kind)
    {
        if (_outputSwitching) return;
        _ = Task.Run(AudioOutput.List).ContinueWith(t =>
        {
            var device = t.IsFaulted ? null : AudioOutput.PickByKind(t.Result, kind);
            if (device != null) { SwitchAudioOutput(device); return; }
            ShowToast("", L.T("Вывод звука"),
                kind == AudioOutput.Kind.Headphones
                    ? L.T("Не нашёл наушники среди устройств вывода")
                    : L.T("Не нашёл колонки среди устройств вывода"),
                () => OpenTab(TabSystem), ms: 5000, keep: true);
            OpenTab(TabSystem);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    // ------------------------------------------------------------------ temperatures and fans

    private long _sensorsAt;
    private bool _sensorsBusy;

    /// <summary>
    /// CPU/GPU heat and fans, only while the System tab is open (this is called from
    /// RefreshSystemAsync), in the background, at most every three seconds. What no sensor
    /// reports is said plainly ("нет данных") — never a fake number, never a zero.
    /// See <see cref="ThermalSensors"/> and <see cref="GpuSensor"/> for the sources.
    /// </summary>
    private void RefreshSensors()
    {
        long now = Environment.TickCount64;
        if (_sensorsBusy || now - _sensorsAt < 3000) return;
        _sensorsAt = now;
        _sensorsBusy = true;
        _ = Task.Run(() => _demoMedia != null
                ? (new ThermalSensors.Reading(58, true, 900), new GpuSensor.Reading(61, 1200, null))   // screenshots: calm made-up numbers
                : (ThermalSensors.Read(), GpuSensor.Read()))
            .ContinueWith(t =>
            {
                _sensorsBusy = false;
                if (t.IsFaulted) return;
                var (cpu, gpu) = t.Result;
                string cpuText = cpu switch
                {
                    { CpuTemperature: { } temp, FanRpm: { } fan } => L.F("{0:0} °C · вентилятор {1} об/мин", temp, fan),
                    { CpuTemperature: { } temp, CpuIsPackage: false } => L.F("Самое горячее ядро: {0:0} °C", temp),
                    { CpuTemperature: { } temp } => L.F("{0:0} °C", temp),
                    { FanRpm: { } fan } => L.F("Вентилятор: {0} об/мин · температура: нет данных", fan),
                    _ => L.T("Температура и вентилятор: нет данных (датчик не отдаёт)"),
                };
                string gpuText = gpu switch
                {
                    { Temperature: { } temp, FanRpm: { } fan } => L.F("{0:0} °C · вентилятор {1} об/мин", temp, fan),
                    { Temperature: { } temp, FanPercent: { } pct } => L.F("{0:0} °C · вентилятор {1}%", temp, pct),
                    { Temperature: { } temp } => L.F("{0:0} °C", temp),
                    { FanRpm: { } fan } => L.F("Вентилятор: {0} об/мин", fan),
                    _ => L.T("Температура и вентилятор: нет данных (драйвер не отдаёт)"),
                };
                if (CpuSensorText.Text == cpuText && GpuSensorText.Text == gpuText) return;
                CpuSensorText.Text = cpuText;
                GpuSensorText.Text = gpuText;
                Remeasure();
            }, TaskScheduler.FromCurrentSynchronizationContext());
    }
}

using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The script line (3.1.0) — Lagoon's honest take on plugins: scripts from the user's
/// scripts folder (%AppData%\Lagoon\scripts) or added by hand print one line to stdout
/// and the island shows it — in Settings → Скрипт and, if chosen, in the folded pill.
/// Each script runs on its own interval, off the UI thread, with a hard timeout; a hung
/// or chatty script can neither freeze the island nor flood it.
/// </summary>
public partial class MainWindow
{
    private static string ScriptsFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lagoon", "scripts");

    private readonly Dictionary<string, string?> _scriptLines = [];
    private readonly Dictionary<string, DateTime> _scriptDue = [];
    private readonly HashSet<string> _scriptRunning = [];
    private DispatcherTimer? _scriptTimer;
    private StackPanel? _scriptListHost;
    private CheckBox? _scriptPillSwitch;
    private bool _scriptBuilt;

    /// <summary>The line the pill shows: the first enabled script that printed something.</summary>
    private string? ScriptPillLine =>
        _settings.ScriptInPill
            ? _settings.Scripts.Where(s => s.Enabled)
                .Select(s => _scriptLines.GetValueOrDefault(s.Path))
                .FirstOrDefault(l => !string.IsNullOrEmpty(l))
            : null;

    private void InitScripts()
    {
        if (_scriptTimer != null) return;
        try { Directory.CreateDirectory(ScriptsFolder); } catch { /* the section explains itself */ }
        DiscoverScripts();
        _scriptTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _scriptTimer.Tick += (_, _) => ScriptTick();
        _scriptTimer.Start();
        ScriptTick();
    }

    /// <summary>Files in the scripts folder join the list (enabled; the user put them there).</summary>
    private void DiscoverScripts()
    {
        try
        {
            if (!Directory.Exists(ScriptsFolder)) return;
            bool changed = false;
            foreach (var file in Directory.EnumerateFiles(ScriptsFolder).Where(ScriptLine.IsScriptFile))
            {
                if (_settings.Scripts.Any(s => string.Equals(s.Path, file, StringComparison.OrdinalIgnoreCase))) continue;
                _settings.Scripts.Add(new ScriptItem { Path = file, IntervalSec = 30, Enabled = true });
                changed = true;
            }
            if (changed && !Settings.ReadOnly) _settings.Save();
        }
        catch (Exception ex) { Log.Write("scripts discover: " + ex.GetType().Name); }
    }

    private void ScriptTick()
    {
        if (Settings.Safe) return;
        var now = DateTime.Now;
        foreach (var script in _settings.Scripts.Where(s => s.Enabled).ToList())
        {
            if (_scriptRunning.Contains(script.Path)) continue;
            if (_scriptDue.TryGetValue(script.Path, out var due) && now < due) continue;
            _scriptDue[script.Path] = now.AddSeconds(ScriptLine.ClampInterval(script.IntervalSec));
            _ = RunScriptAsync(script);
        }
    }

    private async Task RunScriptAsync(ScriptItem script)
    {
        _scriptRunning.Add(script.Path);
        string? line = null;
        try
        {
            if (File.Exists(script.Path))
            {
                using var proc = new Process { StartInfo = ScriptLine.StartInfo(script.Path) };
                proc.Start();
                var read = proc.StandardOutput.ReadToEndAsync();
                _ = proc.StandardError.ReadToEndAsync();   // drained, never shown
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try
                {
                    await proc.WaitForExitAsync(timeout.Token);
                    line = ScriptLine.Parse(await read.WaitAsync(TimeSpan.FromSeconds(1)));
                }
                catch (OperationCanceledException)
                {
                    try { proc.Kill(entireProcessTree: true); } catch { /* already gone */ }
                    Log.Write($"script {script.Name}: timed out, killed");
                }
                catch (TimeoutException) { /* a child still holds stdout: no line this time */ }
            }
        }
        catch (Exception ex) { Log.Write($"script {script.Name}: {ex.GetType().Name}"); }
        finally { _scriptRunning.Remove(script.Path); }

        if (_scriptLines.GetValueOrDefault(script.Path) != line)
        {
            _scriptLines[script.Path] = line;
            RefreshScriptPage();
            UpdateLive();   // the pill picks the new line up at once
        }
    }

    // ------------------------------------------------------------------ Settings → Скрипт

    private void BuildScriptPage()
    {
        if (_scriptBuilt) return;
        _scriptBuilt = true;
        InitScripts();

        var add = new Button
        {
            Style = (Style)FindResource("AccentPill"), Content = L.T("Добавить скрипт…"),
            Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0),
        };
        add.Click += (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = L.T("Скрипт для острова"),
                Filter = L.T("Скрипты и программы") + "|*.bat;*.cmd;*.ps1;*.py;*.exe;*.com|" + L.T("Все файлы") + "|*.*",
            };
            if (dlg.ShowDialog(this) != true) return;
            if (!_settings.Scripts.Any(s => string.Equals(s.Path, dlg.FileName, StringComparison.OrdinalIgnoreCase)))
            {
                _settings.Scripts.Add(new ScriptItem { Path = dlg.FileName, IntervalSec = 30, Enabled = true });
                _settings.Save();
            }
            _scriptDue.Remove(dlg.FileName);   // run it now, show the line
            ScriptTick();
            RefreshScriptPage();
        };
        var folder = new Button
        {
            Style = (Style)FindResource("GhostPill"), Content = L.T("Папка скриптов"),
            Padding = new Thickness(12, 7, 12, 7),
            ToolTip = ScriptsFolder,
        };
        folder.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(ScriptsFolder);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{ScriptsFolder}\"") { UseShellExecute = true });
            }
            catch (Exception ex) { ShowToast("", L.T("Не получилось"), ex.Message); }
        };
        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(add);
        buttons.Children.Add(folder);

        _scriptPillSwitch = new CheckBox
        {
            Style = (Style)FindResource("Switch"), Content = L.T("Показывать строку в свёрнутом острове"),
            Margin = new Thickness(0, 8, 0, 0), IsChecked = _settings.ScriptInPill,
        };
        _scriptPillSwitch.Click += (_, _) =>
        {
            _settings.ScriptInPill = _scriptPillSwitch.IsChecked == true;
            _settings.Save();
            UpdateLive();
        };

        _scriptListHost = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        ScriptHost.Children.Add(SettingsTile(
            SettingsCaption(L.T("СКРИПТ-СТРОКА")),
            SettingsMuted(L.T("Свой скрипт печатает строку — остров её показывает. Положите .bat, .ps1, .py или программу в папку скриптов или добавьте файл: он будет запускаться по интервалу, а первая строка его вывода станет строкой острова. Это честный аналог плагинов: никакого чужого кода внутри Lagoon.")),
            buttons, _scriptPillSwitch, _scriptListHost));
        RefreshScriptPage();
    }

    private void RefreshScriptPage()
    {
        if (!_scriptBuilt || _scriptListHost == null) return;
        if (_scriptPillSwitch != null) _scriptPillSwitch.IsChecked = _settings.ScriptInPill;
        _scriptListHost.Children.Clear();
        if (_settings.Scripts.Count == 0)
        {
            _scriptListHost.Children.Add(SettingsMuted(L.T("Пока ни одного скрипта. Например, .bat с одной командой echo — и её текст появится на острове."), 0));
            return;
        }
        foreach (var script in _settings.Scripts.ToList())
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var remove = new Button
            {
                Style = (Style)FindResource("IconButton"), Content = "\uE74D", Width = 30, Height = 30,
                ToolTip = L.T("Убрать из списка (файл останется)"),
            };
            DockPanel.SetDock(remove, Dock.Right);
            remove.Click += (_, _) =>
            {
                _settings.Scripts.Remove(script);
                _scriptLines.Remove(script.Path);
                _settings.Save();
                RefreshScriptPage();
                UpdateLive();
            };
            row.Children.Add(remove);

            var interval = new ComboBox { Style = (Style)FindResource("SoftCombo"), Width = 118, Margin = new Thickness(8, 0, 0, 0) };
            foreach (var (sec, label) in new[] { (5, L.T("каждые 5 с")), (15, L.T("каждые 15 с")), (30, L.T("каждые 30 с")), (60, L.T("каждую минуту")), (300, L.T("каждые 5 мин")) })
                interval.Items.Add(new ComboBoxItem { Content = label, Tag = sec });
            interval.SelectedItem = interval.Items.Cast<ComboBoxItem>()
                .OrderBy(i => Math.Abs((int)i.Tag - script.IntervalSec)).First();
            DockPanel.SetDock(interval, Dock.Right);
            interval.SelectionChanged += (_, _) =>
            {
                if (interval.SelectedItem is ComboBoxItem item)
                {
                    script.IntervalSec = (int)item.Tag;
                    _settings.Save();
                    _scriptDue.Remove(script.Path);
                    ScriptTick();
                }
            };
            row.Children.Add(interval);

            var texts = new StackPanel();
            var toggle = new CheckBox
            {
                Style = (Style)FindResource("Switch"), Content = script.Name, IsChecked = script.Enabled,
                ToolTip = script.Path,
            };
            toggle.Click += (_, _) =>
            {
                script.Enabled = toggle.IsChecked == true;
                _settings.Save();
                if (script.Enabled) { _scriptDue.Remove(script.Path); ScriptTick(); }
                RefreshScriptPage();
                UpdateLive();
            };
            texts.Children.Add(toggle);
            string? line = _scriptLines.GetValueOrDefault(script.Path);
            texts.Children.Add(SettingsMuted(
                !File.Exists(script.Path) ? L.T("Файл не найден")
                : line != null ? "«" + line + "»"
                : script.Enabled ? L.T("Ждёт первого запуска…") : L.T("Выключен"), 1));
            row.Children.Add(texts);
            _scriptListHost.Children.Add(row);
        }
    }
}

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// 3.1.0: look profiles («образы») with auto-switching, Alt+click on a pill part
/// opens that part's settings (clock font, cover shape, island shape, frame),
/// CLI commands from a second launch, a timer side-pill beside the music,
/// hiding message text, desktop snow, the script line, brightness control and
/// the Axel Keys settings section. Built in code like Settings300, same tiles.
/// Design: Apple-style restraint — one idea per tile, springy press feedback
/// comes from the existing controls, nothing new animates on its own.
/// </summary>
public partial class MainWindow
{
    private readonly List<Border> _profileCards = [];
    private CheckBox? _profileAutoSwitch;
    private TextBlock? _profileStatus;
    private string _scriptLineText = "";
    private TextBlock? _scriptStatus;
    private readonly DispatcherTimer _scriptTimer = new();
    private int _scriptNext;
    private bool _scriptBusy;
    private Window? _snowWindow;
    private Views.DesktopSnowView? _snowView;
    private readonly DispatcherTimer _snowTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private Border? _timerPill;
    private TextBlock? _timerPillText;
    private bool _timerPillShown;
    private Views.Scrubber? _brightnessSlider;
    private TextBlock? _brightnessStatus;
    private bool _brightness310Busy, _brightnessLoading;
    private long _brightnessTouchedAt;

    // ------------------------------------------------------------------ runtime init

    private void Init310()
    {
        ApplyPartLook();
        // CLI commands from a second launch (desktop hotkeys, GNOME Wayland included)
        Cli.StartServer((name, arg) =>
            Dispatcher.UIThread.BeginInvoke(() => ExecuteCli(name, arg)));
        if (Program.PendingCli is { } pending)
            Dispatcher.UIThread.BeginInvoke(async () =>
            {
                await Task.Delay(400);
                ExecuteCli(pending.Name, pending.Arg);
            }, DispatcherPriority.Background);
        // Alt+click on a part of the folded pill opens that part's settings
        Island.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent,
            (object? _, Avalonia.Input.PointerPressedEventArgs e) =>
            {
                if (!e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Alt)) return;
                string part;
                if (_mode == Mode.Compact)
                {
                    part = PartAt(e.GetPosition(CompactView));
                }
                else
                {
                    // Hover usually expands the pill before the click lands, so
                    // Alt+click on the expanded header works too: clock and
                    // character sit at the right, the rest is the island itself.
                    var p = e.GetPosition(Island);
                    if (p.Y > 58) return;
                    part = p.X > Island.Bounds.Width - 240 ? "clock" : "island";
                }
                e.Handled = true;
                OpenPartSettings(part);
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _scriptTimer.Tick += async (_, _) => await RunScriptLineAsync();
        ApplyScriptLine();
        _snowTimer.Tick += (_, _) => SnowTick();
        ApplyDesktopSnow();
        InitBrightnessControl();
        ProfileAutoTick(force: true);
    }

    private string PartAt(Point p)
    {
        bool In(FrameworkElement el)
        {
            if (!el.IsVisible || el.Bounds.Width < 1) return false;
            var tl = el.TranslatePointDip(new Point(0, 0), CompactView);
            return p.X >= tl.X - 4 && p.X <= tl.X + el.Bounds.Width + 4
                && p.Y >= tl.Y - 6 && p.Y <= tl.Y + el.Bounds.Height + 6;
        }
        if (In(MiniArt)) return "cover";
        if (In(Character) || In(Eyes)) return "character";
        if (In(CompactWeather)) return "weather";
        if (In(CompactTime)) return "clock";
        return "island";
    }

    private void OpenPartSettings(string part)
    {
        OpenTab(TabSettings);
        string section = part switch
        {
            "character" => "Персонаж",
            "island" => "Внешний вид",
            _ => "Части острова",   // clock, cover, weather live there
        };
        Dispatcher.UIThread.BeginInvoke(() =>
        {
            foreach (var nav in SettingsNav.Children.OfType<RadioButton>())
                if ((nav.Content as string) == L.T(section)) { nav.IsChecked = true; nav.BringIntoView(); break; }
        }, DispatcherPriority.Background);
    }

    // ------------------------------------------------------------------ CLI execution

    private void ExecuteCli(string name, string arg)
    {
        switch (name)
        {
            case "--toggle":
                if (_hidden) ShowIsland();
                else if (_mode == Mode.Compact) Expand();
                else { _pinnedOpen = false; SetMode(Mode.Compact); }
                break;
            case "--show": ShowIsland(); break;
            case "--hide": HideIsland(animate: true); break;
            case "--expand": if (_hidden) ShowIsland(); Expand(); Activate(); break;
            case "--fold": _pinnedOpen = false; SetMode(Mode.Compact); break;
            case "--command": OpenCommandBar(); break;
            case "--settings": OpenTab(TabSettings); break;
            case "--screenshot": _ = RunAction(arg == "full" ? "full" : "region"); break;
            case "--timer":
                if (Cli.ParseTimer(arg) is { } span) StartQuickTimer(span);
                else ShowToast("", L.T("Таймер"), L.T("Укажите время: lagoon --timer 10 (минуты), 90s или 1h"));
                break;
            case "--pomodoro": _timer.SetKind(TimerKind.Pomodoro); _timer.Start(); RenderTimer(); break;
            case "--stopwatch": _timer.SetKind(TimerKind.Stopwatch); _timer.Start(); RenderTimer(); break;
            case "--theme": ToggleTheme(); break;
            case "--profile":
                if (Profiles.ById(arg) != null) { _settings.ProfileAuto = false; ApplyProfile(arg); }
                break;
            case "--snow":
                _settings.DesktopSnow = !_settings.DesktopSnow;
                _settings.Save();
                ApplyDesktopSnow();
                break;
            case "--tab":
                var tab = arg.ToLowerInvariant() switch
                {
                    "home" => TabHome, "music" => TabMusic, "weather" => TabWeather,
                    "chat" => TabChat, "timer" => TabTimer, "clip" => TabClip,
                    "files" => TabFiles, "notes" => TabNotes, "passwords" => TabPasswords,
                    "calendar" => TabCalendar, "system" => TabSystem,
                    "smarthome" => TabSmartHome, "widgets" => TabWidgets,
                    "settings" => TabSettings, _ => null,
                };
                if (tab != null) OpenTab(tab);
                break;
            case "--quit": _allowClose = true; Close(); break;
        }
    }

    // ------------------------------------------------------------------ profiles

    private void ApplyProfile(string id)
    {
        var profile = Profiles.ById(id);
        if (profile == null) return;
        _settings.ProfileId = id;
        _settings.ClockFont = profile.ClockFont;
        _settings.IslandShape = profile.IslandShape;
        _settings.CoverShape = profile.CoverShape;
        _settings.BorderColor = profile.BorderColor;
        _settings.BorderWidth = profile.BorderWidth;
        _settings.Character = profile.Character;
        Character.Kind = profile.Character;
        var theme = BuiltInThemes.FirstOrDefault(t => t.Id == profile.ThemeId);
        if (theme != null) ApplyThemePreset(theme);   // saves, applies scene/glass/aura
        _settings.Save();
        ApplyPartLook();
        HighlightCharacter();
        RefreshProfileCards();
        Kick(4);
    }

    /// <summary>Once a second (AtmosphereTick): the profile follows fullscreen / clock.</summary>
    private void ProfileAutoTick(bool force = false)
    {
        if (!_settings.ProfileAuto || Settings.ReadOnly || _demoMedia != null) return;
        var want = Profiles.AutoId(DateTime.Now, _fullscreenFront);
        if (force || want != _settings.ProfileId) ApplyProfile(want);
    }

    private void RefreshProfileCards()
    {
        foreach (var card in _profileCards)
        {
            bool on = (string)card.Tag == _settings.ProfileId;
            if (on) card.SetResourceReference(Border.BorderBrushProperty, "Accent");
            else card.BorderBrush = Brushes.Transparent;
        }
        if (_profileAutoSwitch != null) _profileAutoSwitch.IsChecked = _settings.ProfileAuto;
        if (_profileStatus != null)
            _profileStatus.Text = _settings.ProfileAuto
                ? L.F("Автоматически: сейчас «{0}». Полноэкранная программа — Игра, будни 9–18 — Работа, после 19 — Вечер.",
                    L.T(Profiles.ById(_settings.ProfileId)?.Name ?? "Обычный"))
                : L.T("Образ выбран вручную и сам не переключается.");
    }

    // ------------------------------------------------------------------ part look

    /// <summary>Clock font, cover shape, island frame — applied at once, safe any time.</summary>
    private void ApplyPartLook()
    {
        var clock = _settings.ClockFont.Length > 0
            ? new FontFamily(_settings.ClockFont + ", Inter, DejaVu Sans, sans-serif")
            : new FontFamily("Inter, Segoe UI Variable Text, Segoe UI, DejaVu Sans, sans-serif");
        CompactTime.FontFamily = clock;
        ExpandedTime.FontFamily = clock;

        foreach (var (art, rounded) in new[] { (MiniArt, 7.0), (HomeArt, 9.0), (BarArt, 11.0) })
        {
            double half = Math.Min(art.Width, art.Height) / 2;
            art.CornerRadius = new CornerRadius(_settings.CoverShape == "rounded" ? rounded : half);
            // a disc gets a dark rim and a centre hole look; a circle is just round
            art.BorderThickness = new Thickness(_settings.CoverShape == "disc" ? 2.5 : 0);
            art.BorderBrush = new SolidColorBrush(Color.FromArgb(0xCC, 0x10, 0x10, 0x12));
        }
        UpdateShape(false);
        UpdateGlassFill();
    }

    /// <summary>Island outline factor for Radius(): capsule keeps the user's roundness,
    /// soft is gentler, strict is nearly square-cornered.</summary>
    private double IslandShapeFactor => _settings.IslandShape switch
    {
        "soft" => 0.55,
        "strict" => 0.22,
        _ => 1.0,
    };
}

// (settings sections, snow, script line, brightness and the timer side-pill
//  live in MainWindow.310.Settings.cs / MainWindow.310.Live.cs)

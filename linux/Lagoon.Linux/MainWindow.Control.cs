using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Control centre (top of the System page): Wi-Fi, Bluetooth, airplane, VPN, clean desktop and power,
/// and, with the apps row on Home, lets the island stand in for the desktop clutter.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _controlTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly Dictionary<string, (Border Circle, TextBlock Sub, Color On)> _toggles = [];
    private bool _controlBusy;
    /// <summary>The Windows VPN profile connected at the last refresh (for the tile's menu).</summary>
    private string? _vpnConnected;
    private bool _vpnUiLoading;
    private int _vpnSettingsSeq;

    /// <summary>One row of the VPN-app list in Settings: "" name and path = Auto.</summary>
    public sealed record VpnAppOption(string Name, string Path, string Display);
    /// <summary>One row of the Windows-profile (server) list in Settings: "" = the first profile.</summary>
    public sealed record VpnProfileOption(string Name, string Display);

    /// <summary>Everything the VPN tile needs to know, gathered off the UI thread.</summary>
    private sealed record VpnState(List<string> Profiles, string? Connected, VpnSelection.Pick Pick,
                                   bool Manual, string ChosenDisplay, string? Profile, bool ProfileFellBack, string ChosenProfile)
    {
        public VpnSelection.Mode Mode => VpnSelection.EffectiveMode(Manual, Pick.FellBack, Profiles.Count, Pick.App != null);
    }
    /// <summary>Demo / recording: made-up states, and clicks never touch the real radios, VPN or power.</summary>
    private readonly Dictionary<string, bool> _demoToggles = new() { ["wifi"] = true, ["bt"] = true, ["air"] = false, ["vpn"] = false, ["clean"] = false };

    private void InitControlCenter()
    {
        AddToggle("wifi", "", L.T("Wi‑Fi"), Color.FromRgb(0x0A, 0x84, 0xFF), async () => await ToggleRadio(RadioKind.WiFi));
        AddToggle("bt", "", "Bluetooth", Color.FromRgb(0x0A, 0x84, 0xFF), async () => await ToggleRadio(RadioKind.Bluetooth));
        AddToggle("air", "", L.T("Режим полёта"), Color.FromRgb(0xFF, 0x9F, 0x0A), async () =>
        {
            var on = await ControlCenter.AirplaneAsync();
            if (on != null) await ControlCenter.SetAirplaneAsync(!on.Value);
        });
        AddToggle("vpn", "", "VPN", Color.FromRgb(0x30, 0xD1, 0x58), ToggleVpn);
        var vpnMenu = new ContextMenu();
        _toggles["vpn"].Circle.ContextMenu = vpnMenu;
        vpnMenu.Opening += (_, _) => BuildVpnMenu(vpnMenu);
        AddToggle("clean", "", L.T("Чистый стол"), Color.FromRgb(0xBF, 0x5A, 0xF2), () =>
        {
            SetCleanDesktop(!_settings.CleanDesktop);
            return Task.CompletedTask;
        });
        AddToggle("speed", "\uE701", L.T("Скорость"), Color.FromRgb(0x64, 0xD2, 0xFF),
            async () => await RunSpeedTestAsync());

        AddPower("", L.T("Блокировка"), () => Native.LockWorkStation());
        AddPower("", L.T("Сон"), ControlCenter.Sleep);
        AddPower("", L.T("Перезагрузка"), async () => { if (await ConfirmPower(L.T("Перезагрузить компьютер?"))) ControlCenter.Restart(); });
        AddPower("", L.T("Выключение"), async () => { if (await ConfirmPower(L.T("Выключить компьютер?"))) ControlCenter.ShutDown(); });

        _controlTimer.Tick += async (_, _) => await Measure("control", RefreshControlsAsync);
        PropertyChanged += (_, _e) => { if (_e.Property == Avalonia.Visual.IsVisibleProperty) UpdateControlTimer(); };
        SystemPage.PropertyChanged += (_, _e) => { if (_e.Property != Avalonia.Visual.IsVisibleProperty) return; UpdateControlTimer(); };

        if (_settings.CleanDesktop && !IsToolRun) CleanDesktop.Apply(true, _settings.TaskbarWasAutoHide, _settings.IconsWereVisible);
    }

    private void UpdateControlTimer()
    {
        if (SystemPage.IsVisible) { _controlTimer.Start(); _ = RefreshControlsAsync(); }
        else _controlTimer.Stop();
    }

    private async Task<bool> ConfirmPower(string question) =>
        await MessageBox.ShowAsync(this, question, "Lagoon", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void AddToggle(string id, string glyph, string label, Color on, Func<Task> click)
    {
        var icon = new TextBlock
        {
            Text = glyph, FontFamily = (FontFamily)this.FindResource("IconFont"), FontSize = 15,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var circle = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Child = icon, Cursor = Cursors.Hand };
        circle.SetResourceReference(Border.BackgroundProperty, "TileBgHover");
        icon.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        var name = new TextBlock { Text = label, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
        var sub = new TextBlock
        {
            FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 88,
        };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "Fg3");
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(circle);
        stack.Children.Add(name);
        stack.Children.Add(sub);
        circle.PointerReleased += async (_, _) =>
        {
            // the speed check takes seconds and must not lock the other tiles
            if (_controlBusy && id != "speed") return;
            if (id != "speed") _controlBusy = true;
            Squeeze(circle);
            if (Settings.ReadOnly)
            {
                if (_demoToggles.TryGetValue(id, out var was)) _demoToggles[id] = !was;
                _controlBusy = false;
                await RefreshControlsAsync();
                return;
            }
            try { await click(); }
            catch (Exception e) { Log.Write($"control {id}: {e.Message}"); }
            finally { if (id != "speed") _controlBusy = false; }
            await RefreshControlsAsync();
        };
        ControlTiles.Children.Add(stack);
        _toggles[id] = (circle, sub, on);
    }

    private void AddPower(string glyph, string label, Action click)
    {
        var b = new Button { Theme = (Avalonia.Styling.ControlTheme)this.FindResource("GhostPill"), Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0, 0, 6, 0) };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)this.FindResource("IconFont"), FontSize = 12, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        b.Content = content;
        b.Click += (_, _) => { if (!Settings.ReadOnly) click(); };
        PowerButtons.Children.Add(b);
    }

    private static void Squeeze(FrameworkElement e)
    {
        var s = new ScaleTransform(1, 1);
        e.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
        e.RenderTransform = s;
        var a = new DoubleAnimation(0.86, TimeSpan.FromMilliseconds(90)) { AutoReverse = true, EasingFunction = new QuadraticEase() };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    private void Paint(string id, bool? on, string sub)
    {
        if (!_toggles.TryGetValue(id, out var t)) return;
        if (on == true)
        {
            t.Circle.Background = new SolidColorBrush(t.On);
            ((TextBlock)t.Circle.Child).Foreground = Brushes.White;
        }
        else
        {
            t.Circle.SetResourceReference(Border.BackgroundProperty, "TileBgHover");
            ((TextBlock)t.Circle.Child).SetResourceReference(TextBlock.ForegroundProperty, on == null ? "Fg3" : "Fg");
        }
        t.Sub.Text = sub;
    }

    private async Task RefreshControlsAsync()
    {
        if (Settings.ReadOnly)
        {
            string OnOff(string id) => _demoToggles[id] ? L.T("вкл.") : L.T("выкл.");
            Paint("wifi", _demoToggles["wifi"], _demoToggles["wifi"] ? D("Дом 5G", "Home 5G") : L.T("выкл."));
            Paint("bt", _demoToggles["bt"], OnOff("bt"));
            Paint("air", _demoToggles["air"], OnOff("air"));
            Paint("vpn", _demoToggles["vpn"], _demoToggles["vpn"] ? D("Рабочий", "Work") : L.T("выкл."));
            Paint("clean", _demoToggles["clean"], OnOff("clean"));
            Paint("speed", true, "↓ " + SpeedTest.Format(87));
            BatteryLine.IsVisible = false;
            return;
        }
        var wifi = await ControlCenter.IsOnAsync(RadioKind.WiFi);
        var net = ControlCenter.NetworkName();
        Paint("wifi", wifi, wifi == null ? L.T("нет адаптера") : wifi == true ? net ?? L.T("не подключено") : L.T("выкл."));
        var bt = await ControlCenter.IsOnAsync(RadioKind.Bluetooth);
        Paint("bt", bt, bt == null ? L.T("нет адаптера") : bt == true ? L.T("вкл.") : L.T("выкл."));
        var air = await ControlCenter.AirplaneAsync();
        Paint("air", air, air == true ? L.T("вкл.") : L.T("выкл."));
        var vpn = await GetVpnStateAsync();
        _vpnConnected = vpn.Connected;
        string vpnSub = vpn.Mode switch
        {
            VpnSelection.Mode.App => vpn.Pick.App!.Name,
            VpnSelection.Mode.Profile => vpn.Connected ?? vpn.Profile!,
            _ => L.T("настроить"),
        };
        Paint("vpn", vpn.Connected != null, vpnSub);
        ToolTip.SetTip(_toggles["vpn"].Circle, vpn.Mode switch
        {
            VpnSelection.Mode.App when vpn.Pick.FellBack =>
                L.F("«{0}» не найдено — откроет {1}. Сервер выбирается в самом приложении.", vpn.ChosenDisplay, vpn.Pick.App!.Name),
            VpnSelection.Mode.App =>
                L.F("Откроет {0}. Сервер выбирается в самом приложении.", vpn.Pick.App!.Name),
            VpnSelection.Mode.Profile when vpn.Connected != null =>
                L.F("Отключит профиль «{0}». Правый клик — выбрать другой сервер.", vpn.Connected),
            VpnSelection.Mode.Profile when vpn.ProfileFellBack =>
                L.F("Профиль «{0}» не найден — плитка подключит {1}.", vpn.ChosenProfile, vpn.Profile),
            VpnSelection.Mode.Profile =>
                L.F("Подключит профиль «{0}». Правый клик — выбрать другой сервер.", vpn.Profile),
            _ => L.T("VPN-приложений не найдено — откроет настройки VPN Windows."),
        });
        Paint("clean", _settings.CleanDesktop, _settings.CleanDesktop ? L.T("вкл.") : L.T("выкл."));
        Paint("speed", _speedBusy || _speedSub.Length > 0, _speedSub.Length > 0 ? _speedSub : L.T("проверить"));

        _ = RefreshBrightness310Async();
        var battery = ControlCenter.Battery();
        BatteryLine.IsVisible = !(battery == null);
        if (battery is { } b)
            BatteryLine.Text = b.Charging ? L.F("Батарея {0}% · заряжается", b.Percent) : L.F("Батарея {0}%", b.Percent);
    }

    private async Task ToggleRadio(RadioKind kind)
    {
        var on = await ControlCenter.IsOnAsync(kind);
        if (on == null) { ShowToast("", L.T("Нет адаптера"), null); return; }
        if (!await ControlCenter.SetAsync(kind, !on.Value))
            ShowToast("", L.T("Windows не разрешил переключить"), L.T("Откройте «Параметры → Конфиденциальность → Радио»"));
    }

    /// <summary>Profiles, the connected one, the app pick and the profile pick — gathered off the UI thread.</summary>
    private async Task<VpnState> GetVpnStateAsync()
    {
        var name = _settings.VpnAppName;
        var path = _settings.VpnAppPath;
        var chosenProfile = _settings.VpnProfile;
        return await Task.Run(() =>
        {
            var profiles = ControlCenter.VpnProfiles();
            var connected = profiles.Count > 0 ? ControlCenter.ConnectedVpn() : null;
            var pick = ControlCenter.ChosenVpnApp(name, path);
            var (profile, profileFellBack) = VpnSelection.ChooseProfile(profiles, chosenProfile);
            var display = !string.IsNullOrWhiteSpace(name) ? name
                        : !string.IsNullOrWhiteSpace(path) ? VpnSelection.NameForPath(path) : "";
            return new VpnState(profiles, connected, pick,
                                !string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(path),
                                display, profile, profileFellBack, chosenProfile);
        });
    }

    private async Task ToggleVpn()
    {
        var vpn = await GetVpnStateAsync();
        switch (vpn.Mode)
        {
            case VpnSelection.Mode.App:
                // a hand-picked app (Sota, Happ…), or Auto's first found: open it — the server
                // is picked inside the app, the island cannot switch it from outside
                OpenVpnPick(vpn);
                break;
            case VpnSelection.Mode.Profile:
                if (vpn.Pick.FellBack)
                    ShowToast("", L.F("«{0}» не найдено — плитка работает как Авто", vpn.ChosenDisplay), null);
                if (vpn.Connected != null) await ControlCenter.DisconnectVpnAsync(vpn.Connected);
                else await ConnectVpnProfileAsync(vpn.Profile!, connected: null);
                break;
            default:
                if (vpn.Manual) ShowToast("", L.F("«{0}» не найдено", vpn.ChosenDisplay), null);
                ControlCenter.OpenVpnSettings();
                break;
        }
    }

    private void OpenVpnPick(VpnState vpn)
    {
        if (vpn.Pick.App is not { } app) { ControlCenter.OpenVpnSettings(); return; }
        try
        {
            ControlCenter.OpenVpnApp(app.Path);
            ShowToast("\uE72E", vpn.Pick.FellBack
                ? L.F("«{0}» не найдено — открываю {1}", vpn.ChosenDisplay, app.Name)
                : L.F("Открываю {0}", app.Name), null);
        }
        catch (Exception ex)
        {
            Log.Write("vpn: open app: " + ex.GetType().Name + ": " + ex.Message);
            ControlCenter.OpenVpnSettings();
        }
    }

    /// <summary>Connect a Windows profile (the server), dropping another connected one first.</summary>
    private async Task ConnectVpnProfileAsync(string profile, string? connected)
    {
        if (connected != null && !connected.Equals(profile, StringComparison.OrdinalIgnoreCase))
            await ControlCenter.DisconnectVpnAsync(connected);
        Paint("vpn", false, L.T("подключаю…"));
        if (!await ControlCenter.ConnectVpnAsync(profile))
        {
            ShowToast("", L.T("VPN не подключился"), L.T("Откройте настройки VPN, чтобы ввести данные"));
            ControlCenter.OpenVpnSettings();
        }
    }

    /// <summary>
    /// Right click on the VPN tile: the Windows profiles to connect (the server choice rasdial
    /// allows), the app the tile opens, and Windows' own VPN page.
    /// </summary>
    private void BuildVpnMenu(ContextMenu menu)
    {
        menu.Items.Clear();
        var profiles = ControlCenter.VpnProfiles();
        if (profiles.Count > 0)
        {
            menu.Items.Add(new MenuItem { Header = L.T("Сервер VPN (профиль Windows)"), IsEnabled = false });
            foreach (var profile in profiles)
            {
                bool isConnected = profile.Equals(_vpnConnected, StringComparison.OrdinalIgnoreCase);
                var item = new MenuItem
                {
                    Header = isConnected ? L.F("{0} (подключён)", profile) : profile,
                    ToggleType = Avalonia.Controls.MenuItemToggleType.CheckBox,
                    IsChecked = isConnected,
                };
                item.Click += async (_, _) =>
                {
                    if (Settings.ReadOnly) return;
                    if (isConnected) await ControlCenter.DisconnectVpnAsync(profile);
                    else
                    {
                        // picking a server here is explicit: the tile follows profiles again,
                        // even if an app was picked by hand before
                        _settings.VpnAppName = "";
                        _settings.VpnAppPath = "";
                        _settings.VpnProfile = profile;
                        _settings.Save();
                        await ConnectVpnProfileAsync(profile, _vpnConnected);
                        _ = RefreshVpnSettingsAsync();
                    }
                    await RefreshControlsAsync();
                };
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
        }
        var pick = ControlCenter.ChosenVpnApp(_settings.VpnAppName, _settings.VpnAppPath);
        if (pick.App is { } app)
        {
            var open = new MenuItem { Header = L.F("Открыть {0}", app.Name) };
            open.Click += async (_, _) =>
            {
                if (Settings.ReadOnly) return;
                OpenVpnPick(await GetVpnStateAsync());
            };
            menu.Items.Add(open);
        }
        var settings = new MenuItem { Header = L.T("Настройки VPN Windows") };
        settings.Click += (_, _) => { if (!Settings.ReadOnly) ControlCenter.OpenVpnSettings(); };
        menu.Items.Add(settings);
    }

    // ------------------------------------------------------------------ VPN in Settings (Behaviour)

    /// <summary>
    /// The VPN lists in Settings: Auto, every known app actually found, the user's own file,
    /// and — when there are Windows profiles — the profile (server) the tile connects.
    /// A pick that has disappeared stays in the list, marked, with the hint saying the tile
    /// works as Auto until another one is chosen.
    /// </summary>
    private async Task RefreshVpnSettingsAsync()
    {
        int seq = ++_vpnSettingsSeq;
        if (Settings.ReadOnly)
        {
            // demo / recording: a made-up list, nothing of the user's is read or changed
            _vpnUiLoading = true;
            try
            {
                VpnAppBox.ItemsSource = new List<VpnAppOption>
                {
                    new("", "", L.T("Авто (первый найденный)")), new("Happ", "", "Happ"), new("Sota VPN", "", "Sota VPN"),
                };
                VpnAppBox.SelectedIndex = 2;
                VpnAppHint.Text = L.F("Плитка VPN откроет {0}. Сервер выбирается в самом приложении — остров не может переключать его внутри чужого приложения.", "Sota VPN");
                VpnProfileBlock.IsVisible = false;
            }
            finally { _vpnUiLoading = false; }
            return;
        }
        var name = _settings.VpnAppName;
        var path = _settings.VpnAppPath;
        var chosenProfile = _settings.VpnProfile;
        var (installed, profiles) = await Task.Run(() =>
            (ControlCenter.InstalledVpnApps(force: true), ControlCenter.VpnProfiles()));
        if (seq != _vpnSettingsSeq) return;
        var pick = ControlCenter.ChosenVpnApp(name, path);
        bool manual = !string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(path);
        var display = !string.IsNullOrWhiteSpace(name) ? name
                    : !string.IsNullOrWhiteSpace(path) ? VpnSelection.NameForPath(path) : "";

        _vpnUiLoading = true;
        try
        {
            var options = new List<VpnAppOption> { new("", "", L.T("Авто (первый найденный)")) };
            options.AddRange(installed.Select(a => new VpnAppOption(a.Name, "", a.Name)));
            VpnAppOption selected;
            if (!manual) selected = options[0];
            else if (!pick.FellBack && !string.IsNullOrWhiteSpace(path)
                     && options.FirstOrDefault(o => o.Path.Length == 0 && o.Name.Length > 0
                         && installed.Any(a => a.Name == o.Name && a.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) is { } same)
                selected = same;
            else if (!pick.FellBack && string.IsNullOrWhiteSpace(path))
                selected = options.First(o => o.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            else
            {
                selected = new VpnAppOption(name, path, pick.FellBack
                    ? L.F("{0} (не найдено)", display)
                    : L.F("{0} (свой файл)", display));
                options.Add(selected);
            }
            VpnAppBox.ItemsSource = options;
            VpnAppBox.SelectedItem = selected;
            VpnAppHint.Text =
                manual && !pick.FellBack ? L.F("Плитка VPN откроет {0}. Сервер выбирается в самом приложении — остров не может переключать его внутри чужого приложения.", display)
                : manual && profiles.Count > 0 ? L.F("«{0}» не найдено — плитка работает как Авто и подключит профиль Windows. Сервер в приложении выбирается в нём самом.", display)
                : manual && pick.App != null ? L.F("«{0}» не найдено — плитка работает как Авто и откроет {1}. Сервер выбирается в самом приложении.", display, pick.App.Name)
                : manual ? L.F("«{0}» не найдено — плитка работает как Авто, но VPN-приложений не найдено. Сервер выбирается в самом приложении.", display)
                : profiles.Count > 0 ? L.T("Авто: плитка подключает профиль Windows ниже. Выберите приложение — и плитка будет открывать его вместо профиля. Сервер в приложении выбирается в нём самом.")
                : installed.Count > 0 ? L.F("Авто: плитка откроет {0} — первое найденное приложение. Сервер выбирается в самом приложении — остров не может переключать его внутри чужого приложения.", installed[0].Name)
                : L.T("VPN-приложений не найдено. Плитка откроет настройки VPN Windows, а своё приложение можно выбрать кнопкой «Файл…».");

            VpnProfileBlock.IsVisible = profiles.Count > 0 || !string.IsNullOrWhiteSpace(chosenProfile);
            if (VpnProfileBlock.IsVisible)
            {
                var (profile, profileFellBack) = VpnSelection.ChooseProfile(profiles, chosenProfile);
                var profileOptions = new List<VpnProfileOption> { new("", L.T("Авто (первый профиль)")) };
                profileOptions.AddRange(profiles.Select(p => new VpnProfileOption(p, p)));
                VpnProfileOption profileSelected;
                if (string.IsNullOrWhiteSpace(chosenProfile)) profileSelected = profileOptions[0];
                else if (!profileFellBack)
                    profileSelected = profileOptions.First(o => o.Name.Equals(chosenProfile, StringComparison.OrdinalIgnoreCase));
                else
                {
                    profileSelected = new VpnProfileOption(chosenProfile, L.F("{0} (не найдено)", chosenProfile));
                    profileOptions.Add(profileSelected);
                }
                VpnProfileBox.ItemsSource = profileOptions;
                VpnProfileBox.SelectedItem = profileSelected;
                VpnProfileHint.Text =
                    manual && !pick.FellBack ? L.T("Сейчас выбрано VPN-приложение, поэтому плитка открывает его, а не профиль Windows.")
                    : profileFellBack && profile != null ? L.F("Профиль «{0}» не найден — плитка подключит {1}.", chosenProfile, profile)
                    : profileFellBack ? L.F("Профиль «{0}» не найден — профилей Windows сейчас нет.", chosenProfile)
                    : L.T("Плитка подключит этот профиль Windows. Другой сервер можно выбрать правым кликом по плитке VPN.");
            }
        }
        finally { _vpnUiLoading = false; }
    }

    private void VpnAppBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_vpnUiLoading || Settings.ReadOnly || VpnAppBox.SelectedItem is not VpnAppOption option) return;
        if (option.Name == _settings.VpnAppName && option.Path == _settings.VpnAppPath) return;
        _settings.VpnAppName = option.Name;
        _settings.VpnAppPath = option.Path;
        _settings.Save();
        _ = RefreshVpnSettingsAsync();
        _ = RefreshControlsAsync();
    }

    private void VpnProfileBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_vpnUiLoading || Settings.ReadOnly || VpnProfileBox.SelectedItem is not VpnProfileOption option) return;
        if (option.Name == _settings.VpnProfile) return;
        _settings.VpnProfile = option.Name;
        _settings.Save();
        _ = RefreshVpnSettingsAsync();
        _ = RefreshControlsAsync();
    }

    /// <summary>Any .exe or .lnk as the tile's VPN app (the shortcut itself is kept, not its target).</summary>
    private async void VpnAppFile_Click(object sender, RoutedEventArgs e)
    {
        if (Settings.ReadOnly) return;
        bool was = _pinnedOpen;
        _pinnedOpen = true;
        try
        {
            var picked = await Pickers.PickFileAsync(this, L.T("VPN-приложение"),
                L.T("Программы и ярлыки") + "|*.exe;*.lnk|" + L.T("Все файлы") + "|*.*");
            if (picked == null) return;
            _settings.VpnAppPath = picked;
            _settings.VpnAppName = VpnSelection.NameForPath(picked);
            _settings.Save();
            _ = RefreshVpnSettingsAsync();
            _ = RefreshControlsAsync();
        }
        catch (Exception ex) { Log.Write("vpn: pick a file: " + ex.Message); }
        finally { _pinnedOpen = was; }
    }

    // ------------------------------------------------------------------ clean desktop

    private void SetCleanDesktop(bool on)
    {
        bool remember = on && !_settings.CleanDesktop;
        _settings.CleanDesktop = on;
        _settings.Save();
        // reading the desktop's own choices is gsettings work: background, then apply
        Task.Run(() =>
        {
            if (remember)
            {
                _settings.TaskbarWasAutoHide = CleanDesktop.TaskbarAutoHide;
                _settings.IconsWereVisible = CleanDesktop.IconsVisible;
                _settings.Save();
            }
            CleanDesktop.Apply(on, _settings.TaskbarWasAutoHide, _settings.IconsWereVisible);
        });
        CleanDesktopSwitch.IsChecked = on;
        ShowToastIfCompact("", on ? L.T("Чистый рабочий стол включён") : L.T("Значки рабочего стола вернулись"));
    }

    private void CleanDesktopSwitch_Click(object sender, RoutedEventArgs e) => SetCleanDesktop(CleanDesktopSwitch.IsChecked == true);

    /// <summary>On exit: give the desktop icons back.</summary>
    private void ShutdownControlCenter()
    {
        if (_settings.CleanDesktop) CleanDesktop.Apply(false, _settings.TaskbarWasAutoHide, _settings.IconsWereVisible);
    }
}

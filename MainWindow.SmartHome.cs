using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lagoon.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Lagoon;

/// <summary>
/// «Умный дом» tab: the user's Yandex smart home through the official API.
/// Sign-in happens on Yandex's own OAuth page inside the island (WebView2);
/// the password never touches Lagoon, only the granted token is kept,
/// DPAPI-sealed. Honest limits of the API are written in the tab itself:
/// no factory reset, no adding/removing devices - that is the phone app.
/// </summary>
public partial class MainWindow
{
    private YandexHome.Home? _home;
    private bool _homeLoading;
    private WebView2CompositionControl? _homeWeb;
    private bool _homeTokenCaptured;
    private StackPanel? _homeManualPanel;

    private void RenderSmartHome()
    {
        SmartHomeRoot.Children.Clear();
        if (_settings.YandexHomeToken.Length == 0) { RenderSmartHomeLogin(); Remeasure(); return; }
        if (_home == null && !_homeLoading) _ = LoadSmartHomeAsync();
        RenderSmartHomeDevices();
        Remeasure();
    }

    private async Task LoadSmartHomeAsync()
    {
        if (_homeLoading) return;
        _homeLoading = true;
        try
        {
            _home = await YandexHome.LoadAsync(_settings.YandexHomeToken);
        }
        catch (Exception ex)
        {
            string msg = ex.Message switch
            {
                "401" => L.T("Токен Яндекса истёк или отозван — войдите ещё раз."),
                "403" => L.T("Токену не хватает прав iot:view и iot:control — переполучите его."),
                _ => L.F("Не удалось загрузить устройства: {0}", ex.Message),
            };
            ShowToast("\uE7BA", L.T("Умный дом"), msg);
            if (ex.Message == "401") _settings.YandexHomeToken = "";
        }
        finally
        {
            _homeLoading = false;
            if (TabSmartHome.IsChecked == true) RenderSmartHome();
        }
    }

    // ------------------------------------------------------------------ login

    private void RenderSmartHomeLogin()
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = L.T("УМНЫЙ ДОМ ЯНДЕКСА"), Style = (Style)FindResource("Caption"),
        });
        stack.Children.Add(new TextBlock
        {
            Text = L.T("Войдите в аккаунт Яндекса — и здесь появятся ваши устройства по комнатам: включение, яркость, цвет ламп, температура и сценарии, как в приложении «Дом с Алисой»."),
            TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Margin = new Thickness(0, 8, 0, 0),
        });
        stack.Children.Add(new TextBlock
        {
            Text = L.T("Пароль вы вводите только на странице Яндекса, остров его не видит."),
            TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 0),
            Style = (Style)FindResource("Muted"),
        });

        var login = Accent(L.T("Войти через Яндекс"));
        login.Margin = new Thickness(0, 14, 0, 0);
        login.HorizontalAlignment = HorizontalAlignment.Left;
        login.Click += async (_, _) => await SmartHomeWebLoginAsync();
        stack.Children.Add(login);

        // manual fallback, shown only if Yandex's verification page appears but the
        // token could not be picked up automatically: say exactly what to copy where.
        _homeManualPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 12, 0, 0) };
        _homeManualPanel.Children.Add(new TextBlock
        {
            Text = L.T("Яндекс показал страницу с токеном, но остров не смог подхватить его сам. Скопируйте токен со страницы выше (длинная строка, начинается с y0__) и вставьте сюда:"),
            TextWrapping = TextWrapping.Wrap, FontSize = 11.5,
            Style = (Style)FindResource("Muted"),
        });
        var manualBox = new PasswordBox { Height = 34, Margin = new Thickness(0, 4, 0, 0) };
        _homeManualPanel.Children.Add(Labeled(L.T("Токен со страницы Яндекса"), manualBox));
        var manualPaste = Accent(L.T("Подключить по этому токену"));
        manualPaste.Margin = new Thickness(0, 10, 0, 0);
        manualPaste.HorizontalAlignment = HorizontalAlignment.Left;
        manualPaste.Click += (_, _) =>
        {
            string pasted = manualBox.Password.Trim();
            // accept a whole pasted redirect URL too, not only the bare token
            string token = YandexHome.TokenFromRedirect(pasted)
                ?? YandexHome.TokenFromPageText(pasted) ?? pasted;
            if (token.Length > 0) AcceptSmartHomeToken(token);
        };
        _homeManualPanel.Children.Add(manualPaste);
        stack.Children.Add(_homeManualPanel);

        // advanced, folded away: a person's own access app or a ready token.
        // The built-in app makes sign-in work with no setup at all.
        var advanced = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
        advanced.Children.Add(new TextBlock
        {
            Text = L.T("Необязательно: своё приложение доступа Яндекса («Для доступа к API или отладки», права iot:view и iot:control). Пустое поле — вход через приложение Lagoon."),
            TextWrapping = TextWrapping.Wrap, FontSize = 11.5,
            Style = (Style)FindResource("Muted"),
        });
        var clientBox = new TextBox
        {
            Text = _settings.YandexClientId, Height = 34, Margin = new Thickness(0, 8, 0, 0),
            ToolTip = "ClientID",
        };
        advanced.Children.Add(Labeled(L.T("ClientID приложения Яндекса"), clientBox));
        var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var saveClient = Ghost(L.T("Сохранить ClientID"));
        saveClient.Click += (_, _) =>
        {
            _settings.YandexClientId = clientBox.Text.Trim();
            _settings.Save();
            ShowToast("\uE73E", L.T("Умный дом"), _settings.YandexClientId.Length == 0
                ? L.T("Вход будет через приложение Lagoon.")
                : L.T("Вход будет через ваше приложение доступа."));
        };
        var create = Ghost(L.T("Создать приложение доступа"));
        create.Margin = new Thickness(8, 0, 0, 0);
        create.Click += (_, _) => OpenUrl("https://oauth.yandex.ru/client/new/");
        row.Children.Add(saveClient);
        row.Children.Add(create);
        advanced.Children.Add(row);

        var tokenBox = new PasswordBox { Height = 34, Margin = new Thickness(0, 4, 0, 0) };
        advanced.Children.Add(Labeled(L.T("Или вставьте готовый токен"), tokenBox));
        var paste = Ghost(L.T("Подключить по токену"));
        paste.Margin = new Thickness(0, 10, 0, 0);
        paste.HorizontalAlignment = HorizontalAlignment.Left;
        paste.Click += (_, _) =>
        {
            if (tokenBox.Password.Trim().Length == 0) return;
            _settings.YandexHomeToken = tokenBox.Password.Trim();
            _settings.Save();
            _home = null;
            RenderSmartHome();
        };
        advanced.Children.Add(paste);

        var toggle = Ghost(L.T("Своё приложение доступа (необязательно)"));
        toggle.Margin = new Thickness(0, 12, 0, 0);
        toggle.HorizontalAlignment = HorizontalAlignment.Left;
        toggle.Click += (_, _) =>
        {
            advanced.Visibility = advanced.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            Remeasure();
        };
        stack.Children.Add(toggle);
        stack.Children.Add(advanced);
        SmartHomeRoot.Children.Add(TileOf(stack));
    }

    private void AcceptSmartHomeToken(string token)
    {
        if (_homeTokenCaptured || token.Length == 0) return;
        _homeTokenCaptured = true;
        _settings.YandexHomeToken = token;   // DPAPI-sealed in settings, never logged
        _settings.Save();
        _home = null;
        if (_homeWeb != null) _homeWeb.Visibility = Visibility.Collapsed;
        ShowToast("\uE73E", L.T("Умный дом"), L.T("Вы вошли — загружаю устройства."));
        RenderSmartHome();
    }

    /// <summary>
    /// On Yandex's verification_code page only: read location.href and the page text
    /// (where Yandex shows the token) and pick the token up. Sign-in pages are never read.
    /// </summary>
    private async Task ProbeVerificationPageAsync()
    {
        for (int attempt = 0; attempt < 6 && !_homeTokenCaptured; attempt++)
        {
            if (attempt > 0) await Task.Delay(500);
            if (_homeWeb?.CoreWebView2 == null) return;
            string source = _homeWeb.CoreWebView2.Source ?? "";
            if (!YandexHome.IsVerificationCodeUrl(source)) return;
            if (YandexHome.TokenFromRedirect(source) is { } fromUrl) { AcceptSmartHomeToken(fromUrl); return; }
            try
            {
                string json = await _homeWeb.CoreWebView2.ExecuteScriptAsync(
                    "JSON.stringify({href:location.href,text:(document.body?document.body.innerText:'')+' '+" +
                    "[...document.querySelectorAll('input,textarea')].map(e=>e.value).join(' ')})");
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.String) continue;
                using var inner = JsonDocument.Parse(doc.RootElement.GetString() ?? "{}");
                string href = inner.RootElement.TryGetProperty("href", out var h) ? h.GetString() ?? "" : "";
                string text = inner.RootElement.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
                string? token = YandexHome.TokenFromRedirect(href) ?? YandexHome.TokenFromPageText(text);
                if (token != null) { AcceptSmartHomeToken(token); return; }
            }
            catch { /* page still loading; next attempt */ }
        }
        // still on the verification page with no token picked up: show the paste field
        if (!_homeTokenCaptured && _homeWeb?.CoreWebView2 != null
            && YandexHome.IsVerificationCodeUrl(_homeWeb.CoreWebView2.Source ?? "")
            && _homeManualPanel != null)
        {
            _homeManualPanel.Visibility = Visibility.Visible;
            Remeasure();
        }
    }

    /// <summary>
    /// Yandex's own OAuth page inside the island. With response_type=token Yandex
    /// redirects to verification_code#access_token=...; the page script may clear the
    /// fragment before NavigationCompleted, so the token is caught at NavigationStarting
    /// (full URI, fragment intact), on SourceChanged, and by reading the verification
    /// page itself. The password never touches Lagoon.
    /// </summary>
    private async Task SmartHomeWebLoginAsync()
    {
        try
        {
            _homeTokenCaptured = false;
            if (_homeWeb == null)
            {
                var dataDir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lagoon", "WebView2");
                var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
                _homeWeb = new WebView2CompositionControl { Height = 420, Margin = new Thickness(0, 10, 0, 0) };
                await _homeWeb.EnsureCoreWebView2Async(env);
                var core = _homeWeb.CoreWebView2;
                // a web page must never open the microphone/camera by itself (antivirus rightly
                // flags it, and the island's own voice button is the explicit way): deny outright
                core.PermissionRequested += (_, e) =>
                {
                if (e.PermissionKind is Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind.Microphone
                or Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind.Camera
                or Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind.Geolocation
                or Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind.Notifications
                or Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind.ClipboardRead)
                e.State = Microsoft.Web.WebView2.Core.CoreWebView2PermissionState.Deny;
                };
                core.NavigationStarting += (_, e) =>
                {
                    if (YandexHome.TokenFromRedirect(e.Uri ?? "") is { } token)
                        Dispatcher.BeginInvoke(() => AcceptSmartHomeToken(token));
                };
                core.SourceChanged += (_, _) =>
                {
                    if (YandexHome.TokenFromRedirect(core.Source ?? "") is { } token)
                        AcceptSmartHomeToken(token);
                };
                core.NavigationCompleted += (_, _) => _ = ProbeVerificationPageAsync();
            }
            if (!SmartHomeRoot.Children.Contains(_homeWeb)) SmartHomeRoot.Children.Add(_homeWeb);
            _homeWeb.Visibility = Visibility.Visible;
            _homeWeb.CoreWebView2.Navigate(YandexHome.AuthorizeUrl(_settings.EffectiveYandexClientId));
            Remeasure();
        }
        catch (Exception ex)
        {
            Log.Write("smart home login: " + ex.Message);
            ShowToast("\uE7BA", L.T("Умный дом"),
                L.T("Не удалось открыть вход Яндекса в острове — откройте ссылку в браузере и вставьте токен."));
            if (_homeManualPanel != null) { _homeManualPanel.Visibility = Visibility.Visible; Remeasure(); }
            OpenUrl(YandexHome.AuthorizeUrl(_settings.EffectiveYandexClientId));
        }
    }

    // ------------------------------------------------------------------ devices

    private void RenderSmartHomeDevices()
    {
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock { Text = L.T("УМНЫЙ ДОМ"), Style = (Style)FindResource("Caption"), VerticalAlignment = VerticalAlignment.Center });
        var refresh = Ghost(L.T("Обновить"));
        refresh.Click += (_, _) => _ = LoadSmartHomeAsync();
        Grid.SetColumn(refresh, 1);
        head.Children.Add(refresh);
        var logout = Ghost(L.T("Выйти"));
        logout.Margin = new Thickness(8, 0, 0, 0);
        logout.Click += (_, _) =>
        {
            _settings.YandexHomeToken = "";
            _settings.Save();
            _home = null;
            RenderSmartHome();
        };
        Grid.SetColumn(logout, 2);
        head.Children.Add(logout);
        SmartHomeRoot.Children.Add(TileOf(head));

        if (_home == null)
        {
            SmartHomeRoot.Children.Add(TileOf(new TextBlock
            {
                Text = L.T("Загружаю устройства из вашего умного дома…"), FontSize = 12.5,
            }));
            return;
        }
        if (_home.Devices.Count == 0)
            SmartHomeRoot.Children.Add(TileOf(new TextBlock
            {
                Text = L.T("Устройств в умном доме пока нет — добавьте их в приложении «Дом с Алисой», и они появятся здесь."),
                TextWrapping = TextWrapping.Wrap, FontSize = 12.5,
            }));

        if (_home.Scenarios.Count > 0)
        {
            var sc = new StackPanel();
            sc.Children.Add(new TextBlock { Text = L.T("СЦЕНАРИИ"), Style = (Style)FindResource("Caption") });
            var wrap = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var scenario in _home.Scenarios.Where(s => s.Active))
            {
                var b = Ghost(scenario.Name);
                b.Margin = new Thickness(0, 0, 8, 8);
                b.Click += async (_, _) =>
                {
                    try
                    {
                        await YandexHome.RunScenarioAsync(_settings.YandexHomeToken, scenario.Id);
                        ShowToast("\uE73E", L.T("Умный дом"), L.F("Сценарий «{0}» запущен.", scenario.Name));
                        _ = LoadSmartHomeAsync();
                    }
                    catch (Exception ex) { HomeError(ex); }
                };
                wrap.Children.Add(b);
            }
            sc.Children.Add(wrap);
            SmartHomeRoot.Children.Add(TileOf(sc));
        }

        var roomNames = _home.Rooms.ToDictionary(r => r.Id, r => r.Name);
        foreach (var group in _home.Devices
                     .GroupBy(d => d.RoomId != null && roomNames.TryGetValue(d.RoomId, out var n) ? n : L.T("Без комнаты"))
                     .OrderBy(g => g.Key == L.T("Без комнаты")))
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = group.Key.ToUpperInvariant(), Style = (Style)FindResource("Caption"),
            });
            foreach (var device in group) stack.Children.Add(DeviceRow(device));
            SmartHomeRoot.Children.Add(TileOf(stack));
        }

        SmartHomeRoot.Children.Add(new TextBlock
        {
            Text = L.T("Честно: сброс устройства к заводским, добавление и удаление устройств API Яндекса не умеет — это делается в приложении «Дом с Алисой». Здесь всё остальное: включение, яркость, цвет, температура, режимы и сценарии."),
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(4, 2, 4, 0),
            Style = (Style)FindResource("Muted"),
        });
    }

    private FrameworkElement DeviceRow(YandexHome.Device device)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new StackPanel();
        title.Children.Add(new TextBlock { Text = device.Name, FontSize = 13, FontWeight = FontWeights.SemiBold });
        string sub = !device.Online ? L.T("не в сети")
            : device.Properties.Count > 0
                ? string.Join(" · ", device.Properties.Select(p => PropLabel(p.Instance) + " " + p.Text))
                : DeviceTypeLabel(device.Type);
        title.Children.Add(new TextBlock { Text = sub, FontSize = 11, Style = (Style)FindResource("Muted") });
        head.Children.Add(title);

        if (device.On is { } on)
        {
            var sw = new CheckBox
            {
                Style = (Style)FindResource("Switch"), IsChecked = on,
                IsEnabled = device.Online, VerticalAlignment = VerticalAlignment.Center,
            };
            sw.Click += async (_, _) =>
            {
                try { await YandexHome.SendActionAsync(_settings.YandexHomeToken, YandexHome.OnOffBody(device.Id, sw.IsChecked == true)); }
                catch (Exception ex) { sw.IsChecked = on; HomeError(ex); }
            };
            Grid.SetColumn(sw, 1);
            head.Children.Add(sw);
        }
        stack.Children.Add(head);
        if (!device.Online) return stack;

        // brightness / temperature / volume sliders
        foreach (var cap in device.Capabilities.Where(c => c.Type == "devices.capabilities.range"))
        {
            double min = cap.Min ?? 0, max = cap.Max ?? 100;
            double value = cap.Value is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : min;
            var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            row.Children.Add(new TextBlock { Text = RangeLabel(cap.Instance), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
            var slider = new Slider
            {
                Style = (Style)FindResource("SoftSlider"), Minimum = min, Maximum = max, Value = value,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);
            var val = new TextBlock { Text = value.ToString("0.#"), FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(val, 2);
            row.Children.Add(val);
            slider.ValueChanged += (_, e) => val.Text = e.NewValue.ToString("0.#");
            slider.PreviewMouseUp += async (_, _) =>
            {
                try { await YandexHome.SendActionAsync(_settings.YandexHomeToken, YandexHome.RangeBody(device.Id, cap.Instance, Math.Round(slider.Value))); }
                catch (Exception ex) { HomeError(ex); }
            };
            stack.Children.Add(row);
        }

        // lamp colour palette + white temperature
        var color = device.Cap("devices.capabilities.color_setting");
        if (color != null)
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (int rgb in new[] { 0xFF0000, 0xFF7A00, 0xFFD400, 0x37D67A, 0x00C2FF, 0x2E6BFF, 0x8B5CF6, 0xFF4FA3, 0xFFFFFF })
            {
                var dot = new Button
                {
                    Width = 26, Height = 26, Margin = new Thickness(0, 0, 8, 8),
                    Background = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)),
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(70, 128, 128, 128)),
                    ToolTip = L.T("Цвет лампы"),
                };
                dot.Template = RoundTemplate();
                int chosen = rgb;
                dot.Click += async (_, _) =>
                {
                    try { await YandexHome.SendActionAsync(_settings.YandexHomeToken, YandexHome.ColorRgbBody(device.Id, chosen)); }
                    catch (Exception ex) { HomeError(ex); }
                };
                wrap.Children.Add(dot);
            }
            stack.Children.Add(wrap);
            if (color.TempMin is { } tMin && color.TempMax is { } tMax && tMax > tMin)
            {
                double cur = color.Value is { ValueKind: JsonValueKind.Number } cv && color.Instance == "temperature_k"
                    ? cv.GetInt32() : (tMin + tMax) / 2;
                var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.Children.Add(new TextBlock { Text = L.T("Тёплый — холодный"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
                var slider = new Slider
                {
                    Style = (Style)FindResource("SoftSlider"), Minimum = tMin, Maximum = tMax, Value = cur,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                Grid.SetColumn(slider, 1);
                row.Children.Add(slider);
                slider.PreviewMouseUp += async (_, _) =>
                {
                    try { await YandexHome.SendActionAsync(_settings.YandexHomeToken, YandexHome.ColorTempBody(device.Id, (int)Math.Round(slider.Value))); }
                    catch (Exception ex) { HomeError(ex); }
                };
                stack.Children.Add(row);
            }
        }

        // modes (thermostat / fan / vacuum…)
        foreach (var cap in device.Capabilities.Where(c => c.Type == "devices.capabilities.mode" && c.Modes.Count > 0))
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            wrap.Children.Add(new TextBlock
            {
                Text = RangeLabel(cap.Instance) + ":", FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 8),
            });
            string current = cap.Value is { ValueKind: JsonValueKind.String } mv ? mv.GetString() ?? "" : "";
            foreach (string mode in cap.Modes)
            {
                var b = mode == current ? Accent(ModeLabel(mode)) : Ghost(ModeLabel(mode));
                b.Margin = new Thickness(0, 0, 8, 8);
                string chosen = mode;
                b.Click += async (_, _) =>
                {
                    try
                    {
                        await YandexHome.SendActionAsync(_settings.YandexHomeToken, YandexHome.ModeBody(device.Id, cap.Instance, chosen));
                        _ = LoadSmartHomeAsync();
                    }
                    catch (Exception ex) { HomeError(ex); }
                };
                wrap.Children.Add(b);
            }
            stack.Children.Add(wrap);
        }

        // toggles (mute, pause, backlight…)
        foreach (var cap in device.Capabilities.Where(c => c.Type == "devices.capabilities.toggle"))
        {
            bool cur = cap.Value is { ValueKind: JsonValueKind.True };
            var sw = new CheckBox
            {
                Style = (Style)FindResource("Switch"), Content = RangeLabel(cap.Instance),
                IsChecked = cur, Margin = new Thickness(0, 6, 0, 0),
            };
            sw.Click += async (_, _) =>
            {
                try { await YandexHome.SendActionAsync(_settings.YandexHomeToken, YandexHome.ToggleBody(device.Id, cap.Instance, sw.IsChecked == true)); }
                catch (Exception ex) { sw.IsChecked = cur; HomeError(ex); }
            };
            stack.Children.Add(sw);
        }
        return stack;
    }

    private void HomeError(Exception ex) =>
        ShowToast("\uE7BA", L.T("Умный дом"),
            ex.Message is "401" or "403"
                ? L.T("Яндекс отклонил токен — войдите ещё раз во вкладке «Умный дом».")
                : L.F("Устройство не ответило: {0}", ex.Message));

    private static string PropLabel(string instance) => instance switch
    {
        "temperature" => L.T("температура"),
        "humidity" => L.T("влажность"),
        "pressure" => L.T("давление"),
        "battery_level" => L.T("батарея"),
        "power" => L.T("мощность"),
        "voltage" => L.T("напряжение"),
        "amperage" => L.T("ток"),
        _ => instance,
    };

    private static string RangeLabel(string instance) => instance switch
    {
        "brightness" => L.T("Яркость"),
        "temperature" => L.T("Температура"),
        "humidity" => L.T("Влажность"),
        "volume" => L.T("Громкость"),
        "channel" => L.T("Канал"),
        "fan_speed" => L.T("Скорость вентилятора"),
        "thermostat" => L.T("Режим термостата"),
        "program" => L.T("Программа"),
        "input_source" => L.T("Источник"),
        "cleanup_mode" => L.T("Режим уборки"),
        "tea_mode" => L.T("Режим чая"),
        "work_speed" => L.T("Скорость работы"),
        "oscillation" => L.T("Поворот"),
        "mute" => L.T("Без звука"),
        "pause" => L.T("Пауза"),
        "backlight" => L.T("Подсветка"),
        "controls_locked" => L.T("Блокировка кнопок"),
        "keep_warm" => L.T("Подогрев"),
        "ionization" => L.T("Ионизация"),
        _ => instance,
    };

    private static string ModeLabel(string mode) => mode switch
    {
        "auto" => L.T("Авто"),
        "cool" => L.T("Охлаждение"),
        "heat" => L.T("Обогрев"),
        "dry" => L.T("Осушение"),
        "fan_only" => L.T("Вентиляция"),
        "eco" => L.T("Эко"),
        "turbo" => L.T("Турбо"),
        "quiet" => L.T("Тихий"),
        "low" => L.T("Низкий"),
        "medium" => L.T("Средний"),
        "high" => L.T("Высокий"),
        "min" => L.T("Минимум"),
        "max" => L.T("Максимум"),
        "normal" => L.T("Обычный"),
        "express" => L.T("Экспресс"),
        _ => mode,
    };

    private static string DeviceTypeLabel(string type) => type switch
    {
        "devices.types.light" => L.T("лампа"),
        "devices.types.socket" => L.T("розетка"),
        "devices.types.switch" => L.T("выключатель"),
        "devices.types.thermostat" => L.T("термостат"),
        "devices.types.thermostat.ac" => L.T("кондиционер"),
        "devices.types.media_device.tv" => L.T("телевизор"),
        "devices.types.media_device" => L.T("медиаустройство"),
        "devices.types.cooking.kettle" => L.T("чайник"),
        "devices.types.vacuum_cleaner" => L.T("пылесос"),
        "devices.types.sensor" => L.T("датчик"),
        "devices.types.openable.curtain" => L.T("шторы"),
        _ => L.T("устройство"),
    };

    private static ControlTemplate RoundTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
        });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush")
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
        });
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    private Border TileOf(FrameworkElement child) => new()
    {
        Style = (Style)FindResource("Tile"), Margin = new Thickness(0, 0, 0, 10), Child = child,
    };

    private Button Accent(string text) => new()
    {
        Style = (Style)FindResource("AccentPill"), Content = text,
        Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 8),
    };

    private Button Ghost(string text) => new()
    {
        Style = (Style)FindResource("GhostPill"), Content = text,
        Padding = new Thickness(12, 6, 12, 6),
    };

    private FrameworkElement Labeled(string label, FrameworkElement field)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        stack.Children.Add(new TextBlock { Text = label, FontSize = 11.5, Style = (Style)FindResource("Muted") });
        stack.Children.Add(field);
        return stack;
    }

}

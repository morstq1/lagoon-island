using System.IO;
using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The Zapret card on the System page: if Flowseal's Zapret is not on the computer, offer to
/// download it; if it is, the strategy choice (general, ALT, ALT2 … from the user's own folder,
/// the installed one highlighted), the service buttons and the service.bat settings that are
/// plain files. What cannot be repeated honestly (diagnostics) opens the user's service.bat.
/// </summary>
public partial class MainWindow
{
    private string? _zapretFolder;
    private bool _zapretBusy;
    private bool _zapretLoaded;

    private void InitZapret()
    {
        // The card starts folded — just the title, the status and the expand button —
        // unless the user left it expanded last time.
        ApplyZapretExpanded(_settings.ZapretExpanded);
        SystemPage.PropertyChanged += (_, _e) =>
        {
            if (_e.Property != Avalonia.Visual.IsVisibleProperty) return;
            if (SystemPage.IsVisible)
            {
                ApplyZapretExpanded(_settings.ZapretExpanded);
                _ = RefreshZapretAsync();
            }
        };
    }

    private void ApplyZapretExpanded(bool expanded)
    {
        ZapretBody.IsVisible = expanded;
        ZapretToggle.Content = expanded ? L.T("Свернуть карточку") + " ▴" : L.T("Развернуть") + " ▾";
    }

    private void ZapretToggle_Click(object sender, RoutedEventArgs e)
    {
        _settings.ZapretExpanded = !_settings.ZapretExpanded;
        _settings.Save();
        ApplyZapretExpanded(_settings.ZapretExpanded);
        if (_settings.ZapretExpanded) _ = RefreshZapretAsync();
    }

    private Button ZapretChip(string text, Func<Task> click, bool accent = false)
    {
        var b = new Button
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource(accent ? "AccentPill" : "ToolChip"),
            Content = text,
            Padding = new Thickness(11, 5, 11, 5),
            Margin = new Thickness(0, 0, 6, 6),
        };
        b.Click += async (_, _) =>
        {
            if (_zapretBusy || Settings.ReadOnly) return;
            _zapretBusy = true;
            try { await click(); }
            catch (Exception e)
            {
                Log.Write("zapret ui: " + e);
                ZapretInfo.Text = L.F("Не получилось: {0}", e.Message);
            }
            finally { _zapretBusy = false; }
            await RefreshZapretAsync(force: true);
        };
        return b;
    }

    private async Task RefreshZapretAsync(bool force = false)
    {
        if (_zapretLoaded && !force && _zapretFolder != null) return;
        var saved = _settings.ZapretPath;
        var folder = await Task.Run(() => Zapret.Find(saved));
        _zapretFolder = folder;
        _zapretLoaded = true;
        if (folder != null && _settings.ZapretPath != folder)
        {
            _settings.ZapretPath = folder;
            _settings.Save();
        }

        ZapretStrategies.Children.Clear();
        ZapretActions.Children.Clear();
        ZapretSettings.Children.Clear();

        if (folder == null)
        {
            ZapretStatus.Text = L.T("не найден");
            ZapretInfo.Text = L.F("Zapret на компьютере не нашёлся. Скачаю официальный Flowseal/zapret-discord-youtube с GitHub и распакую в {0}.",
                                  Zapret.OwnFolder);
            ZapretActions.Children.Add(ZapretChip(L.T("Скачать Zapret"), async () =>
            {
                ZapretInfo.Text = L.T("Скачиваю Zapret…");
                var progress = new Progress<double>(p =>
                    ZapretInfo.Text = L.F("Скачиваю Zapret… {0}%", (int)(p * 100)));
                var got = await Zapret.DownloadAsync(progress);
                _settings.ZapretPath = got;
                _settings.Save();
                ZapretInfo.Text = L.F("Zapret скачан в {0}. Теперь выбери стратегию ниже.", got);
            }, accent: true));
            return;
        }

        var status = await Task.Run(Zapret.GetStatus);
        var strategies = Zapret.Strategies(folder);
        var version = Zapret.LocalVersion(folder);
        ZapretStatus.Text = status.ServiceRunning
            ? L.F("служба работает · {0}", status.Strategy ?? "zapret")
            : status.WinwsRunning ? L.T("запущен вручную")
            : status.ServiceInstalled ? L.T("служба остановлена")
            : L.T("служба не установлена");
        ZapretInfo.Text = (version != null ? L.F("Zapret {0} · {1}", version, folder) : folder) + "\n"
            + L.T("Стратегия ставится службой Windows, как в service.bat: Windows попросит права администратора (UAC).");

        foreach (var s in strategies)
        {
            var current = status.Strategy != null
                && status.Strategy.Equals(s.Name, StringComparison.OrdinalIgnoreCase);
            var chip = ZapretChip(current ? "✓ " + s.Name : s.Name, async () =>
            {
                ZapretInfo.Text = L.F("Ставлю стратегию {0} службой…", s.Name);
                var ok = await Zapret.InstallServiceAsync(folder, s);
                ZapretInfo.Text = ok
                    ? L.F("Готово: служба zapret работает со стратегией {0}.", s.Name)
                    : L.T("Не получилось: служба не установлена. Проверь, что согласился с запросом администратора, или открой service.bat.");
            }, accent: current);
            ZapretStrategies.Children.Add(chip);
        }

        ZapretActions.Children.Add(ZapretChip(L.T("Убрать службы"), async () =>
        {
            var ok = await Zapret.RemoveServicesAsync();
            ZapretInfo.Text = ok ? L.T("Службы Zapret и WinDivert удалены.")
                                 : L.T("Не получилось удалить службы — нужен запрос администратора.");
        }));
        ZapretActions.Children.Add(ZapretChip(L.T("Проверить статус"), () =>
        {
            var st = Zapret.GetStatus();
            ZapretInfo.Text = L.F("Служба zapret: {0}. WinDivert: {1}. winws.exe: {2}. Стратегия: {3}.",
                st.ServiceInstalled ? (st.ServiceRunning ? L.T("работает") : L.T("установлена, остановлена")) : L.T("не установлена"),
                st.WinDivertRunning ? L.T("работает") : L.T("не работает"),
                st.WinwsRunning ? L.T("запущен") : L.T("не запущен"),
                st.Strategy ?? "—");
            return Task.CompletedTask;
        }));
        ZapretActions.Children.Add(ZapretChip(L.T("Открыть Zapret (service.bat)"), () =>
        {
            Zapret.OpenServiceBat(folder);
            return Task.CompletedTask;
        }));

        BuildZapretSettings(folder);
    }

    private TextBlock ZapretRowLabel(string text) => new()
    {
        Text = text,
        FontSize = 12,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 8, 6),
        MinWidth = 150,
    };

    private void BuildZapretSettings(string folder)
    {
        // Game Filter: disabled / TCP / UDP / TCP+UDP (utils\game_filter.enabled)
        var (gameMode, _, _) = Zapret.ReadGameFilter(folder);
        var gameRow = new WrapPanel();
        gameRow.Children.Add(ZapretRowLabel(L.T("Game Filter")));
        foreach (var (mode, label) in new[]
        {
            (Zapret.GameMode.Disabled, L.T("выкл.")),
            (Zapret.GameMode.Tcp, "TCP"),
            (Zapret.GameMode.Udp, "UDP"),
            (Zapret.GameMode.TcpUdp, "TCP+UDP"),
        })
        {
            var m = mode;
            gameRow.Children.Add(ZapretChip((gameMode == m ? "✓ " : "") + label, () =>
            {
                Zapret.WriteGameFilter(folder, m);
                ZapretInfo.Text = L.T("Game Filter изменён. Перезапусти стратегию (выбери её выше ещё раз), чтобы применилось.");
                return Task.CompletedTask;
            }, accent: gameMode == m));
        }
        ZapretSettings.Children.Add(gameRow);

        // IPSet Filter: none / loaded / any (lists\ipset-all.txt)
        var ipsetMode = Zapret.ReadIpsetMode(folder);
        var ipsetRow = new WrapPanel();
        ipsetRow.Children.Add(ZapretRowLabel(L.T("IPSet Filter")));
        foreach (var (mode, label) in new[]
        {
            (Zapret.IpsetMode.None, "none"),
            (Zapret.IpsetMode.Loaded, "loaded"),
            (Zapret.IpsetMode.Any, "any"),
        })
        {
            var m = mode;
            ipsetRow.Children.Add(ZapretChip((ipsetMode == m ? "✓ " : "") + label, () =>
            {
                Zapret.WriteIpsetMode(folder, m);
                ZapretInfo.Text = L.T("IPSet Filter изменён. Перезапусти стратегию, чтобы применилось.");
                return Task.CompletedTask;
            }, accent: ipsetMode == m));
        }
        ZapretSettings.Children.Add(ipsetRow);

        // Auto-Update Check + the update helpers + tests/diagnostics
        var autoOn = Zapret.AutoUpdateCheck(folder);
        var misc = new WrapPanel();
        misc.Children.Add(ZapretChip(L.F("Автопроверка обновлений: {0}", autoOn ? L.T("вкл.") : L.T("выкл.")), () =>
        {
            Zapret.SetAutoUpdateCheck(folder, !autoOn);
            return Task.CompletedTask;
        }, accent: autoOn));
        misc.Children.Add(ZapretChip(L.T("Обновить список IPSet"), async () =>
        {
            ZapretInfo.Text = L.T("Скачиваю список IPSet…");
            var count = await Zapret.UpdateIpsetAsync(folder);
            ZapretInfo.Text = L.F("Список IPSet обновлён: {0} подсетей. Режим IPSet Filter теперь loaded.", count);
        }));
        misc.Children.Add(ZapretChip(L.T("Обновить файл hosts"), async () =>
        {
            var already = await Zapret.UpdateHostsAsync();
            ZapretInfo.Text = already
                ? L.T("Файл hosts уже актуальный.")
                : L.T("Открыл новый hosts в блокноте и папку с системным hosts: скопируй текст из блокнота в hosts (нужен редактор от имени администратора), как в service.bat.");
        }));
        misc.Children.Add(ZapretChip(L.T("Проверить обновления Zapret"), async () =>
        {
            var latest = await Zapret.LatestVersionAsync();
            var local = Zapret.LocalVersion(folder);
            ZapretInfo.Text = local != null && local == latest
                ? L.F("У тебя последняя версия Zapret ({0}).", latest)
                : L.F("Доступна версия Zapret {0} (у тебя {1}). Открою страницу релизов.", latest, local ?? "?");
            if (local == null || local != latest)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    $"https://github.com/{Zapret.Repo}/releases") { UseShellExecute = true });
        }));
        misc.Children.Add(ZapretChip(L.T("Тесты стратегий"), () =>
        {
            if (!Zapret.OpenTests(folder))
                ZapretInfo.Text = L.T("Не нашёл utils\\test zapret.ps1 — открой service.bat, там пункт Run Tests.");
            return Task.CompletedTask;
        }));
        misc.Children.Add(ZapretChip(L.T("Диагностика (в service.bat)"), () =>
        {
            Zapret.OpenServiceBat(folder);
            ZapretInfo.Text = L.T("Диагностика живёт в самом service.bat: пункт 11. Run Diagnostics.");
            return Task.CompletedTask;
        }));
        ZapretSettings.Children.Add(misc);

        // Replace active fakes: pick a bin\*.bin for each ACTIVE_* target
        var fakes = Zapret.FakeFiles(folder);
        if (fakes.Count > 0)
        {
            foreach (var active in new[] { "ACTIVE_DISCORD_UDP.bin", "ACTIVE_GAME_UDP.bin" })
            {
                var row = new WrapPanel();
                row.Children.Add(ZapretRowLabel(L.F("Фейк {0}", active.Replace("ACTIVE_", "").Replace(".bin", ""))));
                var box = new ComboBox
                {
                    Theme = (Avalonia.Styling.ControlTheme)this.FindResource("SoftCombo"),
                    Width = 250,
                    Margin = new Thickness(0, 0, 6, 6),
                    ItemsSource = fakes,
                    SelectedIndex = 0,
                };
                row.Children.Add(box);
                var target = active;
                row.Children.Add(ZapretChip(L.T("Заменить фейк"), () =>
                {
                    if (box.SelectedItem is string source)
                    {
                        Zapret.ReplaceActiveFake(folder, target, source);
                        ZapretInfo.Text = L.F("{0} заменён на {1}. Старый сохранён рядом с расширением .lagoon-backup. Перезапусти стратегию.", target, source);
                    }
                    return Task.CompletedTask;
                }));
                ZapretSettings.Children.Add(row);
            }
        }
    }
}

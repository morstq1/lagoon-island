using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The games launcher: a library with covers, found on the PC by itself (Steam, Epic, GOG,
/// game shortcuts) plus games added by hand. One click launches. Play time is only what the
/// island itself watched: a session it launched and saw end — never invented numbers.
/// </summary>
public partial class MainWindow
{
    private List<GameEntry>? _games;
    private bool _gamesLoading;
    private string _gamesSearch = "";
    private readonly Dictionary<string, ImageSource?> _coverCache = [];

    private void RenderGamesPage()
    {
        GamesPage.Children.Clear();

        var head = new Border { Style = (Style)FindResource("Tile"), Margin = new Thickness(0, 0, 0, 10) };
        var hs = new StackPanel();
        var titleRow = new DockPanel();
        var count = new TextBlock
        {
            Text = _games == null ? L.T("Ищу игры на этом ПК…") : L.F("игр: {0}", _games.Count),
            Style = (Style)FindResource("Muted"),
        };
        DockPanel.SetDock(count, Dock.Right);
        titleRow.Children.Add(count);
        titleRow.Children.Add(new TextBlock { Text = L.T("ИГРЫ"), Style = (Style)FindResource("Caption") });
        hs.Children.Add(titleRow);

        var tools = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var add = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Добавить игру…"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0) };
        add.Click += (_, _) => AddManualGame();
        DockPanel.SetDock(add, Dock.Right);
        tools.Children.Add(add);
        // Lagoon Launcher is a separate app in the island's ecosystem, sharing this library.
        // The button is always here: it opens the app when it sits beside the island (the
        // installer puts it there), and downloads it from the latest GitHub release otherwise.
        var openApp = new Button
        {
            Style = (Style)FindResource("AccentPill"), Content = L.T("Открыть Lagoon Launcher"),
            Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0),
            ToolTip = L.T("Отдельное приложение с той же библиотекой игр"),
        };
        openApp.Click += async (_, _) => await OpenOrDownloadLauncherAsync(openApp);
        DockPanel.SetDock(openApp, Dock.Right);
        tools.Children.Add(openApp);
        var refresh = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Обновить"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0) };
        refresh.Click += (_, _) => { _games = null; RenderGamesPage(); };
        DockPanel.SetDock(refresh, Dock.Right);
        tools.Children.Add(refresh);
        var search = new TextBox
        {
            Style = (Style)FindResource("SoftBox"), Height = 30, Text = _gamesSearch,
            ToolTip = L.T("Поиск по играм"),
        };
        search.TextChanged += (_, _) =>
        {
            _gamesSearch = search.Text;
            Dispatcher.BeginInvoke(RenderGamesList, System.Windows.Threading.DispatcherPriority.Background);
        };
        tools.Children.Add(search);
        hs.Children.Add(tools);

        var sorts = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var (id, name) in new[] { ("recent", L.T("Сначала недавние")), ("name", L.T("По имени")), ("played", L.T("По времени в игре")) })
        {
            var chip = new RadioButton
            {
                Style = (Style)FindResource("Segment"), GroupName = "GameSort", Content = name,
                IsChecked = _settings.GameSort == id, Margin = new Thickness(0, 0, 4, 4),
            };
            var captured = id;
            chip.Checked += (_, _) => { _settings.GameSort = captured; _settings.Save(); RenderGamesList(); };
            sorts.Children.Add(chip);
        }
        hs.Children.Add(sorts);
        head.Child = hs;
        GamesPage.Children.Add(head);

        GamesPage.Children.Add(new StackPanel { Name = "GamesListHost" });
        RenderGamesList();
        Remeasure();

        if (_games == null && !_gamesLoading)
        {
            _gamesLoading = true;
            _ = Task.Run(() =>
            {
                var found = GameLibrary.Discover();
                foreach (var manual in _settings.ManualGames)
                {
                    var parts = manual.Split('|', 2);
                    if (parts.Length == 2 && File.Exists(parts[1]))
                        found.Add(new GameEntry("manual:" + parts[1], parts[0], GameLibrary.SourceManual, parts[1],
                            Path.GetDirectoryName(parts[1]), null, parts[1]));
                }
                return found;
            }).ContinueWith(t =>
            {
                _gamesLoading = false;
                _games = t.IsFaulted ? [] : t.Result;
                if (t.IsFaulted) Log.Write("games: " + t.Exception?.InnerException?.Message);
                if (TabGames.IsChecked == true) RenderGamesPage();
                _ = FetchMissingCoversAsync();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    private StackPanel? GamesListHost =>
        GamesPage.Children.OfType<StackPanel>().FirstOrDefault(p => p.Name == "GamesListHost");

    private double GameMinutes(GameEntry g) =>
        _settings.GamePlay.TryGetValue(g.Id, out var v) && v.Length > 0 ? v[0] : 0;

    private double GameLastPlayed(GameEntry g) =>
        _settings.GamePlay.TryGetValue(g.Id, out var v) && v.Length > 1 ? v[1] : 0;

    private static string? LauncherExePath()
    {
        foreach (var dir in new[]
                 {
                     AppContext.BaseDirectory,
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lagoon"),
                 })
        {
            var exe = Path.Combine(dir, "LagoonLauncher.exe");
            if (File.Exists(exe)) return exe;
        }
        return null;
    }

    private bool _launcherDownloading;

    private async Task OpenOrDownloadLauncherAsync(Button button)
    {
        if (_launcherDownloading) return;
        try
        {
            var exe = LauncherExePath();
            if (exe == null)
            {
                _launcherDownloading = true;
                button.Content = L.T("Скачиваю Lagoon Launcher…");
                try
                {
                    exe = await Updater.DownloadLauncherAsync(new Progress<double>(
                        p => button.Content = L.F("Скачиваю Lagoon Launcher… {0:0}%", p * 100)));
                    ShowToast("\uE7FC", L.T("Lagoon Launcher скачан"), L.T("Открываю отдельное приложение"));
                }
                finally
                {
                    _launcherDownloading = false;
                    button.Content = L.T("Открыть Lagoon Launcher");
                }
            }
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Write("launcher open/download: " + ex.Message);
            ShowToast("\uE7BA", L.T("Не удалось скачать Lagoon Launcher"), ex.Message);
        }
    }

    /// <summary>Banners for games whose art is not on disk: Steam CDN / Epic catalog, cached locally.</summary>
    private async Task FetchMissingCoversAsync()
    {
        if (_games == null) return;
        var missing = _games.Where(g => CoverOf(g) == null
                                        && (g.CoverUrl != null || GameCovers.Cached(g) != null)).ToList();
        if (missing.Count == 0) return;
        bool changed = false;
        await Parallel.ForEachAsync(missing, new ParallelOptions { MaxDegreeOfParallelism = 4 },
            async (game, _) =>
            {
                var path = await GameCovers.EnsureAsync(game);
                if (path == null) return;
                Dispatcher.Invoke(() =>
                {
                    if (_games == null) return;
                    int i = _games.FindIndex(g => g.Id == game.Id);
                    if (i >= 0) { _games[i] = _games[i] with { CoverPath = path }; changed = true; }
                });
            });
        if (changed && TabGames.IsChecked == true) RenderGamesList();
    }

    private void RenderGamesList()
    {
        var host = GamesListHost;
        if (host == null) return;
        host.Children.Clear();
        if (_games == null)
        {
            host.Children.Add(new TextBlock { Text = L.T("Ищу игры на этом ПК…"), Style = (Style)FindResource("Muted"), Margin = new Thickness(4, 6, 0, 6) });
            Remeasure();
            return;
        }

        var games = _games
            .Where(g => _gamesSearch.Length == 0 || g.Name.Contains(_gamesSearch, StringComparison.OrdinalIgnoreCase))
            .ToList();
        games = _settings.GameSort switch
        {
            "name" => games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            "played" => games.OrderByDescending(GameMinutes).ThenBy(g => g.Name).ToList(),
            _ => games.OrderByDescending(GameLastPlayed).ThenBy(g => g.Name).ToList(),
        };

        if (games.Count == 0)
        {
            host.Children.Add(new Border
            {
                Style = (Style)FindResource("Tile"),
                Child = new TextBlock
                {
                    Text = _games.Count == 0
                        ? L.T("Игр не нашлось. Steam, Epic, Xbox и GOG остров ищет сам, а любую другую игру можно добавить кнопкой выше.")
                        : L.T("По этому запросу игр нет."),
                    Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap,
                },
            });
            Remeasure();
            return;
        }

        var recent = games.Where(g => GameLastPlayed(g) > 0).Take(4).ToList();
        if (recent.Count > 0 && _gamesSearch.Length == 0)
        {
            host.Children.Add(new TextBlock { Text = L.T("НЕДАВНО ИГРАЛИ"), Style = (Style)FindResource("Caption"), Margin = new Thickness(4, 0, 0, 8) });
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            foreach (var g in recent) row.Children.Add(GameCard(g));
            host.Children.Add(row);
        }

        host.Children.Add(new TextBlock { Text = L.T("БИБЛИОТЕКА"), Style = (Style)FindResource("Caption"), Margin = new Thickness(4, 2, 0, 8) });
        var grid = new WrapPanel();
        foreach (var g in games) grid.Children.Add(GameCard(g));
        host.Children.Add(grid);
        host.Children.Add(new TextBlock
        {
            Text = L.T("Время в игре остров считает только для сессий, которые сам запустил и дождался конца."),
            Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 8, 0, 0),
        });
        Remeasure();
    }

    private Border GameCard(GameEntry game)
    {
        var stack = new StackPanel();
        var cover = new Border { Height = 84, CornerRadius = new CornerRadius(12), ClipToBounds = true };
        var art = CoverOf(game);
        if (art != null)
        {
            // the banner is clipped to the card's rounded corners, so its edges stay smooth
            var img = new Image { Source = art, Stretch = Stretch.UniformToFill, SnapsToDevicePixels = true };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            img.Clip = new RectangleGeometry(new Rect(0, 0, 136, 84), 12, 12);
            cover.Child = img;
        }
        else
        {
            // no cover on disk: a calm gradient with the game's initial, not a fake picture
            int hash = Math.Abs(game.Name.GetHashCode());
            var c1 = Hsv(hash % 360, 0.55, 0.75);
            var c2 = Hsv((hash + 60) % 360, 0.65, 0.45);
            cover.Background = new LinearGradientBrush(c1, c2, 45);
            var icon = IconOf(game);
            cover.Child = icon != null
                ? new Image
                {
                    Source = icon, Width = 44, Height = 44,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                }
                : new TextBlock
                {
                    Text = game.Name.Length > 0 ? game.Name[..1].ToUpperInvariant() : "?",
                    FontSize = 34, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                };
        }
        stack.Children.Add(cover);

        var name = new TextBlock
        {
            Text = game.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 7, 2, 0),
        };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        stack.Children.Add(name);

        double minutes = GameMinutes(game);
        string played = minutes >= 60 ? L.F("{0:0.#} ч в игре", minutes / 60) : minutes >= 1 ? L.F("{0:0} мин в игре", minutes) : "";
        var sub = new TextBlock
        {
            Text = played.Length > 0 ? L.T(game.Source) + " · " + played : L.T(game.Source),
            FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 1, 2, 0),
        };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        stack.Children.Add(sub);

        var card = new Border
        {
            Width = 148, Margin = new Thickness(0, 0, 10, 12), Padding = new Thickness(6),
            CornerRadius = new CornerRadius(16), Cursor = Cursors.Hand, Child = stack,
            ToolTip = L.F("Играть: {0}", game.Name),
        };
        card.SetResourceReference(Border.BackgroundProperty, "ChipBg");
        card.MouseLeftButtonUp += (_, e) => { e.Handled = true; LaunchGame(game); };
        if (game.Id.StartsWith("manual:", StringComparison.Ordinal))
        {
            var menu = new ContextMenu();
            var remove = new MenuItem { Header = L.T("Убрать из библиотеки") };
            remove.Click += (_, _) =>
            {
                _settings.ManualGames.RemoveAll(m => m.EndsWith("|" + game.LaunchTarget, StringComparison.OrdinalIgnoreCase));
                _settings.Save();
                _games = null;
                RenderGamesPage();
            };
            menu.Items.Add(remove);
            card.ContextMenu = menu;
        }
        return card;
    }

    private static Color Hsv(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x),
            < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x),
        };
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }

    private ImageSource? IconOf(GameEntry game)
    {
        if (game.IconPath is not { Length: > 0 } exe || !File.Exists(exe)
            || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        if (_coverCache.TryGetValue("icon:" + exe, out var cached)) return cached;
        ImageSource? img = null;
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
            if (icon != null)
            {
                img = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(88, 88));
                img.Freeze();
            }
        }
        catch (Exception ex) { Log.Write("games: icon " + ex.GetType().Name); }
        _coverCache["icon:" + exe] = img;
        return img;
    }

    private ImageSource? CoverOf(GameEntry game)
    {
        string? path = game.CoverPath is { Length: > 0 } c && File.Exists(c) ? c
            : GameCovers.Cached(game)
            ?? (game.IconPath is { Length: > 0 } i && File.Exists(i) && !i.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? i
            : null);
        if (path == null) return null;
        if (_coverCache.TryGetValue(path, out var cached)) return cached;
        ImageSource? img = null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 296;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            img = bmp;
        }
        catch (Exception ex) { Log.Write("games: cover " + ex.GetType().Name); }
        _coverCache[path] = img;
        return img;
    }

    private void AddManualGame()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = L.T("Добавить игру"),
            Filter = L.T("Игра") + " (*.exe)|*.exe",
            DereferenceLinks = true,
        };
        if (dlg.ShowDialog() != true) return;
        string name = Path.GetFileNameWithoutExtension(dlg.FileName);
        _settings.ManualGames.RemoveAll(m => m.EndsWith("|" + dlg.FileName, StringComparison.OrdinalIgnoreCase));
        _settings.ManualGames.Add(name + "|" + dlg.FileName);
        _settings.Save();
        _games = null;
        RenderGamesPage();
    }

    private void LaunchGame(GameEntry game)
    {
        try
        {
            var psi = new ProcessStartInfo(game.LaunchTarget) { UseShellExecute = true };
            if (game.InstallDir is { Length: > 0 } dir && Directory.Exists(dir)) psi.WorkingDirectory = dir;
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            ShowToast("\uE7BA", L.T("Не удалось запустить игру"), ex.Message);
            return;
        }
        var play = _settings.GamePlay.TryGetValue(game.Id, out var v) && v.Length >= 2 ? v : [0, 0];
        play[1] = DateTimeOffset.Now.ToUnixTimeSeconds();
        _settings.GamePlay[game.Id] = play;
        _settings.Save();
        ShowToast("\uE7FC", L.F("Запускаю: {0}", game.Name), game.Source, ms: 3000);
        _ = WatchGameSessionAsync(game);
        RenderGamesList();
    }

    /// <summary>
    /// Counts a session the island launched: waits for a process from the game's folder to appear,
    /// then for it to end, and adds those minutes. If nothing appears, nothing is counted.
    /// </summary>
    private async Task WatchGameSessionAsync(GameEntry game)
    {
        string? dir = game.InstallDir;
        if (string.IsNullOrEmpty(dir) && game.LaunchTarget.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            dir = Path.GetDirectoryName(game.LaunchTarget);
        if (string.IsNullOrEmpty(dir)) return;
        var started = DateTime.Now;
        Process? proc = null;
        for (int i = 0; i < 60 && proc == null; i++)
        {
            await Task.Delay(2000);
            proc = await Task.Run(() => FindGameProcess(dir));
        }
        if (proc == null) return;
        try
        {
            await proc.WaitForExitAsync();
            double minutes = (DateTime.Now - started).TotalMinutes;
            if (minutes < 0.5) return;
            Dispatcher.Invoke(() =>
            {
                var play = _settings.GamePlay.TryGetValue(game.Id, out var v) && v.Length >= 2 ? v : [0, 0];
                play[0] += minutes;
                _settings.GamePlay[game.Id] = play;
                _settings.Save();
                if (TabGames.IsChecked == true) RenderGamesList();
            });
        }
        catch (Exception ex) { Log.Write("games: watch " + ex.GetType().Name); }
        finally { proc.Dispose(); }
    }

    private static Process? FindGameProcess(string dir)
    {
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                string? path = p.MainModule?.FileName;
                if (path != null && path.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    return p;
            }
            catch { /* other users' processes, system ones */ }
            p.Dispose();
        }
        return null;
    }
}

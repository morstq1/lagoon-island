using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Lagoon.Services;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace LagoonLauncher;

/// <summary>
/// Lagoon Launcher: the games library as its own app (the island itself has no games
/// tab). The discovery engine is GameLibrary.cs in this project; the data — manual
/// games, play time, sort order, a hand-picked Epic folder — lives in the shared
/// %APPDATA%\Lagoon\settings.json. One click on a card launches the game.
/// </summary>
public partial class MainWindow : Window
{
    private sealed record Section(string Id, string Title, string? Source);

    private static readonly Section[] Sections =
    [
        new("all", S.SectionAll, null),
        new("recent", S.SectionRecent, null),
        new("steam", GameLibrary.SourceSteam, GameLibrary.SourceSteam),
        new("epic", GameLibrary.SourceEpic, GameLibrary.SourceEpic),
        new("xbox", GameLibrary.SourceXbox, GameLibrary.SourceXbox),
        new("gog", GameLibrary.SourceGog, GameLibrary.SourceGog),
        new("manual", S.SectionManual, GameLibrary.SourceManual),
    ];

    private List<GameEntry> _games = [];
    private EpicDiagnostics _epic = EpicDiagnostics.Empty;
    private Dictionary<string, (double Minutes, double LastPlayed)> _play = [];
    private string _section = "all";
    private string _sort = "recent";
    private bool _loading;
    private readonly Dictionary<string, ImageSource?> _imageCache = [];
    private readonly Dictionary<string, TextBlock> _navCounts = [];

    public MainWindow()
    {
        InitializeComponent();
        Title = S.AppTitle;
        Subtitle.Text = S.LibraryTitle;
        SearchHint.Text = S.SearchHint;
        AddButton.Content = S.AddGame;
        RefreshButton.Content = S.Refresh;
        SidebarNote.Text = S.PlayTimeNote;
        _sort = SharedData.GameSort();

        BuildNav();
        BuildSortChips();

        SearchBox.TextChanged += (_, _) =>
        {
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            RenderList();
        };
        AddButton.Click += (_, _) => AddManualGame();
        RefreshButton.Click += (_, _) => Reload();
        EpicPickButton.Content = S.EpicPickFolder;
        EpicForgetButton.Content = S.EpicForgetFolder;
        EpicPickButton.Click += (_, _) => PickEpicFolder();
        EpicForgetButton.Click += (_, _) => { SharedData.SetEpicFolder(""); Reload(); };
        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaxButton.Click += (_, _) => WindowState =
            WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        CloseButton.Click += (_, _) => Close();
        StateChanged += (_, _) =>
        {
            // a maximized borderless window overhangs the screen by the resize border
            Root.Margin = WindowState == WindowState.Maximized ? new Thickness(6) : new Thickness(0);
            Root.CornerRadius = WindowState == WindowState.Maximized
                ? new CornerRadius(0) : new CornerRadius(16);
            MaxButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        };
        // play time may have changed in the island while this window sat in the background
        Activated += (_, _) => { if (!_loading) { _play = SharedData.GamePlay(); RenderList(); } };

        Reload();
    }

    // ---------- sidebar and sort ----------

    private void BuildNav()
    {
        foreach (var section in Sections)
        {
            var count = new TextBlock
            {
                Foreground = (Brush)FindResource("Fg3"), FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
            };
            _navCounts[section.Id] = count;
            var row = new DockPanel();
            DockPanel.SetDock(count, Dock.Right);
            row.Children.Add(count);
            row.Children.Add(new TextBlock { Text = section.Title, VerticalAlignment = VerticalAlignment.Center });

            var item = new RadioButton
            {
                Style = (Style)FindResource("NavItem"), GroupName = "Section",
                Content = row, IsChecked = section.Id == _section, Margin = new Thickness(0, 0, 0, 2),
            };
            var captured = section.Id;
            item.Checked += (_, _) => { _section = captured; RenderList(); };
            NavHost.Children.Add(item);
        }
    }

    private void BuildSortChips()
    {
        foreach (var (id, title) in new[]
                 { ("recent", S.SortRecent), ("name", S.SortName), ("played", S.SortPlayed) })
        {
            var chip = new RadioButton
            {
                Style = (Style)FindResource("SortChip"), GroupName = "Sort", Content = title,
                IsChecked = _sort == id, Margin = new Thickness(0, 0, 8, 0),
            };
            var captured = id;
            chip.Checked += (_, _) =>
            {
                _sort = captured;
                SharedData.SetGameSort(captured);
                RenderList();
            };
            SortHost.Children.Add(chip);
        }
    }

    // ---------- loading ----------

    private void Reload()
    {
        if (_loading) return;
        _loading = true;
        RefreshButton.IsEnabled = false;
        StatusLabel.Text = S.Searching;
        var epicFolder = SharedData.EpicFolder();
        _ = Task.Run(() =>
        {
            var result = GameLibrary.Discover(epicFolder.Length > 0 ? epicFolder : null);
            var found = result.Games;
            foreach (var (name, path) in SharedData.ManualGames())
                found.Add(new GameEntry("manual:" + path, name, GameLibrary.SourceManual, path,
                    Path.GetDirectoryName(path), null, path));
            return (found, result.Epic);
        }).ContinueWith(t =>
        {
            _loading = false;
            RefreshButton.IsEnabled = true;
            if (t.IsFaulted)
                Log.Write("launcher: discover " + t.Exception?.InnerException?.Message);
            _games = t.IsFaulted ? [] : t.Result.found;
            _epic = t.IsFaulted ? EpicDiagnostics.Empty : t.Result.Epic;
            _play = SharedData.GamePlay();
            RenderList();
            _ = FetchMissingCoversAsync();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>Banners not on disk yet (Steam CDN / Epic catalog), cached beside the island's.</summary>
    private async Task FetchMissingCoversAsync()
    {
        var missing = _games.Where(g => ImageOf(g.CoverPath) == null && ImageOf(GameCovers.Cached(g)) == null
                                        && g.CoverUrl != null).ToList();
        if (missing.Count == 0) return;
        bool changed = false;
        await Parallel.ForEachAsync(missing, new ParallelOptions { MaxDegreeOfParallelism = 4 },
            async (game, _) =>
            {
                var path = await GameCovers.EnsureAsync(game);
                if (path == null) return;
                Dispatcher.Invoke(() =>
                {
                    int i = _games.FindIndex(g => g.Id == game.Id);
                    if (i >= 0) { _games[i] = _games[i] with { CoverPath = path }; changed = true; }
                });
            });
        if (changed) RenderList();
    }

    private double Minutes(GameEntry g) => _play.TryGetValue(g.Id, out var v) ? v.Minutes : 0;
    private double LastPlayed(GameEntry g) => _play.TryGetValue(g.Id, out var v) ? v.LastPlayed : 0;

    private List<GameEntry> SectionGames(string sectionId) => sectionId switch
    {
        "all" => _games,
        "recent" => _games.Where(g => LastPlayed(g) > 0).ToList(),
        _ => _games.Where(g => g.Source == Sections.First(s => s.Id == sectionId).Source).ToList(),
    };

    private void RenderList()
    {
        foreach (var section in Sections)
        {
            var n = SectionGames(section.Id).Count;
            _navCounts[section.Id].Text = n.ToString();
        }

        var search = SearchBox.Text.Trim();
        var games = SectionGames(_section)
            .Where(g => search.Length == 0 || g.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .ToList();
        games = _sort switch
        {
            "name" => games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            "played" => games.OrderByDescending(Minutes)
                .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            _ => games.OrderByDescending(LastPlayed)
                .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
        };

        CountLabel.Text = _loading ? "" : S.GamesCount(games.Count);
        StatusLabel.Text = _loading ? S.Searching : "";
        GridHost.Children.Clear();
        foreach (var game in games) GridHost.Children.Add(GameCard(game));

        bool showEpic = games.Count == 0 && !_loading && search.Length == 0 && _section == "epic";
        EpicPanel.Visibility = showEpic ? Visibility.Visible : Visibility.Collapsed;
        if (showEpic)
        {
            EpicReportLabel.Text = S.EpicReport(_epic);
            EpicForgetButton.Visibility = string.IsNullOrWhiteSpace(_epic.ManualFolder)
                ? Visibility.Collapsed : Visibility.Visible;
        }
        EmptyLabel.Visibility = games.Count == 0 && !_loading && !showEpic
            ? Visibility.Visible : Visibility.Collapsed;
        if (games.Count == 0)
            EmptyLabel.Text = search.Length > 0 ? S.EmptySearch
                : _games.Count == 0 ? S.EmptyLibrary
                : _section switch
                {
                    "recent" => S.EmptyRecent,
                    "xbox" => S.EmptyXbox,
                    "manual" => S.EmptyManual,
                    _ => S.EmptySection,
                };
    }

    // ---------- cards ----------

    private Border GameCard(GameEntry game)
    {
        var stack = new StackPanel();
        stack.Children.Add(Cover(game));

        var name = new TextBlock
        {
            Text = game.Name, FontSize = 13, FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 9, 2, 0),
            Foreground = (Brush)FindResource("Fg"),
        };
        stack.Children.Add(name);

        var played = S.PlayedFor(Minutes(game));
        var last = S.LastPlayed(LastPlayed(game));
        var sub = new TextBlock
        {
            Text = played.Length > 0 ? $"{game.Source} · {played}" : game.Source,
            FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(2, 2, 2, 0), Foreground = (Brush)FindResource("Fg2"),
        };
        stack.Children.Add(sub);
        if (last.Length > 0)
            stack.Children.Add(new TextBlock
            {
                Text = last, FontSize = 11.5, Margin = new Thickness(2, 1, 2, 0),
                Foreground = (Brush)FindResource("Fg2"),
            });

        var card = new Border
        {
            Style = (Style)FindResource("GameCard"), Width = 184,
            Margin = new Thickness(0, 0, 14, 14), Child = stack,
            ToolTip = $"{S.Play}: {game.Name}",
        };
        card.MouseLeftButtonUp += (_, e) => { e.Handled = true; LaunchGame(game); };

        var menu = new ContextMenu();
        var play = new MenuItem { Header = S.Play };
        play.Click += (_, _) => LaunchGame(game);
        menu.Items.Add(play);
        if (game.InstallDir is { Length: > 0 } dir && Directory.Exists(dir))
        {
            var open = new MenuItem { Header = S.OpenFolder };
            open.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); }
                catch (Exception ex) { Log.Write("launcher: open folder " + ex.GetType().Name); }
            };
            menu.Items.Add(open);
        }
        if (game.Id.StartsWith("manual:", StringComparison.Ordinal))
        {
            var remove = new MenuItem { Header = S.RemoveFromLibrary };
            remove.Click += (_, _) =>
            {
                SharedData.RemoveManualGame(game.LaunchTarget);
                Reload();
            };
            menu.Items.Add(remove);
        }
        card.ContextMenu = menu;
        return card;
    }

    private Grid Cover(GameEntry game)
    {
        var cover = new Border
        {
            Height = 232, CornerRadius = new CornerRadius(12), ClipToBounds = true,
        };
        var art = ImageOf(game.CoverPath) ?? ImageOf(GameCovers.Cached(game));
        if (art != null)
        {
            var img = new Image { Source = art, Stretch = Stretch.UniformToFill, SnapsToDevicePixels = true };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            img.Clip = new RectangleGeometry(new Rect(0, 0, 164, 232), 12, 12);
            cover.Child = img;
        }
        else
        {
            // no cover on disk: a calm gradient with the game's initial (or its icon), never a fake picture
            var hash = Math.Abs(game.Name.GetHashCode());
            cover.Background = new LinearGradientBrush(
                Hsv(hash % 360, 0.55, 0.7), Hsv((hash + 60) % 360, 0.65, 0.42), 45);
            var icon = ImageOf(IsImageFile(game.IconPath) ? game.IconPath : null);
            cover.Child = icon != null
                ? new Image
                {
                    Source = icon, Width = 56, Height = 56,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                }
                : new TextBlock
                {
                    Text = game.Name.Length > 0 ? game.Name[..1].ToUpperInvariant() : "?",
                    FontSize = 56, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
        }

        // green play badge, shown while the card is hovered
        var badge = new Border
        {
            Width = 46, Height = 46, CornerRadius = new CornerRadius(23),
            Background = (Brush)FindResource("Accent"), Opacity = 0,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Polygon
            {
                Fill = Brushes.White, Points = [new Point(0, 0), new Point(0, 16), new Point(14, 8)],
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0),
            },
        };
        var host = new Grid();
        host.Children.Add(cover);
        host.Children.Add(badge);
        host.MouseEnter += (_, _) => badge.Opacity = 1;
        host.MouseLeave += (_, _) => badge.Opacity = 0;
        return host;
    }

    private static bool IsImageFile(string? path) =>
        path is { Length: > 0 } &&
        (path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase));

    private ImageSource? ImageOf(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        if (_imageCache.TryGetValue(path, out var cached)) return cached;
        ImageSource? img = null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 336;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            img = bmp;
        }
        catch (Exception ex) { Log.Write("launcher: cover " + ex.GetType().Name); }
        _imageCache[path] = img;
        return img;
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

    // ---------- adding and launching ----------

    /// <summary>Epic games were not found: let the user point at the Epic folder and remember it.</summary>
    private void PickEpicFolder()
    {
        var dlg = new OpenFolderDialog { Title = S.EpicPickFolderTitle };
        if (!string.IsNullOrWhiteSpace(_epic.ManualFolder) && Directory.Exists(_epic.ManualFolder))
            dlg.InitialDirectory = _epic.ManualFolder;
        if (dlg.ShowDialog(this) != true) return;
        SharedData.SetEpicFolder(dlg.FolderName);
        Reload();
    }

    private void AddManualGame()
    {
        var dlg = new OpenFileDialog
        {
            Title = S.AddGameDialogTitle,
            Filter = S.AddGameDialogFilter,
            DereferenceLinks = true,
        };
        if (dlg.ShowDialog(this) != true) return;
        SharedData.AddManualGame(Path.GetFileNameWithoutExtension(dlg.FileName), dlg.FileName);
        Reload();
    }

    private void LaunchGame(GameEntry game)
    {
        try
        {
            var psi = new ProcessStartInfo(game.LaunchTarget) { UseShellExecute = true };
            if (game.InstallDir is { Length: > 0 } dir && Directory.Exists(dir))
                psi.WorkingDirectory = dir;
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, S.LaunchFailed,
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        SharedData.TouchPlayed(game.Id);
        _play = SharedData.GamePlay();
        RenderList();
        _ = WatchGameSessionAsync(game);
    }

    /// <summary>
    /// Counts a session this launcher started, the same way the island does: waits for a
    /// process from the game's folder to appear, then for it to end, and adds those
    /// minutes to the shared GamePlay. If nothing appears, nothing is counted.
    /// </summary>
    private async Task WatchGameSessionAsync(GameEntry game)
    {
        string? dir = game.InstallDir;
        if (string.IsNullOrEmpty(dir) && game.LaunchTarget.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            dir = Path.GetDirectoryName(game.LaunchTarget);
        if (string.IsNullOrEmpty(dir)) return;
        var started = DateTime.Now;
        Process? proc = null;
        for (var i = 0; i < 60 && proc == null; i++)
        {
            await Task.Delay(2000);
            proc = await Task.Run(() => FindGameProcess(dir));
        }
        if (proc == null) return;
        try
        {
            await proc.WaitForExitAsync();
            var minutes = (DateTime.Now - started).TotalMinutes;
            if (minutes < 0.5) return;
            SharedData.AddPlayMinutes(game.Id, minutes);
            Dispatcher.Invoke(() => { _play = SharedData.GamePlay(); RenderList(); });
        }
        catch (Exception ex) { Log.Write("launcher: watch " + ex.GetType().Name); }
        finally { proc.Dispose(); }
    }

    private static Process? FindGameProcess(string dir)
    {
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                var path = p.MainModule?.FileName;
                if (path != null && path.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    return p;
            }
            catch { /* other users' processes, system ones */ }
            p.Dispose();
        }
        return null;
    }
}

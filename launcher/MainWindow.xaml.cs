using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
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
/// tab). The look is a mix of the two big launchers in the island's skin — Epic's top
/// bar and cover grid, Steam's left game list and game page — and it follows the
/// island's theme from the shared settings.json, New Year garland and all. No
/// accounts, so no friends/community: only the games actually on this PC.
/// </summary>
public partial class MainWindow : Window
{
    private sealed record Section(string Id, string Title, string? Source);

    private static Section[] TopSections =>
    [
        new("all", S.NavLibrary, null),
        new("recent", S.NavRecent, null),
        new("favorites", S.NavFavorites, null),
    ];

    private static Section[] Categories =>
    [
        new("favorites", S.SectionFavorites, null),
        new("steam", GameLibrary.SourceSteam, GameLibrary.SourceSteam),
        new("epic", GameLibrary.SourceEpic, GameLibrary.SourceEpic),
        new("xbox", GameLibrary.SourceXbox, GameLibrary.SourceXbox),
        new("gog", GameLibrary.SourceGog, GameLibrary.SourceGog),
        new("manual", S.SectionManual, GameLibrary.SourceManual),
        new("shortcut", S.SectionShortcut, GameLibrary.SourceShortcut),
    ];

    private List<GameEntry> _games = [];
    private EpicDiagnostics _epic = EpicDiagnostics.Empty;
    private Dictionary<string, (double Minutes, double LastPlayed)> _play = [];
    private HashSet<string> _favorites = [];
    private string _section = "all";
    private string _sort = "recent";
    private string? _openGameId;
    private bool _loading;
    private bool _scanFailed;
    private readonly Dictionary<(string Path, int Width), BitmapSource> _imageCache = [];
    private readonly HashSet<string> _badImagePaths = new(StringComparer.OrdinalIgnoreCase);
    private long _imageCacheBytes;
    private IDisposable? _themeWatcher;
    private readonly DispatcherTimer _themePoll = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private bool _searchListOnly;
    private readonly DispatcherTimer _coverRefresh = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _coverCancellation;
    private Task _coverTask = Task.CompletedTask;
    private bool _closed;
    private int _reloadGeneration;
    private SharedData.IslandLook? _lastLook;
    private bool? _lastNewYear;
    private readonly HashSet<string> _watchedGames = new(StringComparer.Ordinal);

    public MainWindow()
    {
        InitializeComponent();
        Title = S.AppTitle;
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(S.Culture.IetfLanguageTag);
        SearchHint.Text = S.SearchHint;
        ListSearchHint.Text = S.ListSearchHint;
        AddButton.ToolTip = S.AddGame;
        RefreshButton.ToolTip = S.Refresh;
        // vector icons everywhere; icon-font glyphs showed as tofu boxes
        SearchIcon.Content = Icons.View(IconKind.Search, 15, (Brush)FindResource("Fg3"));
        ListSearchIcon.Content = Icons.View(IconKind.Search, 15, (Brush)FindResource("Fg3"));
        AddButton.Content = Icons.View(IconKind.Plus, 17);
        RefreshButton.Content = Icons.View(IconKind.Refresh, 16);
        MinButton.Content = Icons.View(IconKind.Minimize, 15);
        MaxButton.Content = Icons.View(IconKind.Maximize, 13);
        CloseButton.Content = Icons.View(IconKind.Close, 14);
        SidebarNote.Text = S.PlayTimeNote;
        _sort = SharedData.GameSort();
        _favorites = SharedData.GameFavorites();

        BuildTopNav();
        BuildSortChips();
        ApplyIslandTheme();
        _themeWatcher = ThemeSync.Watch(ApplyIslandTheme);
        _themePoll.Tick += (_, _) => ApplyIslandTheme();
        _themePoll.Start();
        _searchTimer.Tick += (_, _) => { _searchTimer.Stop(); if (_searchListOnly) RenderList(); else RenderAll(); };
        _coverRefresh.Tick += (_, _) => { _coverRefresh.Stop(); if (!_closed) RenderAll(); };
        AutomationProperties.SetName(SearchBox, S.SearchHint);
        AutomationProperties.SetName(ListSearchBox, S.ListSearchHint);
        AutomationProperties.SetName(AddButton, S.AddGame);
        AutomationProperties.SetName(RefreshButton, S.Refresh);
        AutomationProperties.SetName(MinButton, S.Minimize);
        AutomationProperties.SetName(MaxButton, S.Maximize);
        AutomationProperties.SetName(CloseButton, S.CloseWindow);

        SearchBox.TextChanged += (_, _) =>
        {
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _searchListOnly = false; _searchTimer.Stop(); _searchTimer.Start();
        };
        ListSearchBox.TextChanged += (_, _) =>
        {
            ListSearchHint.Visibility = ListSearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _searchListOnly = true; _searchTimer.Stop(); _searchTimer.Start();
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
            Root.Margin = WindowState == WindowState.Maximized ? new Thickness(6) : new Thickness(0);
            Root.CornerRadius = WindowState == WindowState.Maximized
                ? new CornerRadius(0) : new CornerRadius(16);
            Festive.SetMinimized(WindowState == WindowState.Minimized);
            AutomationProperties.SetName(MaxButton, WindowState == WindowState.Maximized ? S.Restore : S.Maximize);
            MaxButton.Content = Icons.View(
                WindowState == WindowState.Maximized ? IconKind.Restore : IconKind.Maximize, 13);
        };
        Activated += (_, _) =>
        {
            if (_loading) return;
            _play = SharedData.GamePlay();
            _favorites = SharedData.GameFavorites();
            ApplyIslandTheme();
            RenderAll();
        };
        Closed += (_, _) =>
        {
            _closed = true;
            _lifetime.Cancel();
            _coverCancellation?.Cancel();
            _themeWatcher?.Dispose();
            _themePoll.Stop(); _searchTimer.Stop(); _coverRefresh.Stop();
            Festive.SetMinimized(true);
            _imageCache.Clear();
        };

        Loaded += (_, _) => Reload();
    }

    /// <summary>Dresses like the island: its colours, accent, winter scene, New Year mode.</summary>
    private void ApplyIslandTheme()
    {
        if (_closed) return;
        var look = SharedData.Look() ?? _lastLook;
        if (look == null) return;
        var newYearNow = ThemeSync.NewYearEffective(look.NewYearMode, DateTime.Now);
        if (look == _lastLook && newYearNow == _lastNewYear) return;
        _lastLook = look;
        _lastNewYear = newYearNow;
        var (newYear, winter, bg) = ThemeSync.Apply(look);
        Festive.SetLook(newYear, winter, bg, look.MotionMode != "off" && SystemParameters.ClientAreaAnimation);
    }

    // ---------- top bar and sort ----------

    private void BuildTopNav()
    {
        foreach (var section in TopSections)
        {
            var item = new RadioButton
            {
                Style = (Style)FindResource("TopNav"), GroupName = "TopSection",
                Content = section.Title, IsChecked = section.Id == _section,
                Margin = new Thickness(0, 0, 6, 0),
            };
            var captured = section.Id;
            item.Checked += (_, _) => { _section = captured; CloseGamePage(); RenderAll(); };
            TopNavHost.Children.Add(item);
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
                RenderGrid();
            };
            SortHost.Children.Add(chip);
        }
    }

    // ---------- loading ----------

    private async void Reload()
    {
        if (_loading || _closed) return;
        _loading = true;
        _scanFailed = false;
        int generation = ++_reloadGeneration;
        _coverCancellation?.Cancel();
        _coverRefresh.Stop();
        RefreshButton.IsEnabled = false;
        StatusLabel.Text = S.Searching;
        try
        {
            _badImagePaths.Clear();
            if (_games.Count == 0)
            {
                // Show the window first and read the disk cache off the dispatcher.
                var cached = await Task.Run(() => LibraryCache.Load(), _lifetime.Token);
                if (_closed) return;
                _games = cached;
                _play = SharedData.GamePlay();
                if (_games.Count > 0) RenderAll();
            }
            var result = await Task.Run(() =>
            {
                var epicFolder = SharedData.EpicFolder();
                var discovered = GameLibrary.Discover(epicFolder.Length > 0 ? epicFolder : null);
                var found = discovered.Games;
                foreach (var (name, path) in SharedData.ManualGames())
                    found.Add(new GameEntry("manual:" + path, name, GameLibrary.SourceManual, path,
                        Path.GetDirectoryName(path), null, path));
                var distinct = found.DistinctBy(g => g.Id, StringComparer.Ordinal).ToList();
                LibraryCache.Save(distinct);
                return (Games: distinct, Epic: discovered.Epic);
            }, _lifetime.Token);
            if (_closed) return;
            _games = result.Games;
            _epic = result.Epic;
        }
        catch (OperationCanceledException) when (_closed) { return; }
        catch (Exception ex)
        {
            // A failed scan keeps the previous library.
            _scanFailed = true;
            Log.Write("launcher: discover " + ex.GetType().Name);
        }
        finally
        {
            _loading = false;
            if (!_closed) RefreshButton.IsEnabled = true;
        }
        if (_closed) return;
        _play = SharedData.GamePlay();
        _favorites = SharedData.GameFavorites();
        RenderAll();
        // Wait for the previous workers to stop before starting a new generation.
        try { await _coverTask; }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Write("launcher: covers " + ex.GetType().Name); }
        if (_closed || _loading || generation != _reloadGeneration) return;
        _coverCancellation?.Dispose();
        _coverCancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _coverTask = FetchMissingCoversAsync(_coverCancellation.Token);
    }

    private async Task FetchMissingCoversAsync(CancellationToken token)
    {
        var games = _games.ToArray();
        var bad = _badImagePaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        try
        {
            var missing = await Task.Run(() => games.Where(g =>
            {
                bool Usable(string? p) => !string.IsNullOrEmpty(p) && !bad.Contains(p) && File.Exists(p);
                return !Usable(g.CoverPath) && !Usable(GameCovers.Cached(g));
            }).ToList(), token);
            await Parallel.ForEachAsync(missing, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token },
                async (game, ct) =>
                {
                    var path = await GameCovers.EnsureAsync(game, ct);
                    if (path == null) return;
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (_closed || ct.IsCancellationRequested) return;
                        int i = _games.FindIndex(g => g.Id == game.Id);
                        if (i < 0) return;
                        _badImagePaths.Remove(path);
                        _games[i] = _games[i] with { CoverPath = path };
                        // Display finished covers in small batches, not only after the slowest request.
                        if (!_coverRefresh.IsEnabled) _coverRefresh.Start();
                    }, DispatcherPriority.Background, ct);
                });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Log.Write("launcher: covers " + ex.GetType().Name); }
    }

    private double Minutes(GameEntry g) => _play.TryGetValue(g.Id, out var v) ? v.Minutes : 0;
    private double LastPlayed(GameEntry g) => _play.TryGetValue(g.Id, out var v) ? v.LastPlayed : 0;

    private List<GameEntry> SectionGames(string sectionId) => sectionId switch
    {
        "all" => _games,
        "recent" => _games.Where(g => LastPlayed(g) > 0).ToList(),
        "favorites" => _games.Where(g => _favorites.Contains(g.Id)).ToList(),
        _ => _games.Where(g => g.Source == Categories.First(s => s.Id == sectionId).Source).ToList(),
    };

    private List<GameEntry> Sorted(IEnumerable<GameEntry> games) => _sort switch
    {
        "name" => games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
        "played" => games.OrderByDescending(Minutes)
            .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
        _ => games.OrderByDescending(LastPlayed)
            .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
    };

    private void RenderAll()
    {
        RenderList();
        RenderGrid();
        if (_openGameId != null) RenderGamePage();
    }

    // ---------- left list (Steam-style) ----------

    private void RenderList()
    {
        ListHost.Children.Clear();
        var query = ListSearchBox.Text.Trim();
        if (query.Length == 0) query = SearchBox.Text.Trim();
        foreach (var category in Categories)
        {
            var games = Sorted(SectionGames(category.Id)
                .Where(g => query.Length == 0 || g.Name.Contains(query, StringComparison.OrdinalIgnoreCase)));
            if (games.Count == 0 && query.Length > 0) continue;

            var header = new DockPanel { Margin = new Thickness(6, 14, 6, 5) };
            var count = new TextBlock
            {
                Text = games.Count.ToString(), FontSize = 11.5,
                Foreground = (Brush)FindResource("Fg3"), VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(count, Dock.Right);
            header.Children.Add(count);
            header.Children.Add(new TextBlock
            {
                Text = category.Title.ToUpperInvariant(), FontSize = 11,
                FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Fg3"),
                VerticalAlignment = VerticalAlignment.Center,
            });
            ListHost.Children.Add(header);

            foreach (var game in games) ListHost.Children.Add(ListRow(game));
        }
    }

    private RadioButton ListRow(GameEntry game)
    {
        var row = new DockPanel();
        var icon = CoverThumb(game, 26);
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        if (_favorites.Contains(game.Id))
        {
            var star = Icons.View(IconKind.Star, 13, (Brush)FindResource("StarGold"), filled: true);
            star.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(star, Dock.Right);
            row.Children.Add(star);
        }
        row.Children.Add(new TextBlock
        {
            Text = game.Name, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0),
        });

        var item = new RadioButton
        {
            Style = (Style)FindResource("ListRow"), GroupName = "GameList",
            Content = row, IsChecked = game.Id == _openGameId,
            Margin = new Thickness(0, 0, 0, 1), ToolTip = game.Name,
        };
        var captured = game;
        AutomationProperties.SetName(item, game.Name);
        item.Checked += (_, _) => OpenGamePage(captured, updateList: false);
        item.ContextMenu = GameMenu(game);
        return item;
    }

    /// <summary>A small square thumb for the list: the cover, else the icon, else the initial.</summary>
    private Border CoverThumb(GameEntry game, double size)
    {
        var thumb = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(6), ClipToBounds = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var art = ImageOf(game.CoverPath, 64) ?? ImageOf(GameCovers.Cached(game), 64);
        if (art != null)
        {
            var img = new Image { Source = art, Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            img.Clip = new RectangleGeometry(new Rect(0, 0, size, size), 6, 6);
            thumb.Child = img;
        }
        else
        {
            thumb.Background = PlaceholderBrush(game);
            thumb.Child = Icons.View(IconKind.Gamepad, size * 0.65, Brushes.White);
        }
        return thumb;
    }

    // ---------- cover grid (Epic-style) ----------

    private void RenderGrid()
    {
        var search = SearchBox.Text.Trim();
        var games = Sorted(SectionGames(_section)
            .Where(g => search.Length == 0 || g.Name.Contains(search, StringComparison.OrdinalIgnoreCase)));

        CountLabel.Text = _loading ? "" : S.GamesCount(games.Count);
        StatusLabel.Text = _loading ? S.Searching : _scanFailed ? S.ScanFailed : "";
        GridHost.Children.Clear();
        foreach (var game in games) GridHost.Children.Add(GameCard(game));

        bool showEpic = games.Count == 0 && !_loading && search.Length == 0 && _section == "all"
                        && SectionGames("epic").Count == 0 && _games.Count > 0;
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
                    "favorites" => S.EmptyFavorites,
                    _ => S.EmptySection,
                };
    }

    private Border GameCard(GameEntry game)
    {
        var stack = new StackPanel();
        stack.Children.Add(Cover(game, 196, 262, showPlayBadge: true));

        stack.Children.Add(new TextBlock
        {
            Text = game.Name, FontSize = 13.5, FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 10, 2, 0),
            Foreground = (Brush)FindResource("Fg"),
        });
        var played = S.PlayedFor(Minutes(game));
        stack.Children.Add(new TextBlock
        {
            Text = played.Length > 0 ? $"{S.SourceName(game.Source)} · {played}" : S.SourceName(game.Source),
            FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(2, 2, 2, 0), Foreground = (Brush)FindResource("Fg2"),
        });

        var card = new Border
        {
            Width = 198, Margin = new Thickness(0, 0, 18, 20), Child = stack,
            Cursor = Cursors.Hand, ToolTip = game.Name, Background = Brushes.Transparent,
            Focusable = true, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent,
        };
        AutomationProperties.SetName(card, game.Name);
        card.GotKeyboardFocus += (_, _) => card.BorderBrush = (Brush)FindResource("AccentBlue");
        card.LostKeyboardFocus += (_, _) => card.BorderBrush = Brushes.Transparent;
        card.KeyDown += (_, e) =>
        {
            if (e.OriginalSource == card && e.Key is Key.Enter or Key.Space)
            { e.Handled = true; OpenGamePage(game); }
        };
        card.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenGamePage(game); };
        card.MouseEnter += (_, _) => card.Opacity = 0.92;
        card.MouseLeave += (_, _) => card.Opacity = 1;
        card.ContextMenu = GameMenu(game);
        return card;
    }

    /// <summary>The vertical banner with a platform badge in the corner and a hover star.</summary>
    private Grid Cover(GameEntry game, double width, double height, bool showPlayBadge)
    {
        var cover = new Border
        {
            Width = width, Height = height, CornerRadius = new CornerRadius(14), ClipToBounds = true,
            BorderBrush = (Brush)FindResource("TileStroke"), BorderThickness = new Thickness(1),
        };
        var art = ImageOf(game.CoverPath, 400) ?? ImageOf(GameCovers.Cached(game), 400);
        if (art != null)
        {
            // wide header art (newer Steam games) would be cropped to ribbons by a plain
            // fill: a blurred fill behind, the whole banner fitted on top of it
            var layers = new Grid();
            var backdrop = new Image { Source = art, Stretch = Stretch.UniformToFill };
            backdrop.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 28 };
            layers.Children.Add(backdrop);
            layers.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x59, 0, 0, 0)),
            });
            var img = new Image { Source = art, Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            layers.Children.Add(img);
            layers.Clip = new RectangleGeometry(new Rect(0, 0, width, height), 14, 14);
            cover.Child = layers;
        }
        else
        {
            cover.Background = PlaceholderBrush(game);
            var icon = ImageOf(IsImageFile(game.IconPath) ? game.IconPath : null);
            cover.Child = icon != null
                ? new Image
                {
                    Source = icon, Width = 64, Height = 64,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                }
                : new TextBlock
                {
                    Text = game.Name.Length > 0 ? game.Name[..1].ToUpperInvariant() : "?",
                    FontSize = 64, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
        }

        var host = new Grid { Width = width, Height = height,
            Clip = new RectangleGeometry(new Rect(0, 0, width, height), 14, 14) };
        host.Children.Add(cover);

        // platform badge, top-left corner
        var badge = new Border
        {
            CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 3, 7, 3),
            Background = new SolidColorBrush(Color.FromArgb(0xB8, 0x0A, 0x0A, 0x0C)),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8),
            Child = new TextBlock
            {
                Text = S.SourceName(game.Source), FontSize = 10.5, FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
            },
        };
        host.Children.Add(badge);

        // favorite star, top-right, bright when set, faint on hover otherwise
        bool favorite = _favorites.Contains(game.Id);
        var star = new Button
        {
            Content = Icons.View(IconKind.Star, 16, filled: favorite),
            Foreground = favorite ? (Brush)FindResource("StarGold") : Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(0xB8, 0x0A, 0x0A, 0x0C)),
            BorderThickness = new Thickness(0), Width = 32, Height = 32,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8), Cursor = Cursors.Hand, Focusable = true,
            Opacity = favorite ? 1 : 0,
            ToolTip = favorite ? S.RemoveFavorite : S.AddFavorite,
            Template = RoundButtonTemplate(),
        };
        AutomationProperties.SetName(star, favorite ? S.RemoveFavorite : S.AddFavorite);
        star.GotKeyboardFocus += (_, _) => star.Opacity = 1;
        star.LostKeyboardFocus += (_, _) => { if (!favorite) star.Opacity = 0; };
        star.Click += (_, e) => { e.Handled = true; ToggleFavorite(game); };
        host.Children.Add(star);

        if (showPlayBadge)
        {
            var play = new Border
            {
                Width = 52, Height = 52, CornerRadius = new CornerRadius(26),
                Background = (Brush)FindResource("PlayGreen"), Opacity = 0,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(4, 0, 0, 0),
                Child = Icons.View(IconKind.Play, 22, Brushes.White, filled: true),
            };
            host.Children.Add(play);
            host.MouseEnter += (_, _) => { play.Opacity = 1; if (!favorite) star.Opacity = 1; };
            host.MouseLeave += (_, _) => { play.Opacity = 0; if (!favorite && !star.IsKeyboardFocused) star.Opacity = 0; };
        }
        else
        {
            host.MouseEnter += (_, _) => { if (!favorite) star.Opacity = 1; };
            host.MouseLeave += (_, _) => { if (!favorite && !star.IsKeyboardFocused) star.Opacity = 0; };
        }
        return host;
    }

    private static ControlTemplate RoundButtonTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(16));
        border.SetBinding(Border.BackgroundProperty,
            new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        template.VisualTree = border;
        return template;
    }

    private static LinearGradientBrush PlaceholderBrush(GameEntry game)
    {
        uint hash = 2166136261;
        foreach (char c in game.Id) hash = unchecked((hash ^ c) * 16777619);
        return new LinearGradientBrush(
            Hsv(hash % 360, 0.35, 0.33), Hsv((hash + 40) % 360, 0.35, 0.18), 45);
    }

    // ---------- game page (Steam-style) ----------

    private void OpenGamePage(GameEntry game, bool updateList = true)
    {
        _openGameId = game.Id;
        LibraryPane.Visibility = Visibility.Collapsed;
        GamePane.Visibility = Visibility.Visible;
        RenderGamePage();
        if (updateList) RenderList();
    }

    private void CloseGamePage()
    {
        _openGameId = null;
        GamePane.Visibility = Visibility.Collapsed;
        LibraryPane.Visibility = Visibility.Visible;
    }

    private void RenderGamePage()
    {
        var game = _games.FirstOrDefault(g => g.Id == _openGameId);
        if (game == null) { CloseGamePage(); return; }
        GameHost.Children.Clear();

        // big banner across the top, title over its foot
        var banner = new Grid { Height = 300, ClipToBounds = true };
        var art = ImageOf(game.CoverPath, 900) ?? ImageOf(GameCovers.Cached(game), 900);
        if (art != null)
        {
            var img = new Image { Source = art, Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            banner.Children.Add(img);
        }
        else
        {
            banner.Background = PlaceholderBrush(game);
            banner.Children.Add(new TextBlock
            {
                Text = game.Name.Length > 0 ? game.Name[..1].ToUpperInvariant() : "?",
                FontSize = 120, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85,
            });
        }
        banner.Children.Add(new Border
        {
            Background = new LinearGradientBrush(
                Color.FromArgb(0x00, 0, 0, 0), Color.FromArgb(0xD9, 0, 0, 0), 90),
        });
        var back = new Button
        {
            Style = (Style)FindResource("GhostButton"),
            Content = Icons.Label(IconKind.Back, S.BackToLibrary, 15),
            Height = 36, Padding = new Thickness(16, 0, 18, 0),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(20, 16, 0, 0),
        };
        back.Click += (_, _) => { CloseGamePage(); RenderAll(); };
        banner.Children.Add(back);
        banner.Children.Add(new TextBlock
        {
            Text = game.Name, FontFamily = (FontFamily)FindResource("DisplayFont"),
            FontSize = 34, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
            MaxHeight = 168, ToolTip = game.Name,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24, 0, 24, 18),
        });
        GameHost.Children.Add(banner);

        // play row and the honest stats: last launch, counted play time, platform
        var body = new StackPanel { Margin = new Thickness(24, 20, 24, 28) };
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        var playButton = new Button
        {
            Style = (Style)FindResource("PlayButton"),
            Content = Icons.Label(IconKind.Play, S.Play.ToUpperInvariant(), 17, filled: true),
            Height = 44, Padding = new Thickness(32, 0, 34, 0), Margin = new Thickness(0, 0, 10, 8),
        };
        playButton.Click += (_, _) => LaunchGame(game);
        row.Children.Add(playButton);

        bool favorite = _favorites.Contains(game.Id);
        var starButton = new Button
        {
            Style = (Style)FindResource("GhostButton"), Margin = new Thickness(0, 0, 10, 8),
            Content = Icons.Label(IconKind.Star,
                favorite ? S.RemoveFavorite : S.AddFavorite, 16, filled: favorite),
            Height = 44, Padding = new Thickness(20, 0, 22, 0),
            Foreground = favorite ? (Brush)FindResource("StarGold") : (Brush)FindResource("Fg"),
        };
        starButton.Click += (_, _) => ToggleFavorite(game);
        row.Children.Add(starButton);

        if (game.InstallDir is { Length: > 0 } dir && Directory.Exists(dir))
        {
            var folder = new Button
            {
                Style = (Style)FindResource("GhostButton"), Margin = new Thickness(0, 0, 10, 8),
                Content = Icons.Label(IconKind.Folder, S.OpenFolder, 16),
                Height = 44, Padding = new Thickness(20, 0, 22, 0),
            };
            folder.Click += (_, _) => OpenFolder(dir);
            row.Children.Add(folder);
        }
        if (game.Id.StartsWith("manual:", StringComparison.Ordinal))
        {
            var remove = new Button
            {
                Style = (Style)FindResource("GhostButton"), Margin = new Thickness(0, 0, 10, 8),
                Content = Icons.Label(IconKind.Trash, S.RemoveFromLibrary, 16),
                Height = 44, Padding = new Thickness(20, 0, 22, 0),
            };
            remove.Click += (_, _) =>
            {
                SharedData.RemoveManualGame(game.LaunchTarget);
                CloseGamePage();
                Reload();
            };
            row.Children.Add(remove);
        }
        body.Children.Add(row);

        var stats = new WrapPanel { Margin = new Thickness(0, 24, 0, 0) };
        stats.Children.Add(Stat(S.LastPlayedLabel,
            LastPlayed(game) > 0 ? S.LastPlayed(LastPlayed(game)) : S.NeverPlayed));
        stats.Children.Add(Stat(S.PlayTimeLabel,
            Minutes(game) >= 1 ? S.PlayedFor(Minutes(game)) : S.NoPlayTime));
        stats.Children.Add(Stat(S.PlatformLabel, S.SourceName(game.Source)));
        body.Children.Add(stats);
        body.Children.Add(new TextBlock
        {
            Text = S.PlayTimeNote, FontSize = 11.5, TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("Fg3"), Margin = new Thickness(0, 18, 0, 0),
        });
        GameHost.Children.Add(body);
    }

    private Border Stat(string label, string value)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = label.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("Fg3"),
        });
        stack.Children.Add(new TextBlock
        {
            Text = value, FontSize = 15, FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("Fg"), Margin = new Thickness(0, 4, 0, 0),
        });
        return new Border
        {
            Style = (Style)FindResource("GameCard"), Cursor = Cursors.Arrow,
            Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 14, 14),
            MinWidth = 170, Child = stack,
        };
    }

    private void ToggleFavorite(GameEntry game)
    {
        SharedData.ToggleFavorite(game.Id);
        _favorites = SharedData.GameFavorites();
        RenderAll();
    }

    private ContextMenu GameMenu(GameEntry game)
    {
        var menu = new ContextMenu();
        var open = new MenuItem { Header = game.Name };
        open.Click += (_, _) => OpenGamePage(game);
        menu.Items.Add(open);
        var play = new MenuItem { Header = S.Play };
        play.Click += (_, _) => LaunchGame(game);
        menu.Items.Add(play);
        var favorite = new MenuItem
        {
            Header = _favorites.Contains(game.Id) ? S.RemoveFavorite : S.AddFavorite,
        };
        favorite.Click += (_, _) => ToggleFavorite(game);
        menu.Items.Add(favorite);
        if (game.InstallDir is { Length: > 0 } dir && Directory.Exists(dir))
        {
            var openFolder = new MenuItem { Header = S.OpenFolder };
            openFolder.Click += (_, _) => OpenFolder(dir);
            menu.Items.Add(openFolder);
        }
        if (game.Id.StartsWith("manual:", StringComparison.Ordinal))
        {
            var remove = new MenuItem { Header = S.RemoveFromLibrary };
            remove.Click += (_, _) =>
            {
                SharedData.RemoveManualGame(game.LaunchTarget);
                if (_openGameId == game.Id) CloseGamePage();
                Reload();
            };
            menu.Items.Add(remove);
        }
        return menu;
    }

    private static void OpenFolder(string dir)
    {
        try { Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write("launcher: open folder " + ex.GetType().Name); }
    }

    // ---------- images ----------

    private static bool IsImageFile(string? path) =>
        path is { Length: > 0 } &&
        (path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase));

    private ImageSource? ImageOf(string? path, int width = 128)
    {
        if (string.IsNullOrEmpty(path) || _badImagePaths.Contains(path) || !File.Exists(path)) return null;
        var key = (path, width);
        if (_imageCache.TryGetValue(key, out var cached)) return cached;
        try
        {
            if (new FileInfo(path).Length > 32 * 1024 * 1024) { _badImagePaths.Add(path); return null; }
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.DecodePixelWidth = width;
            bmp.UriSource = new Uri(Path.GetFullPath(path));
            bmp.EndInit();
            bmp.Freeze();
            // Bound retained decoded bitmap memory. Visible elements can still own their
            // images; a virtualized tile panel is the next step for huge libraries.
            long bytes = (long)bmp.PixelWidth * bmp.PixelHeight * 4;
            const long budget = 48L * 1024 * 1024;
            if (bytes <= budget)
            {
                while (_imageCache.Count > 0 && (_imageCacheBytes + bytes > budget || _imageCache.Count >= 256))
                {
                    var first = _imageCache.First();
                    _imageCacheBytes -= (long)first.Value.PixelWidth * first.Value.PixelHeight * 4;
                    _imageCache.Remove(first.Key);
                }
                _imageCache[key] = bmp;
                _imageCacheBytes += bytes;
            }
            return bmp;
        }
        catch (Exception ex)
        {
            _badImagePaths.Add(path);
            Log.Write("launcher: cover " + ex.GetType().Name);
            return null;
        }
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
            using var launched = Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, S.LaunchFailed,
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        SharedData.TouchPlayed(game.Id);
        _play = SharedData.GamePlay();
        RenderAll();
        if (_watchedGames.Add(game.Id)) _ = WatchGameSessionAsync(game);
    }

    /// <summary>
    /// Counts a session this launcher started: waits for a process from the game's
    /// folder to appear, then for it to end, and adds those minutes to the shared
    /// GamePlay. If nothing appears, nothing is counted.
    /// </summary>
    private async Task WatchGameSessionAsync(GameEntry game)
    {
        Process? proc = null;
        try
        {
            string? dir = game.InstallDir;
            if (string.IsNullOrEmpty(dir) && game.LaunchTarget.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                dir = Path.GetDirectoryName(game.LaunchTarget);
            if (string.IsNullOrEmpty(dir)) return;
            var launchedAt = DateTime.UtcNow;
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < 60 && proc == null; i++)
            {
                await Task.Delay(2000, _lifetime.Token);
                proc = await Task.Run(() => FindGameProcess(dir, launchedAt), _lifetime.Token);
            }
            if (proc == null) return;
            await proc.WaitForExitAsync(_lifetime.Token);
            var minutes = clock.Elapsed.TotalMinutes;
            if (minutes < 0.5) return;
            SharedData.AddPlayMinutes(game.Id, minutes);
            if (!_closed) { _play = SharedData.GamePlay(); RenderAll(); }
        }
        catch (OperationCanceledException) when (_closed) { }
        catch (Exception ex) { Log.Write("launcher: watch " + ex.GetType().Name); }
        finally { proc?.Dispose(); _watchedGames.Remove(game.Id); }
    }

    private static Process? FindGameProcess(string dir, DateTime launchedAt)
    {
        Process? match = null;
        var processes = Process.GetProcesses();
        try
        {
            foreach (var p in processes)
            {
                try
                {
                    var path = p.MainModule?.FileName;
                    if (path != null && path.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)
                        && p.StartTime.ToUniversalTime() >= launchedAt.AddSeconds(-5))
                    { match = p; break; }
                }
                catch { /* other users' processes, system ones */ }
            }
            return match;
        }
        finally { foreach (var p in processes) if (p != match) p.Dispose(); }
    }
}

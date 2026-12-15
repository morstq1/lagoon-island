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
/// tab). The look is a mix of the two big launchers in the island's skin — Epic's top
/// bar and cover grid, Steam's left game list and game page — and it follows the
/// island's theme from the shared settings.json, New Year garland and all. No
/// accounts, so no friends/community: only the games actually on this PC.
/// </summary>
public partial class MainWindow : Window
{
    private sealed record Section(string Id, string Title, string? Source);

    private static readonly Section[] TopSections =
    [
        new("all", S.NavLibrary, null),
        new("recent", S.NavRecent, null),
        new("favorites", S.NavFavorites, null),
    ];

    private static readonly Section[] Categories =
    [
        new("favorites", S.SectionFavorites, null),
        new("steam", GameLibrary.SourceSteam, GameLibrary.SourceSteam),
        new("epic", GameLibrary.SourceEpic, GameLibrary.SourceEpic),
        new("xbox", GameLibrary.SourceXbox, GameLibrary.SourceXbox),
        new("gog", GameLibrary.SourceGog, GameLibrary.SourceGog),
        new("manual", S.SectionManual, GameLibrary.SourceManual),
    ];

    private List<GameEntry> _games = [];
    private EpicDiagnostics _epic = EpicDiagnostics.Empty;
    private Dictionary<string, (double Minutes, double LastPlayed)> _play = [];
    private HashSet<string> _favorites = [];
    private string _section = "all";
    private string _sort = "recent";
    private string? _openGameId;
    private bool _loading;
    private readonly Dictionary<string, ImageSource?> _imageCache = [];
    private FileSystemWatcher? _themeWatcher;

    public MainWindow()
    {
        InitializeComponent();
        Title = S.AppTitle;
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

        SearchBox.TextChanged += (_, _) =>
        {
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            RenderAll();
        };
        ListSearchBox.TextChanged += (_, _) =>
        {
            ListSearchHint.Visibility = ListSearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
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
            Root.Margin = WindowState == WindowState.Maximized ? new Thickness(6) : new Thickness(0);
            Root.CornerRadius = WindowState == WindowState.Maximized
                ? new CornerRadius(0) : new CornerRadius(16);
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
        Closed += (_, _) => _themeWatcher?.Dispose();

        Reload();
    }

    /// <summary>Dresses like the island: its colours, accent, winter scene, New Year mode.</summary>
    private void ApplyIslandTheme()
    {
        var (newYear, winter, bg) = ThemeSync.Apply(SharedData.Look());
        Festive.SetLook(newYear, winter, bg);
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

    private void Reload()
    {
        if (_loading) return;
        _loading = true;
        RefreshButton.IsEnabled = false;
        StatusLabel.Text = S.Searching;
        if (_games.Count == 0)
        {
            // Instant start: last scan from the JSON cache while the real one runs.
            _games = LibraryCache.Load();
            _play = SharedData.GamePlay();
            if (_games.Count > 0) RenderAll();
        }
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
            if (!t.IsFaulted)
            {
                _games = t.Result.found;
                _epic = t.Result.Epic;
                LibraryCache.Save(_games);
            }
            // A failed scan keeps the cached library on screen, never an empty window.
            _play = SharedData.GamePlay();
            _favorites = SharedData.GameFavorites();
            RenderAll();
            _ = FetchMissingCoversAsync();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>Banners not on disk yet (Steam CDN/search, Epic store content), cached on disk.</summary>
    private async Task FetchMissingCoversAsync()
    {
        var missing = _games.Where(g => ImageOf(g.CoverPath) == null
                                        && ImageOf(GameCovers.Cached(g)) == null).ToList();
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
        if (changed) RenderAll();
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
        item.Checked += (_, _) => OpenGamePage(captured);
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
        var art = ImageOf(game.CoverPath) ?? ImageOf(GameCovers.Cached(game));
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
            thumb.Child = new TextBlock
            {
                Text = game.Name.Length > 0 ? game.Name[..1].ToUpperInvariant() : "?",
                FontSize = size * 0.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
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
        StatusLabel.Text = _loading ? S.Searching : "";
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
            Text = played.Length > 0 ? $"{game.Source} · {played}" : game.Source,
            FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(2, 2, 2, 0), Foreground = (Brush)FindResource("Fg2"),
        });

        var card = new Border
        {
            Width = 196, Margin = new Thickness(0, 0, 18, 20), Child = stack,
            Cursor = Cursors.Hand, ToolTip = game.Name, Background = Brushes.Transparent,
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
        var art = ImageOf(game.CoverPath) ?? ImageOf(GameCovers.Cached(game));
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

        var host = new Grid { Width = width, Height = height };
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
                Text = game.Source, FontSize = 10.5, FontWeight = FontWeights.SemiBold,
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
            Margin = new Thickness(8), Cursor = Cursors.Hand, Focusable = false,
            Opacity = favorite ? 1 : 0,
            ToolTip = favorite ? S.RemoveFavorite : S.AddFavorite,
            Template = RoundButtonTemplate(),
        };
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
            host.MouseLeave += (_, _) => { play.Opacity = 0; if (!favorite) star.Opacity = 0; };
        }
        else
        {
            host.MouseEnter += (_, _) => { if (!favorite) star.Opacity = 1; };
            host.MouseLeave += (_, _) => { if (!favorite) star.Opacity = 0; };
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
        var hash = Math.Abs(game.Name.GetHashCode());
        return new LinearGradientBrush(
            Hsv(hash % 360, 0.55, 0.7), Hsv((hash + 60) % 360, 0.65, 0.42), 45);
    }

    // ---------- game page (Steam-style) ----------

    private void OpenGamePage(GameEntry game)
    {
        _openGameId = game.Id;
        LibraryPane.Visibility = Visibility.Collapsed;
        GamePane.Visibility = Visibility.Visible;
        RenderGamePage();
        RenderList();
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
        var banner = new Grid { Height = 300 };
        var art = ImageOf(game.CoverPath) ?? ImageOf(GameCovers.Cached(game));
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
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24, 0, 24, 18),
        });
        GameHost.Children.Add(banner);

        // play row and the honest stats: last launch, counted play time, platform
        var body = new StackPanel { Margin = new Thickness(24, 20, 24, 28) };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var playButton = new Button
        {
            Style = (Style)FindResource("PlayButton"),
            Content = Icons.Label(IconKind.Play, S.Play.ToUpperInvariant(), 17, filled: true),
            Height = 44, Padding = new Thickness(32, 0, 34, 0),
        };
        playButton.Click += (_, _) => LaunchGame(game);
        row.Children.Add(playButton);

        bool favorite = _favorites.Contains(game.Id);
        var starButton = new Button
        {
            Style = (Style)FindResource("GhostButton"), Margin = new Thickness(12, 0, 0, 0),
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
                Style = (Style)FindResource("GhostButton"), Margin = new Thickness(12, 0, 0, 0),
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
                Style = (Style)FindResource("GhostButton"), Margin = new Thickness(12, 0, 0, 0),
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
        stats.Children.Add(Stat(S.PlatformLabel, game.Source));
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
            bmp.DecodePixelWidth = 720;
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
        RenderAll();
        _ = WatchGameSessionAsync(game);
    }

    /// <summary>
    /// Counts a session this launcher started: waits for a process from the game's
    /// folder to appear, then for it to end, and adds those minutes to the shared
    /// GamePlay. If nothing appears, nothing is counted.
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
            Dispatcher.Invoke(() => { _play = SharedData.GamePlay(); RenderAll(); });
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

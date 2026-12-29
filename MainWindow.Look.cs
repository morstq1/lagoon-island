using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Look presets ("образы", 3.1.0) and the parts of the look an Alt+click can reach:
/// ready-made sets (theme, clock font and size, island shape, cover shape, frame,
/// character, density) as preview cards in Settings → Внешний вид, picked by hand or
/// automatically (game in full screen, work on weekday daytimes, evening after
/// sunset/19:00). The part settings — clock font, cover shape, frame, island shape —
/// live in one tile under the cards and apply to the pill and the open island alike.
/// </summary>
public partial class MainWindow
{
    private readonly List<(string Id, Border Card)> _lookCards = [];
    private CheckBox? _lookAutoSwitch;
    private TextBlock? _lookStatus;
    private bool _lookBuilt;

    // the part-look controls, rebuilt with the tile and re-highlighted on refresh
    private readonly List<(string Group, string Id, RadioButton Chip)> _partChips = [];
    private readonly List<(string Hex, Border Swatch)> _frameSwatches = [];
    private CheckBox? _frameSwitch;
    private Views.Scrubber? _clockSizeSlider, _frameWidthSlider;

    private void BuildLookPage()
    {
        if (_lookBuilt) return;
        _lookBuilt = true;

        // ---- the preset cards
        var cards = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var preset in LookPresets.All) cards.Children.Add(LookCard(preset));
        _lookAutoSwitch = new CheckBox
        {
            Style = (Style)FindResource("Switch"),
            Content = L.T("Выбирать образ автоматически"),
            ToolTip = L.T("Игра — при полноэкранном приложении, Работа — в будни с 9 до 18, Вечер — после заката (или с 19:00), иначе Обычный"),
            IsChecked = _settings.LookAuto,
        };
        _lookAutoSwitch.Click += (_, _) =>
        {
            _settings.LookAuto = _lookAutoSwitch.IsChecked == true;
            _settings.Save();
            if (_settings.LookAuto) LookAutoTick(force: true);
            RefreshLookCards();
        };
        _lookStatus = SettingsMuted("", 2);
        LookHost.Children.Add(SettingsTile(
            SettingsCaption(L.T("ОБРАЗЫ")),
            SettingsMuted(L.T("Готовые наборы: тема, шрифт часов, форма острова и обложки, рамка, персонаж и плотность. Нажмите карточку — образ применится сразу; ручной выбор выключает автоматический.")),
            cards, _lookAutoSwitch, _lookStatus));

        BuildPartLookTile();
        RefreshLookCards();
        RefreshPartLook();
    }

    /// <summary>A preview card: the pill as the preset would make it, the character, the clock in its font.</summary>
    private FrameworkElement LookCard(LookPreset preset)
    {
        var theme = BuiltInThemes.FirstOrDefault(t => t.Id == preset.ThemeId);
        var island = Theme.Parse(theme?.Island ?? "#000000") ?? Colors.Black;
        var accent = Theme.Parse(theme?.Accent ?? "#30D158") ?? Colors.LimeGreen;
        bool dark = theme?.Dark ?? true;
        var bg = dark ? island : Blend(island, Colors.White, island == Colors.Black ? 0.95 : 0.8);
        if (theme?.Scene is "liquid" or "clear" or "matte")
            bg = Color.FromArgb(0xB0, 0x3A, 0x3A, 0x44);

        double radius = preset.IslandShape switch { "strict" => 6, "soft" => 12, _ => 17 };
        var pill = new Border
        {
            Width = 118, Height = 34, CornerRadius = new CornerRadius(radius),
            Background = new SolidColorBrush(dark ? Color.FromRgb(0x0B, 0x0B, 0x14) : Blend(island, Colors.White, 0.86)),
            BorderBrush = preset.FrameOn ? new SolidColorBrush(Theme.Parse(preset.FrameColor) ?? accent) : new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(preset.FrameOn ? Math.Max(1, preset.FrameWidth) : 0.7),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var buddy = new Views.CharacterView { Kind = preset.Character, Width = 26, Height = 20, VerticalAlignment = VerticalAlignment.Center };
        _previewCharacters.Add(buddy);
        row.Children.Add(buddy);
        // the cover in its shape
        double coverR = preset.CoverShape == "rounded" ? 5 : 9;
        row.Children.Add(new Border
        {
            Width = 18, Height = 18, CornerRadius = new CornerRadius(coverR), Margin = new Thickness(4, 0, 0, 0),
            Background = new LinearGradientBrush(accent, Blend(accent, Colors.Black, 0.45), 45),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var clock = new TextBlock
        {
            Text = DateTime.Now.ToString("HH:mm"), FontSize = 13 * preset.ClockSize / 100.0, FontWeight = FontWeights.SemiBold,
            Foreground = dark ? Brushes.White : Brushes.Black, Margin = new Thickness(7, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (preset.ClockFont.Length > 0) clock.FontFamily = new FontFamily(preset.ClockFont);
        row.Children.Add(clock);
        pill.Child = row;

        var stage = new Border
        {
            Height = 64, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(bg),
            Child = pill, ClipToBounds = true,
        };
        var stack = new StackPanel { Margin = new Thickness(0, 0, 8, 10), Width = 150 };
        var card = new Border
        {
            CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(2), Padding = new Thickness(5),
            Cursor = System.Windows.Input.Cursors.Hand, ToolTip = L.T(preset.About), Child = stage,
        };
        card.SetResourceReference(Border.BackgroundProperty, "ChipBg");
        card.MouseLeftButtonUp += (_, _) =>
        {
            if (_justDragged) return;
            _settings.LookAuto = false;   // a hand pick wins over the auto choice
            _settings.LookPreset = preset.Id;
            ApplyLookPreset(preset);
            RefreshLookCards();
        };
        _lookCards.Add((preset.Id, card));
        stack.Children.Add(card);
        stack.Children.Add(new TextBlock { Text = L.T(preset.Name), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(3, 6, 0, 0) });
        stack.Children.Add(new TextBlock
        {
            Text = L.T(preset.About), FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3, 1, 0, 0),
            Style = (Style)FindResource("Muted"),
        });
        return stack;
    }

    private void RefreshLookCards()
    {
        if (!_lookBuilt) return;
        string current = _settings.LookAuto ? _settings.LookApplied : _settings.LookPreset;
        foreach (var (id, card) in _lookCards)
        {
            if (id == current) card.SetResourceReference(Border.BorderBrushProperty, "Accent");
            else card.BorderBrush = Brushes.Transparent;
        }
        if (_lookAutoSwitch != null) _lookAutoSwitch.IsChecked = _settings.LookAuto;
        if (_lookStatus != null)
        {
            var preset = LookPresets.ById(current);
            _lookStatus.Text = preset == null ? ""
                : _settings.LookAuto ? L.F("Сейчас: {0} (автоматически)", L.T(preset.Name))
                : L.F("Сейчас: {0}", L.T(preset.Name));
        }
    }

    /// <summary>Apply a preset whole: theme, clock, shapes, frame, character, density. Smoothly: a kick and a glow, no jump cut.</summary>
    private void ApplyLookPreset(LookPreset preset)
    {
        _settings.LookApplied = preset.Id;
        _settings.ClockFont = preset.ClockFont;
        _settings.ClockSize = preset.ClockSize;
        _settings.IslandShape = preset.IslandShape;
        _settings.Roundness = LookPresets.RoundnessOf(preset.IslandShape);
        _settings.CoverShape = preset.CoverShape;
        _settings.FrameOn = preset.FrameOn;
        _settings.FrameColor = preset.FrameColor;
        _settings.FrameWidth = preset.FrameWidth;
        _settings.Character = preset.Character;
        _settings.IslandScale = preset.Density;
        _settings.Save();

        var theme = BuiltInThemes.FirstOrDefault(t => t.Id == preset.ThemeId);
        if (theme != null) ApplyThemePreset(theme);
        Character.Kind = preset.Character;
        MenuBuddy.Kind = preset.Character;
        HighlightCharacter();
        SetupAura();
        ApplyIslandScale();
        ScaleSlider.Value = preset.Density;
        ApplyLook();
        ApplyPartLook();
        RefreshPartLook();
        RefreshLookCards();
        if (_mode == Mode.Compact) MorphTo(new Size(CompactWidth, CompactHeight));
        else Remeasure();
        Kick(4);
        PulseGlow(Theme.Parse(theme?.Accent ?? "#30D158") ?? Colors.White);
    }

    /// <summary>Once a second on the slow tick: the auto choice, applied only when it changes.</summary>
    private void LookAutoTick(bool force = false)
    {
        if (!_settings.LookAuto || Settings.Safe) return;
        string want = LookPresets.AutoPick(DateTime.Now, _fullscreenFront, _lastWeather?.Sunset);
        if (!force && want == _settings.LookApplied) return;
        if (LookPresets.ById(want) is { } preset) ApplyLookPreset(preset);
    }

    // ------------------------------------------------------------------ the parts of the look

    private void BuildPartLookTile()
    {
        var rows = new List<UIElement>
        {
            SettingsCaption(L.T("ЧАСТИ ОСТРОВА")),
            SettingsMuted(L.T("Alt+клик по части острова открывает её настройки здесь: часы, обложка, рамка, форма.")),
        };

        UIElement Chips(string label, string group, (string Id, string Name)[] options, Action<string> set)
        {
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var name = new TextBlock { Text = label, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Width = 104 };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            DockPanel.SetDock(name, Dock.Left);
            row.Children.Add(name);
            var chips = new WrapPanel();
            foreach (var (id, text) in options)
            {
                var chip = new RadioButton
                {
                    Style = (Style)FindResource("Segment"), GroupName = "Part" + group, Content = text,
                    Margin = new Thickness(0, 0, 4, 4),
                };
                chip.Checked += (_, _) =>
                {
                    if (_settingsLoading) return;
                    set(id);
                    _settings.Save();
                    ApplyPartLook();
                    RefreshPartLook();
                };
                _partChips.Add((group, id, chip));
                chips.Children.Add(chip);
            }
            row.Children.Add(chips);
            return row;
        }

        var fonts = new (string, string)[]
        {
            ("", L.T("Системный")), ("Bahnschrift", "Bahnschrift"), ("Georgia", "Georgia"),
            ("Cascadia Code", "Cascadia"), ("Comic Sans MS", "Comic Sans"),
        };
        rows.Add(Chips(L.T("Шрифт часов"), "clockfont", fonts, v => _settings.ClockFont = v));

        _clockSizeSlider = new Views.Scrubber
        {
            Label = L.T("Размер часов"), Minimum = 80, Maximum = 130, Step = 5,
            Format = v => $"{v:0}%", Margin = new Thickness(0, 6, 0, 0),
        };
        _clockSizeSlider.ValueChanged += (_, e) =>
        {
            if (_settingsLoading || !IsLoaded) return;
            _settings.ClockSize = (int)Math.Round(e.NewValue);
            _settings.SaveSoon();
            ApplyPartLook();
        };
        rows.Add(_clockSizeSlider);

        rows.Add(Chips(L.T("Форма острова"), "shape",
            [("capsule", L.T("Капсула")), ("soft", L.T("Мягкая")), ("strict", L.T("Строгая"))],
            v => { _settings.IslandShape = v; _settings.Roundness = LookPresets.RoundnessOf(v); }));
        rows.Add(Chips(L.T("Форма обложки"), "cover",
            [("rounded", L.T("Скруглённая")), ("circle", L.T("Круг")), ("record", L.T("Пластинка"))],
            v => _settings.CoverShape = v));

        _frameSwitch = new CheckBox
        {
            Style = (Style)FindResource("Switch"), Content = L.T("Рамка вокруг острова"),
            Margin = new Thickness(0, 8, 0, 0),
        };
        _frameSwitch.Click += (_, _) =>
        {
            _settings.FrameOn = _frameSwitch.IsChecked == true;
            _settings.Save();
            ApplyPartLook();
            RefreshPartLook();
        };
        rows.Add(_frameSwitch);

        var swatches = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var hex in new[] { "#30D158", "#0A84FF", "#00F0FF", "#BF5AF2", "#FF375F", "#FF9F0A", "#FFD60A", "#FFFFFF" })
        {
            var swatch = new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 7, 7),
                Background = new SolidColorBrush(Theme.Parse(hex) ?? Colors.White),
                BorderThickness = new Thickness(2), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = hex,
            };
            string picked = hex;
            swatch.MouseLeftButtonUp += (_, _) =>
            {
                _settings.FrameColor = picked;
                _settings.FrameOn = true;
                _settings.Save();
                ApplyPartLook();
                RefreshPartLook();
            };
            _frameSwatches.Add((hex, swatch));
            swatches.Children.Add(swatch);
        }
        rows.Add(swatches);

        _frameWidthSlider = new Views.Scrubber
        {
            Label = L.T("Толщина рамки"), Minimum = 0.5, Maximum = 4, Step = 0.5,
            Format = v => v.ToString("0.#"), Margin = new Thickness(0, 2, 0, 0),
        };
        _frameWidthSlider.ValueChanged += (_, e) =>
        {
            if (_settingsLoading || !IsLoaded) return;
            _settings.FrameWidth = Math.Round(e.NewValue * 2) / 2;
            _settings.SaveSoon();
            ApplyPartLook();
        };
        rows.Add(_frameWidthSlider);

        PartLookHost.Children.Add(SettingsTile(rows.ToArray()));
    }

    private void RefreshPartLook()
    {
        if (!_lookBuilt) return;
        bool wasLoading = _settingsLoading;
        _settingsLoading = true;
        foreach (var (group, id, chip) in _partChips)
            chip.IsChecked = group switch
            {
                "clockfont" => _settings.ClockFont == id,
                "shape" => LookPresets.ShapeOf(_settings.Roundness) == id,
                "cover" => _settings.CoverShape == id,
                _ => false,
            };
        if (_frameSwitch != null) _frameSwitch.IsChecked = _settings.FrameOn;
        if (_clockSizeSlider != null) _clockSizeSlider.Value = Math.Clamp(_settings.ClockSize, 80, 130);
        if (_frameWidthSlider != null) _frameWidthSlider.Value = Math.Clamp(_settings.FrameWidth, 0.5, 4);
        foreach (var (hex, swatch) in _frameSwatches)
        {
            if (string.Equals(hex, _settings.FrameColor, StringComparison.OrdinalIgnoreCase))
                swatch.SetResourceReference(Border.BorderBrushProperty, "Accent");
            else swatch.BorderBrush = Brushes.Transparent;
        }
        _settingsLoading = wasLoading;
    }

    /// <summary>
    /// The parts of the look on the island itself: clock font and size, cover shape,
    /// frame, island corners. Safe to call any time; the pill and the open island share
    /// the one outline, so both follow.
    /// </summary>
    private void ApplyPartLook()
    {
        var clockFont = new FontFamily((_settings.ClockFont.Length > 0 ? _settings.ClockFont + ", " : "")
                                       + "Segoe UI Variable Text, Segoe UI");
        CompactTime.FontFamily = clockFont;
        ExpandedTime.FontFamily = clockFont;
        CompactTime.FontSize = 14 * Math.Clamp(_settings.ClockSize, 80, 130) / 100.0;
        ExpandedTime.FontSize = 12 * Math.Clamp(_settings.ClockSize, 80, 130) / 100.0;

        // covers: pill, Home and the music bar take the shape; the record view its own
        foreach (var (art, side, rounded) in new[] { (MiniArt, 22.0, 7.0), (HomeArt, 52.0, 9.0), (BarArt, 42.0, 11.0) })
        {
            double r = _settings.CoverShape == "rounded" ? rounded : side / 2;
            art.CornerRadius = new CornerRadius(r);
            art.Clip = _settings.CoverShape == "rounded"
                ? new RectangleGeometry(new Rect(0, 0, side, side), r, r)
                : new EllipseGeometry(new Point(side / 2, side / 2), side / 2, side / 2);
            art.BorderBrush = _settings.CoverShape == "record"
                ? new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)) : Brushes.Transparent;
            art.BorderThickness = new Thickness(_settings.CoverShape == "record" ? 1 : 0);
        }
        ArtRecord.Shape = _settings.CoverShape;

        // the frame is the outline's own stroke; off, the glass rim comes back
        if (_settings.FrameOn)
        {
            IslandShape.Stroke = new SolidColorBrush(Theme.Parse(_settings.FrameColor) ?? Colors.LimeGreen);
            IslandShape.StrokeThickness = Math.Clamp(_settings.FrameWidth, 0.5, 4);
        }
        else
        {
            IslandShape.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "GlassRim");
            IslandShape.StrokeThickness = 1;
        }
        UpdateShape(false);
        if (_mode == Mode.Compact && IsLoaded)
            Dispatcher.BeginInvoke(() => { if (_mode == Mode.Compact) MorphTo(new Size(CompactWidth, CompactHeight)); },
                System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Open Settings → Внешний вид and scroll the part tile into view (Alt+click).</summary>
    private void OpenLookPart()
    {
        if (_hidden) ShowIsland();
        OpenTab(TabSettings);
        OpenSettingsSection(1);   // Внешний вид
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                var at = PartLookHost.TranslatePoint(new Point(0, 0), SettingsSections);
                SettingsScroll.ScrollToVerticalOffset(Math.Max(0, at.Y - 8));
            }
            catch { /* not laid out yet: the section itself is open */ }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }
}

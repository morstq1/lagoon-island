using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The edge curtain: swipe the pill out through the screen edge and it tucks
/// away behind a small translucent card (character, clock, unread badge)
/// flush with that edge. Pull the card back, click it, or press the shortcut
/// and the island slides back in from the same edge. The state is remembered
/// across restarts; the card never shows over a full-screen program.
/// Gesture decisions are pure logic in <see cref="CurtainGesture"/>; the card
/// itself (1:1 pull, velocity into the spring, interruptible) is
/// Views/CurtainCard.
/// </summary>
public partial class MainWindow
{
    private Views.CurtainCard? _curtainCard;
    private bool _curtained;

    private int CurtainEdgeSign => _settings.CurtainEdge == "left" ? -1 : 1;

    /// <summary>The monitor (DIPs) the curtain belongs to: the saved one, else the island's.</summary>
    private Rect CurtainMonitor()
    {
        if (_settings.CurtainScreen is { Length: 4 } s && s[2] > 100 && s[3] > 100)
            return new Rect(s[0], s[1], s[2], s[3]);
        var point = new Avalonia.PixelPoint((int)((Left + Width / 2) * Dpi), (int)((Top + 20) * Dpi));
        var screen = Screens.All.FirstOrDefault(sc => sc.Bounds.Contains(point)) ?? Screens.Primary;
        if (screen == null) return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        var b = screen.Bounds;
        return new Rect(b.X / Dpi, b.Y / Dpi, b.Width / Dpi, b.Height / Dpi);
    }

    private void RememberCurtainMonitor()
    {
        var point = new Avalonia.PixelPoint((int)((Left + Width / 2) * Dpi), (int)((Top + 20) * Dpi));
        var screen = Screens.All.FirstOrDefault(sc => sc.Bounds.Contains(point)) ?? Screens.Primary;
        if (screen == null) return;
        var b = screen.Bounds;
        _settings.CurtainScreen = [b.X / Dpi, b.Y / Dpi, b.Width / Dpi, b.Height / Dpi];
    }

    /// <summary>At startup: the island was left behind the curtain last time.</summary>
    private void InitCurtain()
    {
        LayoutSwitcher.Corrected += OnSmartInputCorrected;
        if (_settings.CurtainEnabled && _settings.CurtainHidden)
            TuckIsland(animate: false, velocityX: 0);
    }

    private void ToggleCurtain()
    {
        if (_curtained) RestoreFromCurtain();
        else if (_settings.CurtainEnabled && !_hidden) TuckIsland(animate: true, velocityX: CurtainEdgeSign * 500);
    }

    /// <summary>Tuck the island away behind the edge card. The island leaves
    /// through the curtain edge carrying the swipe's velocity; under reduced
    /// motion it simply fades and the card fades in.</summary>
    private void TuckIsland(bool animate, double velocityX)
    {
        if (_curtained && animate) return;
        if (_mode != Mode.Compact && _mode != Mode.Claude) SetMode(Mode.Compact);
        _curtained = true;
        RememberCurtainMonitor();
        _settings.CurtainHidden = true;
        _settings.Save();
        UpdateGazeTimer();
        UpdateAuraVisibility();

        void Finish()
        {
            if (!_curtained) return;
            Island.IsVisible = false;
            ShowCurtainCard();
        }

        if (!animate || Services.Motion.Reduced)
        {
            if (animate) Fade(Island, 0, 180, 0, Finish);
            else Finish();
            return;
        }
        int edge = CurtainEdgeSign;
        _x.Target = edge * (Island.Bounds.Width + Width / 2 + 60);
        _x.Velocity = Math.Abs(velocityX) > 200 ? velocityX : edge * 900;
        if (Liquid)
        {
            _sx.Target = 1.25;
            _sy.Target = 0.82;
        }
        Kick(4);
        StartRendering();
        Fade(Island, 0, 240, 40, Finish);
    }

    private void ShowCurtainCard()
    {
        if (_fullscreenHidden) return;   // never over a full-screen program; the tick brings it back
        _curtainCard ??= CreateCurtainCard();
        var mon = CurtainMonitor();
        double w = Math.Clamp(_settings.CurtainCardSize, 48, 104);
        double h = Math.Clamp(w * 1.2, 72, 124);
        var (x, y) = CurtainGesture.CardPlace(mon.X, mon.Y, mon.Width, mon.Height, w, h, CurtainEdgeSign);
        _curtainCard.ShowAt(x, y, w, h, CurtainEdgeSign,
            Math.Clamp(_settings.CurtainCardOpacity, 30, 100) / 100.0,
            _settings.Character, ExpandedTime.Text ?? "", _unread, _settings.DarkTheme);
    }

    private Views.CurtainCard CreateCurtainCard()
    {
        var card = new Views.CurtainCard { FontFamily = FontFamily };
        card.RestoreRequested += () => Dispatcher.UIThread.BeginInvoke(RestoreFromCurtain);
        return card;
    }

    /// <summary>Bring the island back: it slides in from the curtain edge,
    /// the same path it left by.</summary>
    private void RestoreFromCurtain()
    {
        if (!_curtained) return;
        _curtained = false;
        _settings.CurtainHidden = false;
        _settings.Save();
        _curtainCard?.HideCard();
        if (_hidden) ShowIsland();
        Island.IsVisible = true;
        int edge = CurtainEdgeSign;
        if (Services.Motion.Reduced)
        {
            _x.Snap(0);
            _x.Target = 0;
            Fade(Island, 1, 180, 0);
        }
        else
        {
            _x.Snap(edge * (Island.Bounds.Width / 2 + 120));
            _x.Target = 0;
            _x.Velocity = -edge * 700;
            _sx.Snap(Liquid ? 1.18 : 1);
            _sy.Snap(Liquid ? 0.86 : 1);
            _sx.Target = _sy.Target = 1;
            Kick(5);
            StartRendering();
            Fade(Island, 1, 220, 0);
        }
        UpdateGazeTimer();
        UpdateAuraVisibility();
    }

    /// <summary>From the 250 ms tick: the card's clock/badge, and it stays
    /// away while a full-screen program is in front.</summary>
    private void UpdateCurtainCard()
    {
        if (!_curtained) return;
        if (_fullscreenHidden)
        {
            if (_curtainCard?.IsVisible == true) _curtainCard.HideCard();
            return;
        }
        if (_curtainCard?.IsVisible != true) { ShowCurtainCard(); return; }
        _curtainCard.Update(ExpandedTime.Text ?? "", _unread);
    }

    /// <summary>
    /// A finished sideways drag of the island — pill or expanded, grabbed
    /// anywhere (controls were filtered at press): tuck, spring back, or an
    /// ordinary move. Returns true when the curtain handled the release.
    /// </summary>
    private bool CurtainDragReleased(Vector velocity)
    {
        if (!_settings.CurtainEnabled || _curtained || _hidden || _mode == Mode.Claude) return false;
        var d = CursorDip() - _pressCursor;
        var mon = CurtainMonitor();
        int edge = CurtainEdgeSign;
        double edgeGap = edge > 0 ? mon.X + mon.Width - (Left + Width) : Left - mon.X;
        var outcome = CurtainGesture.Decide(d.X, d.Y, velocity.X, edgeGap, edge);
        switch (outcome)
        {
            case CurtainGesture.Outcome.Tuck:
                TuckIsland(animate: true, velocity.X);
                return true;
            case CurtainGesture.Outcome.SpringBack:
                // a weak swipe: glide back to exactly where the pill was grabbed,
                // carrying the release velocity into the position springs
                _px.Snap(Left);
                _py.Snap(Top);
                _px.Target = _pressWindow.X;
                _py.Target = _pressWindow.Y;
                _px.Velocity = velocity.X * 0.35;
                _py.Velocity = velocity.Y * 0.35;
                _posActive = true;
                StartRendering();
                return true;
            default:
                return false;
        }
    }

    // ------------------------------------------------------------------ smart-input hint

    private Border? _smartHint;
    private TextBlock? _smartHintText;
    private readonly DispatcherTimer _smartHintTimer = new() { Interval = TimeSpan.FromMilliseconds(2600) };

    /// <summary>"ghbdtn → привет · Pause — отменить", small, by the pill, gone in a moment.</summary>
    private void OnSmartInputCorrected(string typed, string fixedWord)
    {
        if (!_settings.SmartInputHint) return;
        Dispatcher.UIThread.BeginInvoke(() =>
        {
            if (_curtained || _hidden || _fullscreenHidden) return;
            if (_smartHint == null)
            {
                _smartHintText = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold };
                _smartHintText.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
                _smartHint = new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(12, 6, 12, 6),
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    IsHitTestVisible = false,
                    Child = _smartHintText,
                };
                _smartHint.SetResourceReference(Border.BackgroundProperty, "IslandBg");
                _smartHint.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
                Root.Children.Add(_smartHint);
                _smartHintTimer.Tick += (_, _) =>
                {
                    _smartHintTimer.Stop();
                    if (_smartHint != null) Fade(_smartHint, 0, 220, 0,
                        () => { if (_smartHint != null) _smartHint.IsVisible = false; });
                };
            }
            _smartHintText!.Text = L.F("{0} → {1} · Pause — отменить", typed, fixedWord);
            _smartHint.Margin = new Thickness(0, IslandTopMargin + Island.Bounds.Height + 10, 0, 0);
            _smartHint.IsVisible = true;
            Fade(_smartHint, 1, 160, 0);
            _smartHintTimer.Stop();
            _smartHintTimer.Start();
        });
    }
}

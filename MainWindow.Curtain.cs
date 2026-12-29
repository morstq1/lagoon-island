using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Lagoon.Services;
using Forms = System.Windows.Forms;

namespace Lagoon;

/// <summary>
/// The curtain (3.0.0): swipe the pill — or the open island by its header or side
/// edge — out through the chosen side edge of the screen and the island leaves,
/// leaving a translucent glass card at that edge (character, time, one badge:
/// notifications, timer or music). Pull the card back in or click it and the island
/// slides home; the show/hide shortcut returns it too. The gesture maths lives in
/// <see cref="CurtainGesture"/>; this file is the window work. The card is part of
/// Root, so the full-screen hide (which fades Root) hides the card with it, and the
/// transparent window around the card lets clicks beside it pass through.
/// </summary>
public partial class MainWindow
{
    private bool _curtain;            // hidden by the curtain (the card is out), not by a plain hide
    private bool _curtainGrabZone;    // this press started where a curtain throw may start
    private double _curtainCenterY;   // where along the edge the card waits (DIPs)
    private double _curtainVelocity;  // release velocity of the throw, inherited by the exit slide

    private int CurtainSign => CurtainGesture.EdgeSign(_settings.CurtainEdge);

    /// <summary>Remember whether this press may become a curtain throw (see CurtainGesture.IsGrabZone).</summary>
    private void NoteCurtainGrab(MouseButtonEventArgs e)
    {
        _curtainGrabZone = _settings.CurtainGesture && !_settings.LockPosition
            && CurtainGesture.IsGrabZone(_mode == Mode.Expanded,
                e.GetPosition(Island).X, e.GetPosition(Island).Y,
                Island.ActualWidth, Island.ActualHeight, _settings.CurtainEdge);
    }

    /// <summary>
    /// A drag was let go: if it was a curtain throw, hide behind the card; if it was a
    /// short or slow attempt, spring back to where the grab started. True when the
    /// release is ours and the ordinary landing must not run.
    /// </summary>
    private bool TryCurtainRelease(Vector velocity)
    {
        if (!_settings.CurtainGesture || !_curtainGrabZone) return false;
        var d = CursorDip() - _pressCursor;
        var screen = IslandScreen();
        var bounds = DipRect(screen.Bounds);
        double islandW = Island.ActualWidth * UiScale;
        double islandLeft = Left + (Width - islandW) / 2;
        double edgeGap = CurtainSign > 0
            ? bounds.Right - (islandLeft + islandW)
            : islandLeft - bounds.Left;
        switch (CurtainGesture.DecideRelease(true, _settings.CurtainEdge, d.X, d.Y, velocity.X, edgeGap))
        {
            case CurtainGesture.Release.Hide:
                _curtainVelocity = velocity.X;   // the throw's speed carries into the exit
                CurtainHide(animate: true);
                return true;
            case CurtainGesture.Release.SpringBack:
                // spring home inheriting the hand's velocity — no seam at release
                _px.Target = _pressWindow.X;
                _py.Target = _pressWindow.Y;
                _px.Velocity = velocity.X;
                _py.Velocity = velocity.Y;
                _posActive = true;
                StartRendering();
                return true;
            default:
                return false;
        }
    }

    /// <summary>Hide behind the curtain card (remembered between starts).</summary>
    private void CurtainHide(bool animate)
    {
        _curtain = true;
        _curtainCenterY = Top + IslandTopMargin + Island.ActualHeight * UiScale / 2;
        _settings.CurtainMonitor = IslandScreen().DeviceName;
        HideIsland(animate && !MotionOff);   // reduced motion: straight to the card, no slide
    }

    /// <summary>The monitor the card belongs to: the remembered one, else the island's, else primary.</summary>
    private Forms.Screen CurtainScreen()
    {
        foreach (var s in Forms.Screen.AllScreens)
            if (s.DeviceName == _settings.CurtainMonitor) return s;
        return IslandScreen();
    }

    /// <summary>Put the card (and the window under it) at its edge of its monitor.</summary>
    private void PlaceCurtainCard()
    {
        var screen = CurtainScreen();
        var bounds = DipRect(screen.Bounds);
        var work = DipRect(screen.WorkingArea);
        var (cardW, cardH, opacity) = CurtainGesture.CardGeometry(_settings.CurtainCardSize, _settings.CurtainCardOpacity);
        CurtainCard.Width = cardW;
        CurtainCard.Height = cardH;
        CurtainCard.Opacity = opacity;
        CurtainCard.HorizontalAlignment = CurtainSign > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        CurtainCard.Margin = CurtainSign > 0 ? new Thickness(0, 0, 6, 0) : new Thickness(6, 0, 0, 0);
        CurtainCard.CornerRadius = CurtainSign > 0
            ? new CornerRadius(18, 6, 6, 18) : new CornerRadius(6, 18, 18, 6);
        double centerY = _curtainCenterY > 0 ? _curtainCenterY : work.Top + work.Height / 2;
        var (_, cardTop) = CurtainGesture.CardPlace(_settings.CurtainEdge,
            bounds.Left, bounds.Right, work.Top, work.Bottom, centerY, cardW, cardH);
        // the card hugs the window's side (6 DIP margin) and sits centred vertically in it
        double left = CurtainSign > 0 ? bounds.Right - Width : bounds.Left;
        MoveWindow(left, cardTop + cardH / 2 - Height / 2);
        UpdateCurtainCard();
    }

    /// <summary>Character, time and the one badge that matters most right now.</summary>
    private void UpdateCurtainCard()
    {
        if (!_curtain) return;
        CurtainCharacter.Kind = _settings.Character;
        string now = DateTime.Now.ToString(ClockFormat, System.Globalization.CultureInfo.InvariantCulture);
        if (CurtainTime.Text != now) CurtainTime.Text = now;
        string badge =
            _unread > 0 ? (_unread > 99 ? "99+" : _unread.ToString()) :
            _timer.Active ? _timer.Display :
            _lastMedia?.IsPlaying == true ? "♪" : "";
        CurtainBadge.Visibility = badge.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (CurtainBadgeText.Text != badge) CurtainBadgeText.Text = badge;
    }

    // ------------------------------------------------------------------ pulling the card back

    private bool _cardPressed;
    private double _cardBaseShift;   // shift when grabbed (mid-spring grabs continue from there)
    private Point _cardPress;
    private readonly List<(DateTime T, Point P)> _cardSamples = new();

    private void CurtainCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _cardPressed = true;
        _cardPress = CursorDip();
        _cardSamples.Clear();
        _cardSamples.Add((DateTime.Now, _cardPress));
        // grabbable mid-spring: continue from the on-screen value, never jump to rest
        _cardBaseShift = CurtainCardShift.X;
        CurtainCardShift.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
        CurtainCardShift.X = _cardBaseShift;
        CurtainCard.CaptureMouse();
        e.Handled = true;
    }

    private void CurtainCard_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_cardPressed || e.LeftButton != MouseButtonState.Pressed) return;
        var c = CursorDip();
        _cardSamples.Add((DateTime.Now, c));
        if (_cardSamples.Count > 16) _cardSamples.RemoveAt(0);
        // 1:1 with the hand inward, rubber-band resistance outward past its edge
        double dx = _cardBaseShift + (c.X - _cardPress.X);
        CurtainCardShift.X = CurtainGesture.CardShift(_settings.CurtainEdge, dx);
    }

    private void CurtainCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_cardPressed) return;
        _cardPressed = false;
        CurtainCard.ReleaseMouseCapture();
        var travel = CursorDip() - _cardPress;
        var d = new Vector(_cardBaseShift + travel.X, travel.Y);
        var recent = _cardSamples.Where(s => (DateTime.Now - s.T).TotalMilliseconds < 90).ToList();
        double vx = recent.Count < 2 ? 0
            : (recent[^1].P.X - recent[0].P.X) / Math.Max(0.012, (recent[^1].T - recent[0].T).TotalSeconds);
        var decide = CurtainGesture.DecideCardRelease(_settings.CurtainEdge, d.X, d.Y, vx, clicked: true);
        if (decide == CurtainGesture.CardRelease.Return)
        {
            CurtainCardShift.X = 0;
            ShowIsland();   // slides back in from the curtain edge
            if (MotionOff) { _x.Snap(0); _y.Snap(0); }   // reduced motion: already home
        }
        else
        {
            // spring back to the edge with the same motion the island uses
            if (MotionOff) { CurtainCardShift.X = 0; e.Handled = true; return; }
            var anim = new DoubleAnimation(CurtainCardShift.X, 0, TimeSpan.FromMilliseconds(420))
            { EasingFunction = new SpringEase { DampingRatio = MotionNow == MotionKind.Expressive ? 0.55 : 0.9 } };
            CurtainCardShift.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, anim);
        }
        e.Handled = true;
    }

    // ------------------------------------------------------------------ settings

    private void RefreshCurtainSettings()
    {
        CurtainGestureSwitch.IsChecked = _settings.CurtainGesture;
        CurtainEdgeLeft.IsChecked = _settings.CurtainEdge == "left";
        CurtainEdgeRight.IsChecked = _settings.CurtainEdge != "left";
        CurtainSizeSlider.Label = L.T("Размер карточки");
        CurtainOpacitySlider.Label = L.T("Прозрачность карточки");
        CurtainSizeSlider.Format = CurtainOpacitySlider.Format = v => $"{v:0}%";
        CurtainSizeSlider.Value = Math.Clamp(_settings.CurtainCardSize, 70, 140);
        CurtainOpacitySlider.Value = Math.Clamp(_settings.CurtainCardOpacity, 25, 100);
    }

    private void CurtainSettings_Click(object sender, RoutedEventArgs e)
    {
        _settings.CurtainGesture = CurtainGestureSwitch.IsChecked == true;
        _settings.Save();
    }

    private void CurtainEdge_Checked(object sender, RoutedEventArgs e)
    {
        if (_settingsLoading || !IsLoaded) return;
        _settings.CurtainEdge = CurtainEdgeLeft.IsChecked == true ? "left" : "right";
        _settings.Save();
        if (_curtain) PlaceCurtainCard();
    }

    private void CurtainSize_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_settingsLoading || !IsLoaded) return;
        _settings.CurtainCardSize = (int)Math.Round(e.NewValue);
        _settings.SaveSoon();
        if (_curtain) PlaceCurtainCard();
    }

    private void CurtainOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_settingsLoading || !IsLoaded) return;
        _settings.CurtainCardOpacity = (int)Math.Round(e.NewValue);
        _settings.SaveSoon();
        if (_curtain) PlaceCurtainCard();
    }

    // ------------------------------------------------------------------ Alt+click: customise this part

    /// <summary>
    /// Alt+click on the island opens the customisation of the part that was clicked
    /// (3.1.0): clock → clock font and size, character → Персонаж, cover → cover shape,
    /// frame/edge → frame colour and thickness, weather → the weather tab, tabs →
    /// Раскладка, Home → Главная, the rest → Внешний вид. The part settings live in
    /// one tile in Внешний вид; Alt+click scrolls it into view. Section indexes follow
    /// SettingsSections order.
    /// </summary>
    private void OpenAtelierFor(DependencyObject? source, Point at)
    {
        int section = 1;   // Внешний вид
        bool partTile = false, weather = false;
        for (var d = source; d != null; d = d is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
                 ? System.Windows.Media.VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is FrameworkElement fe)
            {
                if (fe.Name is "Character" or "MenuBuddy" or "Eyes") { section = 2; break; }
                if (fe.Name is "CompactTime" or "ExpandedTime") { partTile = true; break; }        // the clock
                if (fe.Name is "MiniArt" or "HomeArt" or "BarArt" or "ArtRecord") { partTile = true; break; }   // the cover
                if (fe.Name is "CompactWeather" or "CompactTemp" or "CompactWeatherIcon" or "WeatherPage") { weather = true; break; }
                if (fe.Name is "TabStrip" or "TabArea") { section = 8; break; }
                if (fe.Name is "HomePage" or "ActionsGrid" or "HomeApps") { section = 3; break; }
                if (fe.Name is "WidgetsPage") { section = 8; break; }
                if (fe.Name is "IslandShape" or "IslandBody") { partTile = true; break; }          // the frame / edge
            }
            if (d == Island) break;
        }
        // a click hugging the island's edge is the frame, whatever lies under it
        if (!partTile && section == 1 && !weather && Island.ActualWidth > 0
            && (at.X < 7 || at.Y < 7 || at.X > Island.ActualWidth - 7 || at.Y > Island.ActualHeight - 7))
            partTile = true;
        if (weather)
        {
            if (_hidden) ShowIsland();
            OpenTab(TabWeather);
            return;
        }
        if (partTile) { OpenLookPart(); return; }
        if (_hidden) ShowIsland();
        OpenTab(TabSettings);
        OpenSettingsSection(section);
    }
}

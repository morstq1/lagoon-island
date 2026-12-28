using System.Windows;
using Lagoon.Services;
using Forms = System.Windows.Forms;

namespace Lagoon;

/// <summary>
/// Where the island lives (Settings → Behaviour → Island position): the classic free place at
/// the top, anchored to the left or right edge, or on the taskbar. Anchored, the island hugs
/// its edge and opens away from it — inward from a side, up from the taskbar — with the window
/// re-placed on every morph frame so the anchored edge never moves and the island never leaves
/// the work area (<see cref="IslandPlacement"/> does the maths). A drag still follows the hand
/// anywhere; on release the island glides back to its edge at the height (or along the taskbar,
/// at the spot) where it was let go, and a flick out through the edge hides it, as the upward
/// flick does at the top.
///
/// Linux notes, honestly: positioning is real on X11. On Wayland the compositor decides where
/// a window goes and may ignore the requested place entirely — the setting still applies
/// (and works where the compositor allows it, e.g. XWayland), and Settings says so instead
/// of pretending. "Taskbar" is the strip the work area leaves of the monitor (a panel/dock
/// reserving space); with no reserved strip the bottom 48 DIP are assumed, as on Windows.
///
/// How the older modes combine, honestly:
/// — LockPosition locks the drag in every place; choosing a place in Settings still moves the
///   island (that is the user asking), and "follow the monitor" / per-app places stay off while
///   locked, as before.
/// — PlacePerApp is a free place per program, which contradicts an anchored edge: while the
///   island is anchored it does not float to per-app places (they are kept, untouched, and work
///   again at the top). A drag at an edge sets the edge offset, never a per-app place.
/// — FollowMonitor hops to the cursor's monitor and anchors to the same edge there.
/// — The docked notch shape only exists at the top edge; anchored elsewhere the island floats
///   (the style choice is kept and returns with the top place), but a docked island still
///   keeps the notch's 6 DIP gap from the physical edge in every place (2.21.2).
/// — StaticIsland only stills the motion: place changes and monitor hops then jump, not glide.
/// </summary>
public partial class MainWindow
{
    private IslandPlace Place => IslandPlacement.Parse(_settings.IslandPosition);
    private bool EdgeAnchored => Place != IslandPlace.Top;

    /// <summary>The notch style right now: chosen, and the island is at the top where it belongs.</summary>
    private bool DockedNow => _settings.Docked && Place == IslandPlace.Top;

    /// <summary>The physical edge the notch hangs from in the current place.</summary>
    private ScreenEdge NotchEdge => Place switch
    {
        IslandPlace.Left => ScreenEdge.Left,
        IslandPlace.Right => ScreenEdge.Right,
        IslandPlace.Taskbar => TaskbarEdge(),
        _ => ScreenEdge.Top,
    };

    private ScreenEdge TaskbarEdge()
    {
        var (bounds, work) = AnchorRects();
        return IslandPlacement.TaskbarStrip(bounds, work).Edge;
    }

    // ------------------------------------------------------------------ the anchor

    /// <summary>The monitor the anchored island belongs to: the remembered one, else its own, else the primary.</summary>
    private Forms.Screen AnchorScreen()
    {
        foreach (var s in Forms.Screen.AllScreens)
            if (s.DeviceName == _settings.IslandMonitor) return s;
        return IslandScreen();
    }

    /// <summary>The monitor the island is on right now (by its centre; the primary before first placement).</summary>
    private Forms.Screen IslandScreen() =>
        Forms.Screen.FromPoint(new System.Drawing.Point(
            (int)((Left + Width / 2) * Dpi), (int)((Top + IslandTopMargin + 18) * Dpi)));

    private IslandPlacement.RectD DipRect(System.Drawing.Rectangle r) =>
        new(r.Left / Dpi, r.Top / Dpi, r.Width / Dpi, r.Height / Dpi);

    private (IslandPlacement.RectD Bounds, IslandPlacement.RectD Work) AnchorRects()
    {
        // before the window opens there are no screens yet (the constructor places the
        // window once, Opened places it again for real): fall back to the primary size
        if (Forms.Screen.AllScreens.Length == 0)
        {
            var fallback = new IslandPlacement.RectD(0, 0,
                Math.Max(320, SystemParameters.PrimaryScreenWidth),
                Math.Max(240, SystemParameters.PrimaryScreenHeight));
            return (fallback, fallback);
        }
        var screen = AnchorScreen();
        return (DipRect(screen.Bounds), DipRect(screen.WorkingArea));
    }

    /// <summary>Where the island's body (visual size, DIPs) sits at its anchor.</summary>
    private IslandPlacement.RectD AnchorIslandRect(double visualWidth, double visualHeight)
    {
        var (bounds, work) = AnchorRects();
        var rect = IslandPlacement.IslandRect(Place, bounds, work, _settings.IslandEdgeOffset,
            visualWidth, visualHeight, CompactHeight * UiScale);
        if (!_settings.Docked) return rect;
        // a small gap from the physical edge: the gradient transition stays visible
        const double notchGap = 6;
        return NotchEdge switch
        {
            ScreenEdge.Left => rect with { Left = bounds.Left + notchGap },
            ScreenEdge.Right => rect with { Left = bounds.Right - visualWidth - notchGap },
            ScreenEdge.Bottom => rect with { Top = bounds.Bottom - visualHeight - notchGap },
            _ => rect with { Top = bounds.Top + notchGap },
        };
    }

    /// <summary>The window's corner for an island of this visual size at its anchor:
    /// the island is centred in the window and hangs IslandTopMargin below its top.</summary>
    private Point AnchorWindowPos(double visualWidth, double visualHeight)
    {
        var rect = AnchorIslandRect(visualWidth, visualHeight);
        return new Point(rect.Left - (Width - visualWidth) / 2, rect.Top - IslandTopMargin);
    }

    /// <summary>
    /// Every morph frame: the anchored edge stays put while the size changes. At rest the window
    /// is placed exactly; mid-glide (a place change, a monitor hop, a drag's landing) the float
    /// springs are re-aimed at the anchor for the size of this frame, so opening on the way
    /// still lands inside the screen.
    /// </summary>
    private void SyncAnchorToSize()
    {
        if (!EdgeAnchored || _dragging || _hidden) return;
        var pos = AnchorWindowPos(_w.Value * UiScale, _h.Value * UiScale);
        if (_posActive) { _px.Target = pos.X; _py.Target = pos.Y; }
        else if (Math.Abs(Left - pos.X) > 0.01 || Math.Abs(Top - pos.Y) > 0.01) MoveWindow(pos.X, pos.Y);
    }

    /// <summary>Float to the anchor (jump, when motion is off / the island is static).</summary>
    private void GlideToAnchor(bool fromCurrent = false)
    {
        if (!EdgeAnchored || _hidden) return;
        if (MotionOff)
        {
            var pos = AnchorWindowPos(_w.Value * UiScale, _h.Value * UiScale);
            MoveWindow(pos.X, pos.Y);
            return;
        }
        if (fromCurrent) { _px.Snap(Left); _py.Snap(Top); }
        var target = AnchorWindowPos(_w.Target * UiScale, _h.Target * UiScale);
        _px.Target = target.X;
        _py.Target = target.Y;
        _posActive = true;
        StartRendering();
    }

    /// <summary>Remember which monitor the island is on, so its anchor (and the next start) stays there.</summary>
    private void RememberIslandScreen() => _settings.IslandMonitor = IslandScreen().DeviceName;

    /// <summary>Choose the island's place (Settings, "pin at the top centre", demo commands).</summary>
    private void SetIslandPosition(string id)
    {
        var place = IslandPlacement.Parse(id);
        if (!_hidden) RememberIslandScreen();   // anchor to the monitor it is on now, not a remembered one
        _settings.IslandPosition = IslandPlacement.Id(place);
        _placeOwner = null;   // per-app places pause while anchored; back at the top the front program's is picked up below
        _settings.Save();
        ApplyDock(animate: false);   // the notch margin/shape follow DockedNow
        UpdateHideMenuLabel();
        if (_hidden) { PlaceHandle(); return; }
        if (place == IslandPlace.Top)
        {
            if (_settings.PlacePerApp && _frontApp != null && _settings.AppPlaces.ContainsKey(_frontApp))
                _placeOwner = _frontApp;
            FloatToPlace();
        }
        else GlideToAnchor(fromCurrent: true);
        Kick(3);
        CaptureFrost();
    }

    /// <summary>Once a second: the panel moved or resized, a monitor went away, the resolution
    /// changed — an anchored island quietly re-anchors (its handle too, while hidden).</summary>
    private void WatchAnchor()
    {
        if (!EdgeAnchored || _dragging || _posActive || _fullscreenHidden || _editMode || _liveDemo) return;
        if (_hidden)
        {
            var want = HandleWindowPos();
            if (Math.Abs(Left - want.X) > 1.5 || Math.Abs(Top - want.Y) > 1.5) PlaceHandle();
            return;
        }
        if (_rendering && !(_w.IsSettled && _h.IsSettled)) return;   // mid-morph the anchor is synced per frame
        var pos = AnchorWindowPos(_w.Value * UiScale, _h.Value * UiScale);
        if (Math.Abs(Left - pos.X) > 1.5 || Math.Abs(Top - pos.Y) > 1.5) GlideToAnchor(fromCurrent: true);
    }

    // ------------------------------------------------------------------ drag landing & hiding

    /// <summary>A drag let go at an anchored edge: land on the edge of the monitor it was let go
    /// over, at that spot along it. False when the flick was out through the edge: hide instead.</summary>
    private bool LandOnEdge(Vector velocity)
    {
        double centerX = _px.Target + Width / 2 + velocity.X * 0.07;
        double centerY = _py.Target + IslandTopMargin + Island.Bounds.Height * UiScale / 2 + velocity.Y * 0.07;
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)(centerX * Dpi), (int)(centerY * Dpi)));
        var bounds = DipRect(screen.Bounds);
        var work = DipRect(screen.WorkingArea);
        _settings.IslandMonitor = screen.DeviceName;   // even when flicked out: the handle stays on this monitor
        if (FlickedOut(velocity, centerX, centerY, bounds, work)) return false;
        _settings.IslandEdgeOffset = IslandPlacement.OffsetOf(Place, bounds, work, centerX, centerY);
        _settings.Save();
        GlideToAnchor();
        return true;
    }

    /// <summary>Thrown out through its edge (or dragged mostly past it): hide, like the upward flick at the top.</summary>
    private bool FlickedOut(Vector v, double centerX, double centerY,
        IslandPlacement.RectD bounds, IslandPlacement.RectD work)
    {
        var (dx, dy) = IslandPlacement.HideDirection(Place, bounds, work);
        if (dx < 0) return centerX < work.Left + 6 || v.X < -900 && centerX < work.Left + 90;
        if (dx > 0) return centerX > work.Right - 6 || v.X > 900 && centerX > work.Right - 90;
        if (dy > 0) return centerY > bounds.Bottom - 6 || v.Y > 900 && centerY > bounds.Bottom - 90;
        return centerY < bounds.Top + 6 || v.Y < -900 && centerY < bounds.Top + 90;
    }

    /// <summary>The way out through the island's edge, for the hide/show slide.</summary>
    private (double X, double Y) HideDir()
    {
        var (bounds, work) = AnchorRects();
        return IslandPlacement.HideDirection(Place, bounds, work);
    }

    /// <summary>Cursor yield: pressed against the island's own edge it comes back at once,
    /// as it does at the very top edge in the classic place. Cursor in screen pixels.</summary>
    private bool AtAnchorEdge(Native.POINT cursor)
    {
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point(cursor.X, cursor.Y));
        var (dx, dy) = IslandPlacement.HideDirection(Place, DipRect(screen.Bounds), DipRect(screen.WorkingArea));
        if (dx < 0) return cursor.X <= screen.Bounds.Left + 1;
        if (dx > 0) return cursor.X >= screen.Bounds.Right - 2;
        if (dy > 0) return cursor.Y >= screen.Bounds.Bottom - 2;
        return cursor.Y <= screen.Bounds.Top + 1;
    }

    /// <summary>The labels say how it hides: a swipe up only at the top.</summary>
    private void UpdateHideMenuLabel()
    {
        bool top = Place == IslandPlace.Top;
        if (HideMenuItem != null)
            HideMenuItem.Header = L.T(top ? "Спрятать (смахнуть вверх)" : "Спрятать остров");
    }

    // ------------------------------------------------------------------ the hidden handle

    /// <summary>Which way the hidden handle lies: along its edge.</summary>
    private bool HandleVertical => HideDir().X != 0;

    /// <summary>Put the handle (and the window under it) at the island's edge, at its spot along it.</summary>
    private void PlaceHandle()
    {
        HandlePill.BeginAnimation(WidthProperty, null);
        HandlePill.BeginAnimation(HeightProperty, null);
        var (dx, dy) = HideDir();
        if (dx != 0)
        {
            Handle.Width = 20; Handle.Height = 150;
            Handle.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            Handle.HorizontalAlignment = dx < 0 ? Avalonia.Layout.HorizontalAlignment.Left : Avalonia.Layout.HorizontalAlignment.Right;
            HandlePill.Width = 6; HandlePill.Height = 56;
            HandlePill.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            HandlePill.HorizontalAlignment = dx < 0 ? Avalonia.Layout.HorizontalAlignment.Left : Avalonia.Layout.HorizontalAlignment.Right;
            HandlePill.Margin = dx < 0 ? new Thickness(3, 0, 0, 0) : new Thickness(0, 0, 3, 0);
        }
        else
        {
            Handle.Width = 150; Handle.Height = 20;
            Handle.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            Handle.VerticalAlignment = dy > 0 ? Avalonia.Layout.VerticalAlignment.Bottom : Avalonia.Layout.VerticalAlignment.Top;
            HandlePill.Width = 56; HandlePill.Height = 6;
            HandlePill.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            HandlePill.VerticalAlignment = dy > 0 ? Avalonia.Layout.VerticalAlignment.Bottom : Avalonia.Layout.VerticalAlignment.Top;
            HandlePill.Margin = dy > 0 ? new Thickness(0, 0, 0, 3) : new Thickness(0, 3, 0, 0);
        }
        var pos = HandleWindowPos();
        MoveWindow(pos.X, pos.Y);
    }

    /// <summary>The window's corner while hidden, so the handle pill lies on the island's edge.</summary>
    private Point HandleWindowPos()
    {
        if (Place == IslandPlace.Top) return new Point(Left, MonitorTop());   // as it always was
        var (bounds, work) = AnchorRects();
        var (dx, dy) = IslandPlacement.HideDirection(Place, bounds, work);
        double offset = Math.Clamp(_settings.IslandEdgeOffset, 0, 1);
        if (dx < 0)
        {
            double centerY = Math.Clamp(work.Top + offset * work.Height, work.Top + 80, work.Bottom - 80);
            return new Point(work.Left + 2 - 3, centerY - Height / 2);   // the pill 2 DIP off the edge
        }
        if (dx > 0)
        {
            double centerY = Math.Clamp(work.Top + offset * work.Height, work.Top + 80, work.Bottom - 80);
            return new Point(work.Right - 2 - (Width - 3), centerY - Height / 2);
        }
        double centerX = Math.Clamp(bounds.Left + offset * bounds.Width, bounds.Left + 80, bounds.Right - 80);
        return dy > 0
            ? new Point(centerX - Width / 2, bounds.Bottom - 2 - (Height - 3))
            : new Point(centerX - Width / 2, bounds.Top);
    }
}

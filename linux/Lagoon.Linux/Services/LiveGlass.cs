using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Lagoon.Services;

/// <summary>
/// What the person asked the desktop for: animations off means things move
/// straight to where they go; transparency off (or LAGOON_NO_TRANSPARENCY)
/// means solid surfaces instead of glass.
/// </summary>
public static class Motion
{
    private static volatile bool _reduced;
    private static long _reducedAt;
    private static int _reducedBusy;

    /// <summary>
    /// Never blocks the caller: this is read from animation paths on the UI thread, and a
    /// synchronous gsettings (2 s timeout) there froze the island whenever DConf was slow.
    /// The last known value is returned; a background probe refreshes it at most every 5 s.
    /// </summary>
    public static bool Reduced
    {
        get
        {
            long now = Environment.TickCount64;
            if (now - Interlocked.Read(ref _reducedAt) >= 5000
                && Interlocked.Exchange(ref _reducedBusy, 1) == 0)
            {
                Interlocked.Exchange(ref _reducedAt, now);
                _ = Task.Run(() =>
                {
                    try
                    {
                        if (LinuxEnv.Has("gsettings"))
                        {
                            var r = LinuxEnv.Run("gsettings", ["get", "org.gnome.desktop.interface", "enable-animations"], 2000);
                            if (r.Ok) _reduced = r.Out.Trim().Equals("false", StringComparison.OrdinalIgnoreCase);
                        }
                    }
                    catch { /* keep the last known value */ }
                    finally { Interlocked.Exchange(ref _reducedBusy, 0); }
                });
            }
            return _reduced;
        }
    }

    private static bool _noTransparency;
    private static DateTime _checked;

    /// <summary>Transparency off (read at most every few seconds). Linux has no single
    /// switch for this; the env var is the honest one, desktops differ too much to guess.</summary>
    public static bool NoTransparency
    {
        get
        {
            if ((DateTime.Now - _checked).TotalSeconds < 5) return _noTransparency;
            _checked = DateTime.Now;
            _noTransparency = Environment.GetEnvironmentVariable("LAGOON_NO_TRANSPARENCY") is "1" or "true";
            return _noTransparency;
        }
    }
}

/// <summary>
/// Glass drawn by the compositor itself where it offers it: Avalonia's
/// transparency levels (acrylic/blur on KWin and some Wayland compositors),
/// the KDE blur-behind property on X11, and an XShape rounded region.
/// Where none of that exists the window is simply transparent and the
/// island's own wallpaper blur shows — no fake claims.
/// </summary>
public static class LiveGlass
{
    /// <summary>Once, when the window exists: see-through client area, no system border.</summary>
    public static void Prepare(Window w, bool roundCorners = false)
    {
        try
        {
            w.TransparencyLevelHint = [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent];
            w.Background = Brushes.Transparent;
            w.ExtendClientAreaToDecorationsHint = true;
            w.SystemDecorations = SystemDecorations.None;
        }
        catch (Exception e) { Log.Write("live glass prepare: " + e.Message); }
    }

    private static bool _logged;

    /// <summary>Turns the live blur behind the window on or off (KDE property; other compositors decide themselves).</summary>
    public static void Blur(IntPtr h, bool on)
    {
        if (h == IntPtr.Zero) return;
        X11Native.SetKdeBlur(h, on);
        if (!_logged) { _logged = true; Log.Write($"live glass: blur {(on ? "on" : "off")} (KDE property / compositor transparency)"); }
    }

    /// <summary>The shape of the glass: a rounded rectangle the size of the window (DIPs → pixels, X11 XShape).</summary>
    public static void Round(Window w, double radius, double width = double.NaN, double height = double.NaN)
    {
        var h = w.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        double ww = !double.IsNaN(width) ? width : w.Bounds.Width > 0 ? w.Bounds.Width : w.Width;
        double wh = !double.IsNaN(height) ? height : w.Bounds.Height > 0 ? w.Bounds.Height : w.Height;
        if (h == IntPtr.Zero || !(ww > 0) || !(wh > 0)) return;
        double scale = w.RenderScaling;
        int pw = (int)Math.Round(ww * scale), ph = (int)Math.Round(wh * scale);
        int r = (int)Math.Round((radius + 1.5) * scale);
        X11Native.SetRoundedShape(h, 0, 0, pw, ph, r);
    }

    /// <summary>Shows only this rounded part of a popup window (x, y, width, height in its own DIPs).</summary>
    public static void Shape(IntPtr h, Visual root, double x, double y, double width, double height, double radius)
    {
        if (h == IntPtr.Zero) return;
        double scale = TopLevel.GetTopLevel(root)?.RenderScaling ?? 1;
        int px = (int)Math.Round(x * scale), py = (int)Math.Round(y * scale);
        int pw = (int)Math.Round(width * scale), ph = (int)Math.Round(height * scale);
        int r = (int)Math.Round((radius + 1.5) * scale);
        X11Native.SetRoundedShape(h, px, py, pw, ph, r);
    }

    /// <summary>A menu (or any popup) of live glass: blurred behind, cut to a rounded rectangle.</summary>
    public static void Popup(Visual root, double radius)
    {
        if (TopLevel.GetTopLevel(root) is not Window w) return;
        var h = w.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (h == IntPtr.Zero) return;
        // shape first, then blur: blur on a window without its shape shows square corners for a moment
        Round(w, radius);
        Blur(h, true);
    }

    /// <summary>
    /// Lives on the desktop: below everything, just above the wallpaper
    /// (_NET_WM_STATE_BELOW + desktop window type on X11; on Wayland the
    /// compositor decides and this honestly does nothing).
    /// </summary>
    public static bool OwnByDesktop(IntPtr h)
    {
        if (h == IntPtr.Zero || !X11Native.Available) return false;
        X11Native.SetState(h, "_NET_WM_STATE_BELOW", true);
        X11Native.SetState(h, "_NET_WM_STATE_ABOVE", false);
        return true;
    }

    /// <summary>Not owned by the desktop any more (while in front of everything).</summary>
    public static void Disown(IntPtr h) => X11Native.SetState(h, "_NET_WM_STATE_BELOW", false);

    public static bool IsOwnedByDesktop(IntPtr h) =>
        X11Native.WindowState(h).Contains("_NET_WM_STATE_BELOW");
}

/// <summary>A window gliding to a new place and size on a spring (a little overshoot, then settles).</summary>
public sealed class WindowSpring
{
    private readonly Window _w;
    private readonly double _pad;
    private double[] _x = new double[4], _v = new double[4], _to = new double[4];
    private bool _running;
    private Action? _done;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private DateTime _last;
    public double Stiffness = 260, Damping = 26;

    /// <summary>pad: the window is this much larger than what it shows on every side; targets are given without it.</summary>
    public WindowSpring(Window w, double pad = 0)
    {
        _w = w;
        _pad = pad;
        _timer.Tick += (_, _) => Tick();
    }

    /// <summary>Every frame, before the window takes the new place and size (window rectangle, with the pad).</summary>
    public event Action<Rect>? Resizing;

    public bool Running => _running;

    /// <summary>Stops where it is (the window closed): nothing more is done to it.</summary>
    public void Stop() { _running = false; _done = null; _timer.Stop(); }

    /// <summary>Called every frame with the current bounds (for things that follow the window).</summary>
    public event Action<Rect>? Step;

    public void To(Rect target, Action? done = null)
    {
        if (!_running)
        {
            double scale = Math.Max(0.1, _w.RenderScaling);
            _x = [_w.Position.X / scale + _pad, _w.Position.Y / scale + _pad, _w.Width - 2 * _pad, _w.Height - 2 * _pad];
            _v = new double[4];
            _running = true;
            _last = DateTime.UtcNow;
            _timer.Start();
        }
        _to = [target.X, target.Y, target.Width, target.Height];
        _done = done;
        if (Motion.Reduced)
        {
            // no animations wanted: straight there
            _x = (double[])_to.Clone(); _v = new double[4];
            Apply();
            Step?.Invoke(target);
            _running = false; _timer.Stop();
            var d = _done; _done = null; d?.Invoke();
        }
    }

    private void Apply()
    {
        var r = new Rect(_x[0] - _pad, _x[1] - _pad, Math.Max(20, _x[2]) + 2 * _pad, Math.Max(20, _x[3]) + 2 * _pad);
        Resizing?.Invoke(r);
        double scale = Math.Max(0.1, _w.RenderScaling);
        _w.Position = new PixelPoint((int)Math.Round(r.X * scale), (int)Math.Round(r.Y * scale));
        _w.Width = r.Width;
        _w.Height = r.Height;
    }

    private void Tick()
    {
        if (!_running) return;
        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - _last).TotalSeconds, 0.001, 1 / 30.0);
        _last = now;
        bool settled = true;
        for (int i = 0; i < 4; i++)
        {
            double a = (_to[i] - _x[i]) * Stiffness - _v[i] * Damping;
            _v[i] += a * dt;
            _x[i] += _v[i] * dt;
            if (Math.Abs(_to[i] - _x[i]) > 0.4 || Math.Abs(_v[i]) > 4) settled = false;
        }
        if (settled) _x = (double[])_to.Clone();
        Apply();
        Step?.Invoke(new Rect(_x[0], _x[1], _x[2], _x[3]));
        if (settled)
        {
            _running = false;
            _timer.Stop();
            var d = _done; _done = null;
            d?.Invoke();
        }
    }
}

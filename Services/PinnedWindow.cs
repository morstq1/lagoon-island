using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Lagoon.Services;

/// <summary>
/// One window pinned above all the others (morstq: «закрепить одно окно поверх
/// других чтобы оно не закрывалось само когда тыкаешь не на это окно, пусть
/// закрепленное окно будет подсвечиваться темой островка, обычно светло
/// синий»). The window gets HWND_TOPMOST, so clicking elsewhere never covers
/// it, and a click-through frame in the island theme's accent colour hugs it
/// and follows it while it moves or resizes. Pinning another window moves the
/// pin; unpinning (or the window closing) puts everything back, including the
/// window's own always-on-top state from before.
/// </summary>
public sealed class PinnedWindow
{
    private const int WS_EX_TOPMOST = 0x8;
    private const int WS_EX_TRANSPARENT = 0x20;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNotTopmost = new(-2);
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10,
        SWP_NOOWNERZORDER = 0x200, SWP_SHOWWINDOW = 0x40;

    private readonly DispatcherTimer _follow = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private Window? _frame;
    private Border? _border;
    private bool _wasTopmost;
    private int _tick;

    public IntPtr Handle { get; private set; }
    public bool IsPinned => Handle != IntPtr.Zero;
    public string Title => IsPinned ? Native.WindowText(Handle) : "";

    /// <summary>The pin went away by itself (the window closed).</summary>
    public event Action? Released;

    public PinnedWindow() => _follow.Tick += (_, _) => Follow();

    /// <summary>Pin this window (replacing any current pin) and show the accent frame.</summary>
    public void Pin(IntPtr hwnd, Color accent)
    {
        if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return;
        if (Handle == hwnd) { SetAccent(accent); return; }
        Unpin(restore: true);
        Handle = hwnd;
        _wasTopmost = (Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
        Native.SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0,
            SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        ShowFrame(accent);
        _follow.Start();
        Follow();
    }

    /// <summary>Take the pin off; the window keeps its own topmost state from before the pin.</summary>
    public void Unpin() => Unpin(restore: true);

    private void Unpin(bool restore)
    {
        _follow.Stop();
        if (Handle != IntPtr.Zero && restore && Native.IsWindow(Handle) && !_wasTopmost)
            Native.SetWindowPos(Handle, HwndNotTopmost, 0, 0, 0, 0,
                SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        Handle = IntPtr.Zero;
        _frame?.Close();
        _frame = null;
        _border = null;
    }

    /// <summary>The island theme changed: the frame follows its accent.</summary>
    public void SetAccent(Color accent)
    {
        if (_border == null) return;
        _border.BorderBrush = new SolidColorBrush(accent);
        if (_border.Effect is DropShadowEffect glow) glow.Color = accent;
    }

    private void ShowFrame(Color accent)
    {
        _border = new Border
        {
            BorderThickness = new Thickness(3),
            CornerRadius = new CornerRadius(10),
            Background = Brushes.Transparent,
            IsHitTestVisible = false,
            Effect = new DropShadowEffect
            {
                Color = accent, BlurRadius = 14, ShadowDepth = 0, Opacity = 0.75,
            },
        };
        _border.BorderBrush = new SolidColorBrush(accent);
        _frame = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            IsHitTestVisible = false,
            Focusable = false,
            Content = _border,
            Width = 10,
            Height = 10,
            Left = -100,
            Top = -100,
        };
        _frame.SourceInitialized += (_, _) =>
        {
            // clicks pass through the frame onto whatever is under it, and it
            // never takes focus or shows in Alt+Tab
            var h = new WindowInteropHelper(_frame).Handle;
            int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
            Native.SetWindowLong(h, Native.GWL_EXSTYLE,
                ex | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
        };
        _frame.Show();
    }

    private void Follow()
    {
        if (Handle == IntPtr.Zero) return;
        if (!Native.IsWindow(Handle))
        {
            Unpin(restore: false);   // the window is gone: nothing to restore
            Released?.Invoke();
            return;
        }
        if (_frame == null) return;
        var frameHwnd = new WindowInteropHelper(_frame).Handle;
        if (Native.IsIconic(Handle))
        {
            _frame.Hide();   // minimized: no frame floating over the desktop
            return;
        }
        if (!_frame.IsVisible) _frame.Show();
        if (!Native.GetWindowRect(Handle, out var r)) return;
        // hug the window in physical pixels, a little outside its own border
        const int pad = 3;
        Native.SetWindowPos(frameHwnd, HwndTopmost,
            r.Left - pad, r.Top - pad, r.Right - r.Left + pad * 2, r.Bottom - r.Top + pad * 2,
            SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
        // some apps and the taskbar push topmost windows down now and then:
        // quietly re-assert the pin about twice a second
        if (++_tick % 8 == 0)
            Native.SetWindowPos(Handle, HwndTopmost, 0, 0, 0, 0,
                SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }
}

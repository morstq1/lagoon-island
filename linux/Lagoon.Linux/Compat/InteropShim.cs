// WPF interop-имена на Linux: HWND нет, есть платформенный handle окна Avalonia
// (X11 window id / Wayland surface). Win32-сообщения не приходят: AddHook —
// честный no-op, WndProc острова на Linux не вызывается (горячие клавиши,
// буфер и питание обслуживают Linux-сервисы).
using Avalonia;
using Avalonia.Controls;

namespace System.Windows.Interop
{

public class WindowInteropHelper
{
    private readonly Avalonia.Controls.Window _window;
    public WindowInteropHelper(Avalonia.Controls.Window window) => _window = window;
    public IntPtr Handle => _window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
}

public delegate IntPtr HwndSourceHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled);

public class HwndSource : PresentationSource
{
    private readonly TopLevel? _top;
    public HwndSource(TopLevel? top, Visual? root) { _top = top; RootVisual = root; }
    public IntPtr Handle => _top?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
    public override Visual? RootVisual { get; }
    public static HwndSource? FromHwnd(IntPtr hwnd) => new(null, null);
    public void AddHook(HwndSourceHook hook) { /* Win32-сообщений на Linux нет */ }
    public void RemoveHook(HwndSourceHook hook) { }
}
}

namespace System.Windows
{
    public class CompositionTarget
    {
        private readonly double _scale;
        public CompositionTarget(double scale) => _scale = scale <= 0 ? 1 : scale;
        public Avalonia.Matrix TransformToDevice => Avalonia.Matrix.CreateScale(_scale, _scale);
        public Avalonia.Matrix TransformFromDevice => Avalonia.Matrix.CreateScale(1 / _scale, 1 / _scale);
    }

    public abstract class PresentationSource
    {
        public abstract Avalonia.Visual? RootVisual { get; }
        public CompositionTarget CompositionTarget =>
            new(RootVisual is Avalonia.Controls.TopLevel top ? top.RenderScaling : 1);
        public static PresentationSource? FromVisual(Avalonia.Visual visual)
        {
            var top = TopLevel.GetTopLevel(visual);
            return top == null ? null : new Interop.HwndSource(top, top as Avalonia.Visual);
        }
        public static System.Collections.Generic.IEnumerable<PresentationSource> CurrentSources =>
            System.Linq.Enumerable.Empty<PresentationSource>();
    }
}

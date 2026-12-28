using System.Runtime.InteropServices;
using System.Text;

namespace Lagoon.Services;

/// <summary>
/// The small slice of X11 the island needs (cursor, active window, titles,
/// always-on-top, click-through shape, fake keys, idle time), through
/// libX11/libXtst/libXext/libXss P/Invoke. Everything is best-effort: on
/// Wayland (no DISPLAY, or only XWayland for other apps) calls simply answer
/// "unknown" — the compositor owns windows there and no client API can do
/// these things. One display connection, guarded by a lock; X errors are
/// swallowed by a handler so a vanished window never kills the island.
/// </summary>
internal static class X11Native
{
    private static readonly object Gate = new();
    private static IntPtr _display;
    private static bool _tried;
    private static XErrorHandler? _errorHandler;   // kept alive

    private delegate int XErrorHandler(IntPtr display, IntPtr errorEvent);

    public static bool Available
    {
        get
        {
            lock (Gate)
            {
                if (_display != IntPtr.Zero) return true;
                if (_tried) return false;
                _tried = true;
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) return false;
                try
                {
                    XInitThreads();
                    _errorHandler = (_, _) => 0;
                    XSetErrorHandler(_errorHandler);
                    _display = XOpenDisplay(null);
                }
                catch (Exception e) { Log.Write("x11: " + e.Message); _display = IntPtr.Zero; }
                return _display != IntPtr.Zero;
            }
        }
    }

    /// <summary>Run <paramref name="body"/> with the display held; default when X11 is not there.</summary>
    private static T With<T>(Func<IntPtr, T> body, T fallback = default!)
    {
        if (!Available) return fallback;
        lock (Gate)
        {
            try { return body(_display); }
            catch (Exception e) { Log.Write("x11 call: " + e.Message); return fallback; }
        }
    }

    private static void With(Action<IntPtr> body) => With<object?>(d => { body(d); return null; });

    public static IntPtr Root => With(d => XDefaultRootWindow(d));
    public static (int W, int H) ScreenSize => With(d => (XDisplayWidth(d, XDefaultScreen(d)), XDisplayHeight(d, XDefaultScreen(d))));

    public static bool CursorPos(out int x, out int y)
    {
        int cx = 0, cy = 0;
        bool ok = With(d => XQueryPointer(d, XDefaultRootWindow(d), out _, out _, out cx, out cy, out _, out _, out _) != 0);
        x = cx; y = cy;
        return ok;
    }

    public static void WarpCursor(int x, int y) => With(d =>
    {
        XWarpPointer(d, IntPtr.Zero, XDefaultRootWindow(d), 0, 0, 0, 0, x, y);
        XFlush(d);
    });

    /// <summary>XQueryPointer state mask (Button1Mask=0x100, Button3Mask=0x400, Shift=1, Lock=2, Control=4).</summary>
    public static uint PointerMask() => With(d =>
        XQueryPointer(d, XDefaultRootWindow(d), out _, out _, out _, out _, out _, out _, out uint mask) != 0 ? mask : 0u);

    /// <summary>Caps Lock via XkbGetState locked modifiers (LockMask=2).</summary>
    public static bool CapsLocked() => With(d =>
    {
        var state = new byte[32];
        if (XkbGetState(d, 0x0100 /* XkbUseCoreKbd */, state) != 0) return false;
        return (BitConverter.ToUInt16(state, 4) & 2) != 0;
    });

    /// <summary>Active XKB layout group (0 = first layout, usually EN; 1 = second, usually RU), -1 unknown.</summary>
    public static int LayoutGroup() => With(d =>
    {
        var state = new byte[32];
        return XkbGetState(d, 0x0100, state) != 0 ? -1 : (int)state[0];
    }, -1);

    public static IntPtr WindowUnderCursor() => With(d =>
        XQueryPointer(d, XDefaultRootWindow(d), out _, out var child, out _, out _, out _, out _, out _) != 0
            ? child : IntPtr.Zero);

    // ------------------------------------------------------------------ properties

    private static IntPtr Atom(IntPtr d, string name) => XInternAtom(d, name, false);

    private static byte[]? Property(IntPtr d, IntPtr window, string name, int maxItems = 4096)
    {
        if (window == IntPtr.Zero) return null;
        var atom = Atom(d, name);
        if (XGetWindowProperty(d, window, atom, 0, maxItems, false, IntPtr.Zero,
                out _, out int format, out long items, out _, out var data) != 0 || data == IntPtr.Zero)
            return null;
        try
        {
            int bytes = (int)items * (format / 8);
            if (bytes <= 0 || bytes > 1 << 20) return null;
            var buf = new byte[bytes];
            Marshal.Copy(data, buf, 0, bytes);
            return buf;
        }
        finally { XFree(data); }
    }

    private static long[] PropertyLongs(IntPtr window, string name) => With(d =>
    {
        var raw = Property(d, window, name);
        if (raw == null) return Array.Empty<long>();
        var list = new List<long>();
        for (int i = 0; i + 8 <= raw.Length; i += 8) list.Add(BitConverter.ToInt64(raw, i));
        if (list.Count == 0)
            for (int i = 0; i + 4 <= raw.Length; i += 4) list.Add(BitConverter.ToInt32(raw, i));
        return list.ToArray();
    }, Array.Empty<long>());

    private static string PropertyString(IntPtr window, string name) => With(d =>
    {
        var raw = Property(d, window, name);
        return raw == null ? "" : Encoding.UTF8.GetString(raw).TrimEnd('\0');
    }, "");

    private static string[] PropertyAtoms(IntPtr window, string name) => With(d =>
    {
        var raw = Property(d, window, name);
        if (raw == null) return Array.Empty<string>();
        var names = new List<string>();
        for (int i = 0; i + 8 <= raw.Length; i += 8)
        {
            var p = XGetAtomName(d, (IntPtr)BitConverter.ToInt64(raw, i));
            if (p == IntPtr.Zero) continue;
            names.Add(Marshal.PtrToStringAnsi(p) ?? "");
            XFree(p);
        }
        return names.ToArray();
    }, Array.Empty<string>());

    // ------------------------------------------------------------------ windows

    public static IntPtr ActiveWindow()
    {
        var v = PropertyLongs(Root, "_NET_ACTIVE_WINDOW");
        return v.Length > 0 ? (IntPtr)v[0] : IntPtr.Zero;
    }

    /// <summary>Top-level windows, bottom to top (the stacking order).</summary>
    public static List<IntPtr> ClientList()
    {
        var v = PropertyLongs(Root, "_NET_CLIENT_LIST_STACKING");
        if (v.Length == 0) v = PropertyLongs(Root, "_NET_CLIENT_LIST");
        return v.Where(x => x != 0).Select(x => (IntPtr)x).ToList();
    }

    public static int WindowPid(IntPtr window)
    {
        var v = PropertyLongs(window, "_NET_WM_PID");
        return v.Length > 0 ? (int)v[0] : 0;
    }

    public static string WindowTitle(IntPtr window)
    {
        var t = PropertyString(window, "_NET_WM_NAME");
        if (t.Length > 0) return t;
        return With(d =>
        {
            if (XFetchName(d, window, out var p) == 0 || p == IntPtr.Zero) return "";
            var s = Marshal.PtrToStringAnsi(p) ?? "";
            XFree(p);
            return s;
        }, "");
    }

    public static (string Instance, string Class) WindowClass(IntPtr window) => With(d =>
    {
        var hint = new XClassHint();
        if (XGetClassHint(d, window, ref hint) == 0) return ("", "");
        var inst = hint.ResName != IntPtr.Zero ? Marshal.PtrToStringAnsi(hint.ResName) ?? "" : "";
        var cls = hint.ResClass != IntPtr.Zero ? Marshal.PtrToStringAnsi(hint.ResClass) ?? "" : "";
        if (hint.ResName != IntPtr.Zero) XFree(hint.ResName);
        if (hint.ResClass != IntPtr.Zero) XFree(hint.ResClass);
        return (inst, cls);
    }, ("", ""));

    [StructLayout(LayoutKind.Sequential)]
    private struct XClassHint { public IntPtr ResName, ResClass; }

    [StructLayout(LayoutKind.Sequential)]
    private struct XWindowAttributes
    {
        public int X, Y, Width, Height, BorderWidth, Depth;
        public IntPtr Visual;
        public IntPtr Root;
        public int Class, BitGravity, WinGravity, BackingStore;
        public ulong BackingPlanes, BackingPixel;
        public int SaveUnder, ColormapInstalled, MapState;
        public long AllEventMasks, YourEventMask, DoNotPropagateMask;
        public int OverrideRedirect;
        public IntPtr Screen;
    }

    public static bool WindowRect(IntPtr window, out Native.RECT rect)
    {
        Native.RECT r = default;
        bool ok = With(d =>
        {
            if (XGetWindowAttributes(d, window, out var a) == 0) return false;
            if (XTranslateCoordinates(d, window, XDefaultRootWindow(d), 0, 0, out int x, out int y, out _) == 0) return false;
            r = new Native.RECT { Left = x, Top = y, Right = x + a.Width, Bottom = y + a.Height };
            return a.Width > 0 && a.Height > 0;
        });
        rect = r;
        return ok;
    }

    public static bool IsWindow(IntPtr window) =>
        window != IntPtr.Zero && With(d => XGetWindowAttributes(d, window, out _) != 0);

    public static bool IsMapped(IntPtr window) =>
        With(d => XGetWindowAttributes(d, window, out var a) != 0 && a.MapState == 2);   // IsViewable

    /// <summary>Minimised (WM_STATE IconicState), as far as the WM tells.</summary>
    public static bool IsIconic(IntPtr window)
    {
        var v = PropertyLongs(window, "WM_STATE");
        return v.Length > 0 && v[0] == 3;
    }

    public static string[] WindowState(IntPtr window) => PropertyAtoms(window, "_NET_WM_STATE");
    public static string[] WindowType(IntPtr window) => PropertyAtoms(window, "_NET_WM_WINDOW_TYPE");

    /// <summary>Parent window, Zero for the root / unknown.</summary>
    public static IntPtr Parent(IntPtr window) => With(d =>
    {
        if (XQueryTree(d, window, out var root, out var parent, out var children, out _) == 0)
            return IntPtr.Zero;
        if (children != IntPtr.Zero) XFree(children);
        return parent == root ? IntPtr.Zero : parent;
    }, IntPtr.Zero);
    public static bool IsFullscreen(IntPtr window) => WindowState(window).Contains("_NET_WM_STATE_FULLSCREEN");
    public static bool IsAbove(IntPtr window) => WindowState(window).Contains("_NET_WM_STATE_ABOVE");

    private static void ClientMessage(IntPtr window, string type, params long[] data)
    {
        With(d =>
        {
            var ev = new XClientMessageEvent
            {
                Type = 33,   // ClientMessage
                Display = d,
                Window = window,
                MessageType = Atom(d, type),
                Format = 32,
            };
            for (int i = 0; i < Math.Min(5, data.Length); i++) ev.Data[i] = (IntPtr)data[i];
            XSendEvent(d, XDefaultRootWindow(d), false, 0x180000 /* SubstructureRedirect|Notify */, ref ev);
            XFlush(d);
        });
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XClientMessageEvent
    {
        public int Type;
        public ulong Serial;
        public int SendEvent;
        public IntPtr Display;
        public IntPtr Window;
        public IntPtr MessageType;
        public int Format;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 5)] public IntPtr[] Data;
        // the XEvent union is 192 bytes on 64-bit; pad so XSendEvent reads a whole event
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 12)] public long[] Pad;
        public XClientMessageEvent() { Data = new IntPtr[5]; Pad = new long[12]; }
    }

    /// <summary>_NET_WM_STATE add/remove: ABOVE (always on top), BELOW, FULLSCREEN…</summary>
    public static void SetState(IntPtr window, string state, bool on)
    {
        long atom = With(d => (long)Atom(d, state));
        if (atom != 0) ClientMessage(window, "_NET_WM_STATE", on ? 1 : 0, atom, 0, 1, 0);
    }

    public static void Activate(IntPtr window) =>
        ClientMessage(window, "_NET_ACTIVE_WINDOW", 1, 0, 0, 0, 0);

    public static void MoveWindow(IntPtr window, int x, int y) => With(d =>
    {
        XMoveWindow(d, window, x, y);
        XFlush(d);
    });

    public static void MoveResize(IntPtr window, int x, int y, int w, int h) => With(d =>
    {
        XMoveResizeWindow(d, window, x, y, (uint)Math.Max(1, w), (uint)Math.Max(1, h));
        XFlush(d);
    });

    public static void Raise(IntPtr window) => With(d => { XRaiseWindow(d, window); XFlush(d); });

    /// <summary>Click-through: an empty input shape (XShape). False without libXext/Wayland.</summary>
    public static bool SetClickThrough(IntPtr window)
    {
        if (!Available || window == IntPtr.Zero) return false;
        return With(d =>
        {
            try
            {
                XShapeCombineRectangles(d, window, 2 /* ShapeInput */, 0, 0, IntPtr.Zero, 0, 0 /* ShapeSet */, 0);
                XFlush(d);
                return true;
            }
            catch (DllNotFoundException) { return false; }
        });
    }

    /// <summary>Clicks land again: the input shape goes back to the whole window.</summary>
    public static bool ClearClickThrough(IntPtr window)
    {
        if (!Available || window == IntPtr.Zero) return false;
        return With(d =>
        {
            try
            {
                // ShapeInput with no rectangles via ShapeSet would empty it; an
                // oversized rectangle is the whole window, whatever its size
                var rect = new[] { new XRectangle { X = 0, Y = 0, Width = 32767, Height = 32767 } };
                var pin = GCHandle.Alloc(rect, GCHandleType.Pinned);
                try { XShapeCombineRectangles(d, window, 2 /* ShapeInput */, 0, 0, pin.AddrOfPinnedObject(), 1, 0, 0); }
                finally { pin.Free(); }
                XFlush(d);
                return true;
            }
            catch (DllNotFoundException) { return false; }
        });
    }

    /// <summary>
    /// Input only inside a rounded rectangle (the edge card): clicks beside the
    /// card — even in its corners — pass through to the program underneath.
    /// </summary>
    public static bool SetInputShapeRounded(IntPtr window, int w, int h, int radius)
    {
        if (!Available || window == IntPtr.Zero || w <= 0 || h <= 0) return false;
        return With(d =>
        {
            try
            {
                int r = Math.Clamp(radius, 0, Math.Min(w, h) / 2);
                var rects = new List<XRectangle>();
                if (r == 0) rects.Add(new XRectangle { X = 0, Y = 0, Width = (ushort)w, Height = (ushort)h });
                else
                {
                    rects.Add(new XRectangle { X = 0, Y = (short)r, Width = (ushort)w, Height = (ushort)(h - 2 * r) });
                    for (int i = 0; i < r; i++)
                    {
                        double dy = r - i - 0.5;
                        int inset = (int)Math.Round(r - Math.Sqrt(Math.Max(0, r * r - dy * dy)));
                        rects.Add(new XRectangle { X = (short)inset, Y = (short)i, Width = (ushort)(w - 2 * inset), Height = 1 });
                        rects.Add(new XRectangle { X = (short)inset, Y = (short)(h - 1 - i), Width = (ushort)(w - 2 * inset), Height = 1 });
                    }
                }
                var arr = rects.ToArray();
                var pin = GCHandle.Alloc(arr, GCHandleType.Pinned);
                try { XShapeCombineRectangles(d, window, 2 /* ShapeInput */, 0, 0, pin.AddrOfPinnedObject(), arr.Length, 0, 0); }
                finally { pin.Free(); }
                XFlush(d);
                return true;
            }
            catch (DllNotFoundException) { return false; }
        });
    }

    /// <summary>Rounded bounding shape, approximated with rectangles (XShape has no round corners).</summary>
    public static bool SetRoundedShape(IntPtr window, int x, int y, int w, int h, int radius)
    {
        if (!Available || window == IntPtr.Zero || w <= 0 || h <= 0) return false;
        return With(d =>
        {
            try
            {
                int r = Math.Clamp(radius, 0, Math.Min(w, h) / 2);
                var rects = new List<XRectangle>();
                if (r == 0) rects.Add(new XRectangle { X = (short)x, Y = (short)y, Width = (ushort)w, Height = (ushort)h });
                else
                {
                    rects.Add(new XRectangle { X = (short)x, Y = (short)(y + r), Width = (ushort)w, Height = (ushort)(h - 2 * r) });
                    for (int i = 0; i < r; i++)
                    {
                        double dy = r - i - 0.5;
                        int inset = (int)Math.Round(r - Math.Sqrt(Math.Max(0, r * r - dy * dy)));
                        rects.Add(new XRectangle { X = (short)(x + inset), Y = (short)(y + i), Width = (ushort)(w - 2 * inset), Height = 1 });
                        rects.Add(new XRectangle { X = (short)(x + inset), Y = (short)(y + h - 1 - i), Width = (ushort)(w - 2 * inset), Height = 1 });
                    }
                }
                var arr = rects.ToArray();
                var pin = GCHandle.Alloc(arr, GCHandleType.Pinned);
                try { XShapeCombineRectangles(d, window, 0 /* ShapeBounding */, 0, 0, pin.AddrOfPinnedObject(), arr.Length, 0, 0); }
                finally { pin.Free(); }
                XFlush(d);
                return true;
            }
            catch (DllNotFoundException) { return false; }
        });
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XRectangle { public short X, Y; public ushort Width, Height; }

    /// <summary>KWin blur-behind region (the KDE way); other compositors ignore the property.</summary>
    public static void SetKdeBlur(IntPtr window, bool on)
    {
        With(d =>
        {
            var atom = Atom(d, "_KDE_NET_WM_BLUR_BEHIND_REGION");
            if (on)
            {
                var region = new uint[] { 0, 0, 100000, 100000 };
                XChangeProperty(d, window, atom, Atom(d, "CARDINAL"), 32, 0, region, region.Length);
            }
            else XDeleteProperty(d, window, atom);
            XFlush(d);
        });
    }

    // ------------------------------------------------------------------ keys & idle

    public static byte KeycodeForKeysym(long keysym) => With(d => XKeysymToKeycode(d, (IntPtr)keysym));

    public static bool KeyDown(long keysym) => With(d =>
    {
        byte code = XKeysymToKeycode(d, (IntPtr)keysym);
        if (code == 0) return false;
        var keys = new byte[32];
        XQueryKeymap(d, keys);
        return (keys[code / 8] & (1 << (code % 8))) != 0;
    });

    /// <summary>Fake a key by keysym (XTest). False without libXtst.</summary>
    public static bool FakeKey(long keysym, bool down)
    {
        if (!Available) return false;
        return With(d =>
        {
            try
            {
                byte code = XKeysymToKeycode(d, (IntPtr)keysym);
                if (code == 0) return false;
                XTestFakeKeyEvent(d, code, down, 0);
                XFlush(d);
                return true;
            }
            catch (DllNotFoundException) { return false; }
        });
    }

    public static bool FakeButton(uint button, bool down)
    {
        if (!Available) return false;
        return With(d =>
        {
            try { XTestFakeButtonEvent(d, button, down, 0); XFlush(d); return true; }
            catch (DllNotFoundException) { return false; }
        });
    }

    /// <summary>Milliseconds since the last input (XScreenSaver), or -1 when unknown.</summary>
    public static long IdleMs()
    {
        if (!Available) return -1;
        return With(d =>
        {
            try
            {
                var info = XScreenSaverAllocInfo();
                if (info == IntPtr.Zero) return -1L;
                try
                {
                    if (XScreenSaverQueryInfo(d, XDefaultRootWindow(d), info) == 0) return -1L;
                    // XScreenSaverInfo (64-bit): window@0, state@8, kind@12,
                    // til_or_since@16, idle@24, event_mask@32
                    return (long)Marshal.ReadIntPtr(info, 24);
                }
                finally { XFree(info); }
            }
            catch (DllNotFoundException) { return -1L; }
        }, -1L);
    }

    /// <summary>Capture a root-window rectangle as BGRA (XGetImage). Null on Wayland/failure.</summary>
    public static byte[]? CaptureRoot(int x, int y, int w, int h)
    {
        if (!Available || w <= 0 || h <= 0) return null;
        return With(d =>
        {
            var img = XGetImage(d, XDefaultRootWindow(d), x, y, (uint)w, (uint)h, ~0UL, 2 /* ZPixmap */);
            if (img == IntPtr.Zero) return null;
            try
            {
                // XImage: width, height, xoffset, format, data, byte_order, bitmap_unit,
                // bitmap_bit_order, bitmap_pad, depth, bytes_per_line, bits_per_pixel, masks…
                int bytesPerLine = Marshal.ReadInt32(img, 44);
                int bitsPerPixel = Marshal.ReadInt32(img, 48);
                var data = Marshal.ReadIntPtr(img, 16);
                if (data == IntPtr.Zero || bitsPerPixel is not (24 or 32)) return null;
                int bpp = bitsPerPixel / 8;
                var bgra = new byte[w * h * 4];
                var row = new byte[bytesPerLine];
                for (int yy = 0; yy < h; yy++)
                {
                    Marshal.Copy(data + yy * bytesPerLine, row, 0, Math.Min(bytesPerLine, w * bpp));
                    for (int xx = 0; xx < w; xx++)
                    {
                        int si = xx * bpp, di = (yy * w + xx) * 4;
                        bgra[di] = row[si]; bgra[di + 1] = row[si + 1]; bgra[di + 2] = row[si + 2]; bgra[di + 3] = 255;
                    }
                }
                return bgra;
            }
            finally { XDestroyImage(img); }
        });
    }

    // ------------------------------------------------------------------ P/Invoke

    private const string X11 = "libX11.so.6";
    [DllImport(X11)] private static extern int XInitThreads();
    [DllImport(X11)] private static extern IntPtr XOpenDisplay(string? name);
    [DllImport(X11)] private static extern XErrorHandler XSetErrorHandler(XErrorHandler handler);
    [DllImport(X11)] private static extern IntPtr XDefaultRootWindow(IntPtr d);
    [DllImport(X11)] private static extern int XDefaultScreen(IntPtr d);
    [DllImport(X11)] private static extern int XDisplayWidth(IntPtr d, int screen);
    [DllImport(X11)] private static extern int XDisplayHeight(IntPtr d, int screen);
    [DllImport(X11)] private static extern int XFlush(IntPtr d);
    [DllImport(X11)] private static extern int XFree(IntPtr p);
    [DllImport(X11)] private static extern IntPtr XInternAtom(IntPtr d, string name, bool onlyIfExists);
    [DllImport(X11)] private static extern IntPtr XGetAtomName(IntPtr d, IntPtr atom);
    [DllImport(X11)] private static extern int XGetWindowProperty(IntPtr d, IntPtr w, IntPtr property, long offset, long length,
        bool delete, IntPtr reqType, out IntPtr actualType, out int actualFormat, out long nItems, out long bytesAfter, out IntPtr data);
    [DllImport(X11)] private static extern int XQueryPointer(IntPtr d, IntPtr w, out IntPtr root, out IntPtr child,
        out int rootX, out int rootY, out int winX, out int winY, out uint mask);
    [DllImport(X11)] private static extern int XkbGetState(IntPtr d, uint deviceSpec, byte[] state);
    [DllImport(X11)] private static extern int XWarpPointer(IntPtr d, IntPtr src, IntPtr dst, int srcX, int srcY, uint srcW, uint srcH, int dstX, int dstY);
    [DllImport(X11)] private static extern int XFetchName(IntPtr d, IntPtr w, out IntPtr name);
    [DllImport(X11)] private static extern int XGetClassHint(IntPtr d, IntPtr w, ref XClassHint hint);
    [DllImport(X11)] private static extern int XGetWindowAttributes(IntPtr d, IntPtr w, out XWindowAttributes attrs);
    [DllImport(X11)] private static extern int XTranslateCoordinates(IntPtr d, IntPtr src, IntPtr dst, int srcX, int srcY, out int dstX, out int dstY, out IntPtr child);
    [DllImport(X11)] private static extern int XSendEvent(IntPtr d, IntPtr w, bool propagate, long eventMask, ref XClientMessageEvent ev);
    [DllImport(X11)] private static extern int XMoveWindow(IntPtr d, IntPtr w, int x, int y);
    [DllImport(X11)] private static extern int XMoveResizeWindow(IntPtr d, IntPtr w, int x, int y, uint width, uint height);
    [DllImport(X11)] private static extern int XRaiseWindow(IntPtr d, IntPtr w);
    [DllImport(X11)] private static extern int XQueryTree(IntPtr d, IntPtr w, out IntPtr root, out IntPtr parent, out IntPtr children, out uint count);
    [DllImport(X11)] private static extern int XChangeProperty(IntPtr d, IntPtr w, IntPtr property, IntPtr type, int format, int mode, uint[] data, int count);
    [DllImport(X11)] private static extern int XDeleteProperty(IntPtr d, IntPtr w, IntPtr property);
    [DllImport(X11)] private static extern byte XKeysymToKeycode(IntPtr d, IntPtr keysym);
    [DllImport(X11)] private static extern int XQueryKeymap(IntPtr d, byte[] keys);
    [DllImport(X11)] private static extern IntPtr XGetImage(IntPtr d, IntPtr w, int x, int y, uint width, uint height, ulong planeMask, int format);
    [DllImport(X11)] private static extern int XDestroyImage(IntPtr image);

    [DllImport("libXtst.so.6")] private static extern int XTestFakeKeyEvent(IntPtr d, byte keycode, bool isPress, ulong delay);
    [DllImport("libXtst.so.6")] private static extern int XTestFakeButtonEvent(IntPtr d, uint button, bool isPress, ulong delay);
    [DllImport("libXext.so.6")] private static extern void XShapeCombineRectangles(IntPtr d, IntPtr w, int destKind, int xOff, int yOff,
        IntPtr rectangles, int count, int op, int ordering);
    [DllImport("libXss.so.1")] private static extern IntPtr XScreenSaverAllocInfo();
    [DllImport("libXss.so.1")] private static extern int XScreenSaverQueryInfo(IntPtr d, IntPtr drawable, IntPtr info);
}

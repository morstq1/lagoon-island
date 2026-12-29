using System.Runtime.InteropServices;

namespace Lagoon.Services;

/// <summary>
/// Real global shortcuts on Linux.
/// X11: XGrabKey on the root window (with Caps/NumLock variants), key events
/// read on a dedicated display connection; a combination another program
/// already grabbed fails honestly (BadAccess) instead of pretending.
/// Wayland: org.freedesktop.portal.GlobalShortcuts through gdbus — the
/// desktop asks the user to confirm the bindings, then sends Activated.
/// Neither available: nothing is faked; <see cref="StatusText"/> says so and
/// the settings show it instead of "taken by another program".
/// </summary>
internal static class GlobalHotkeys
{
    public enum Backend { None, X11, Portal }

    static GlobalHotkeys()
    {
        // The portal probe is background now (it must not freeze the UI at startup):
        // bindings registered before it landed get bound when the truth arrives.
        Portals.Probed += () =>
        {
            bool any;
            lock (Gate) any = Bindings.Count > 0;
            if (any && Current == Backend.Portal) PortalRebindSoon();
        };
    }

    public static Backend Current =>
        !LinuxEnv.IsWayland && LinuxEnv.IsX11 ? Backend.X11
        : Portals.GlobalShortcutsAvailable ? Backend.Portal
        : Backend.None;

    /// <summary>One honest sentence for the settings (Russian source, localised by the caller).</summary>
    public static string StatusText => Current switch
    {
        Backend.X11 => "Глобальные сочетания работают через X11 (XGrabKey) — в любой программе.",
        Backend.Portal => _portalBound
            ? "Глобальные сочетания работают через портал рабочего стола (GlobalShortcuts)."
            : "Глобальные сочетания: портал рабочего стола (GlobalShortcuts) ждёт подтверждения — если система спросит, разрешите сочетания Lagoon.",
        _ => "Глобальные сочетания здесь недоступны: Wayland не даёт программам перехватывать клавиши, а портал GlobalShortcuts рабочее окружение не предлагает. Сочетания можно назначить в настройках системы на команды Lagoon.",
    };

    /// <summary>Fired with the hotkey id (see MainWindow.Hotkeys) on a background thread.</summary>
    public static event Action<int>? Pressed;

    private sealed record Binding(int Id, uint Mods, uint Vk);
    private static readonly Dictionary<int, Binding> Bindings = new();
    private static readonly object Gate = new();
    private static bool _portalBound;

    // What each id does, for the portal's confirmation dialog.
    private static readonly Dictionary<int, string> Descriptions = new()
    {
        [1] = "Показать / спрятать остров",
        [2] = "Сменить тему",
        [3] = "Скриншот области",
        [4] = "Запись экрана",
        [5] = "Командная строка клавишами",
        [6] = "Командная строка клавишами",
        [7] = "Открывать остров клавишами",
        [8] = "Перевести выделенный текст",
        [9] = "Закрепить окно поверх других",
        [10] = "Переводчик в реальном времени",
        [11] = "Экран блокировки острова",
        [12] = "Режим чтения",
        [13] = "Lagoon: панель отладки",
        [14] = "Шторка: убрать остров за край / вернуть",
    };

    /// <summary>
    /// Register one combination. False only when it is provably taken (X11 grab
    /// conflict); on Wayland the binding is the desktop's to confirm, and with
    /// no backend at all the value is kept and the status line explains.
    /// </summary>
    public static bool Register(int id, uint mods, uint vk)
    {
        lock (Gate) Bindings[id] = new Binding(id, mods & (Hotkey.Alt | Hotkey.Control | Hotkey.Shift | Hotkey.Win), vk);
        return Current switch
        {
            Backend.X11 => X11Grab(id, mods, vk),
            Backend.Portal => PortalRebindSoon(),
            _ => true,
        };
    }

    public static bool Unregister(int id)
    {
        lock (Gate) Bindings.Remove(id);
        return Current switch
        {
            Backend.X11 => X11Ungrab(id),
            Backend.Portal => PortalRebindSoon(),
            _ => true,
        };
    }

    // ------------------------------------------------------------------ X11

    private const string X11Lib = "libX11.so.6";
    private static IntPtr _display;
    private static Thread? _thread;
    private static readonly Dictionary<int, (byte Keycode, uint Mask)> Grabbed = new();
    private static int _xErrors;
    private static XErrorHandler? _errorHandler;

    private delegate int XErrorHandler(IntPtr display, IntPtr errorEvent);

    private static uint XMask(uint mods) =>
        ((mods & Hotkey.Shift) != 0 ? 1u : 0) |          // ShiftMask
        ((mods & Hotkey.Control) != 0 ? 4u : 0) |        // ControlMask
        ((mods & Hotkey.Alt) != 0 ? 8u : 0) |            // Mod1Mask
        ((mods & Hotkey.Win) != 0 ? 64u : 0);            // Mod4Mask

    private static bool EnsureDisplay()
    {
        if (_display != IntPtr.Zero) return true;
        try
        {
            XInitThreads();
            _errorHandler = (_, _) => { Interlocked.Increment(ref _xErrors); return 0; };
            XSetErrorHandler(_errorHandler);
            _display = XOpenDisplay(null);
            if (_display == IntPtr.Zero) return false;
            _thread = new Thread(EventLoop) { IsBackground = true, Name = "Lagoon hotkeys" };
            _thread.Start();
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("hotkeys x11: " + ex.Message);
            return false;
        }
    }

    private static bool X11Grab(int id, uint mods, uint vk)
    {
        lock (Gate)
        {
            if (!EnsureDisplay()) return false;
            X11UngrabLocked(id);
            long keysym = Native.VkToKeysym((int)vk);
            if (keysym == 0) return false;
            byte keycode = XKeysymToKeycode(_display, (IntPtr)keysym);
            if (keycode == 0) return false;
            uint mask = XMask(mods);
            var root = XDefaultRootWindow(_display);
            int before = Volatile.Read(ref _xErrors);
            // the same grab with Caps Lock and Num Lock (Mod2) in every state
            foreach (uint extra in new uint[] { 0, 2, 16, 2 | 16 })
                XGrabKey(_display, keycode, mask | extra, root, false, 1 /* GrabModeAsync */, 1);
            XSync(_display, false);
            if (Volatile.Read(ref _xErrors) != before)
            {
                foreach (uint extra in new uint[] { 0, 2, 16, 2 | 16 })
                    XUngrabKey(_display, keycode, mask | extra, root);
                XFlush(_display);
                Log.Write($"hotkeys: id {id} is taken by another program");
                return false;
            }
            Grabbed[id] = (keycode, mask);
            return true;
        }
    }

    private static bool X11Ungrab(int id)
    {
        lock (Gate) return X11UngrabLocked(id);
    }

    private static bool X11UngrabLocked(int id)
    {
        if (_display == IntPtr.Zero || !Grabbed.TryGetValue(id, out var g)) return true;
        var root = XDefaultRootWindow(_display);
        foreach (uint extra in new uint[] { 0, 2, 16, 2 | 16 })
            XUngrabKey(_display, g.Keycode, g.Mask | extra, root);
        XFlush(_display);
        Grabbed.Remove(id);
        return true;
    }

    private static void EventLoop()
    {
        var lastFired = new Dictionary<int, long>();
        var buffer = new byte[192];   // XEvent union
        var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            while (true)
            {
                XNextEvent(_display, pin.AddrOfPinnedObject());
                int type = BitConverter.ToInt32(buffer, 0) & 0x7F;
                if (type != 2) continue;   // KeyPress only
                // XKeyEvent: state@80 (uint), keycode@84 (uint) on 64-bit
                uint state = BitConverter.ToUInt32(buffer, 80);
                uint keycode = BitConverter.ToUInt32(buffer, 84);
                uint mask = state & (1 | 4 | 8 | 64);   // Shift, Control, Mod1, Mod4
                int? hit = null;
                lock (Gate)
                    foreach (var (id, g) in Grabbed)
                        if (g.Keycode == keycode && g.Mask == mask) { hit = id; break; }
                if (hit is not { } fired) continue;
                long now = Environment.TickCount64;
                if (lastFired.TryGetValue(fired, out var at) && now - at < 250) continue;   // autorepeat
                lastFired[fired] = now;
                try { Pressed?.Invoke(fired); }
                catch (Exception ex) { Log.Write("hotkey press: " + ex.Message); }
            }
        }
        catch (Exception ex) { Log.Write("hotkeys event loop: " + ex.Message); }
        finally { pin.Free(); }
    }

    [DllImport(X11Lib)] private static extern int XInitThreads();
    [DllImport(X11Lib)] private static extern IntPtr XOpenDisplay(string? name);
    [DllImport(X11Lib)] private static extern XErrorHandler XSetErrorHandler(XErrorHandler handler);
    [DllImport(X11Lib)] private static extern IntPtr XDefaultRootWindow(IntPtr d);
    [DllImport(X11Lib)] private static extern byte XKeysymToKeycode(IntPtr d, IntPtr keysym);
    [DllImport(X11Lib)] private static extern int XGrabKey(IntPtr d, int keycode, uint modifiers, IntPtr grabWindow,
        bool ownerEvents, int pointerMode, int keyboardMode);
    [DllImport(X11Lib)] private static extern int XUngrabKey(IntPtr d, int keycode, uint modifiers, IntPtr grabWindow);
    [DllImport(X11Lib)] private static extern int XSync(IntPtr d, bool discard);
    [DllImport(X11Lib)] private static extern int XFlush(IntPtr d);
    [DllImport(X11Lib)] private static extern int XNextEvent(IntPtr d, IntPtr eventReturn);

    // ------------------------------------------------------------------ portal (Wayland)

    private static System.Threading.Timer? _rebindTimer;
    private static string? _portalSession;

    /// <summary>The portal trigger spelling: "CTRL+ALT+i", "ALT+space".</summary>
    internal static string Trigger(uint mods, uint vk)
    {
        var parts = new List<string>();
        if ((mods & Hotkey.Control) != 0) parts.Add("CTRL");
        if ((mods & Hotkey.Alt) != 0) parts.Add("ALT");
        if ((mods & Hotkey.Shift) != 0) parts.Add("SHIFT");
        if ((mods & Hotkey.Win) != 0) parts.Add("LOGO");
        parts.Add(Hotkeys.KeyName(vk).ToLowerInvariant() switch
        {
            "space" => "space",
            "enter" => "Return",
            "backspace" => "BackSpace",
            "pageup" => "Prior",
            "pagedown" => "Next",
            "printscreen" => "Print",
            var name => name,
        });
        return string.Join("+", parts);
    }

    private static bool PortalRebindSoon()
    {
        // registrations arrive in a burst at startup / capture: bind once, shortly after
        _rebindTimer ??= new System.Threading.Timer(_ => _ = PortalBindAsync());
        _rebindTimer.Change(700, Timeout.Infinite);
        return true;
    }

    private static async Task PortalBindAsync()
    {
        try
        {
            List<Binding> bindings;
            lock (Gate) bindings = Bindings.Values.OrderBy(b => b.Id).ToList();
            if (bindings.Count == 0) return;

            string token = "lagoonhk" + Guid.NewGuid().ToString("N")[..8];
            var sessionResults = await Portals.RequestAsync(
                "org.freedesktop.portal.GlobalShortcuts.CreateSession",
                [$"{{'handle_token': <'{token}'>, 'session_handle_token': <'{token}'>}}"], token, 15000);
            var session = sessionResults == null ? null : Portals.ResultString(sessionResults, "session_handle");
            if (session == null)
            {
                Log.Write("hotkeys portal: no session (refused or unsupported)");
                return;
            }
            _portalSession = session;

            string bindToken = "lagoonhk" + Guid.NewGuid().ToString("N")[..8];
            var shortcuts = string.Join(", ", bindings.Select(b =>
                $"('lagoon-{b.Id}', {{'description': <'{Escape(L.T(Descriptions.GetValueOrDefault(b.Id, "Lagoon")))}'>, " +
                $"'preferred_trigger': <'{Trigger(b.Mods, b.Vk)}'>}})"));
            var bindResults = await Portals.RequestAsync(
                "org.freedesktop.portal.GlobalShortcuts.BindShortcuts",
                [session, $"[{shortcuts}]", "", $"{{'handle_token': <'{bindToken}'>}}"], bindToken, 60000);
            if (bindResults == null)
            {
                Log.Write("hotkeys portal: bindings refused");
                _portalBound = false;
                return;
            }
            _portalBound = true;
            Log.Write($"hotkeys portal: {bindings.Count} shortcuts bound");
            _ = PortalListenAsync(session);
        }
        catch (Exception ex) { Log.Write("hotkeys portal: " + ex.Message); }
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("'", "\\'");

    /// <summary>Listen for Activated on the bound session (one gdbus monitor for the run).</summary>
    private static async Task PortalListenAsync(string session)
    {
        var monitor = LinuxEnv.StartPiped("gdbus",
            ["monitor", "--session", "--dest", "org.freedesktop.portal.Desktop"]);
        if (monitor == null) return;
        try
        {
            string? line;
            while ((line = await monitor.StandardOutput.ReadLineAsync()) != null)
            {
                // org.freedesktop.portal.GlobalShortcuts.Activated (objectpath '…', 'lagoon-5', uint64 …, {})
                var m = System.Text.RegularExpressions.Regex.Match(line,
                    @"GlobalShortcuts\.Activated \(objectpath '(?<s>[^']*)', '(?<id>lagoon-\d+)'");
                if (!m.Success || m.Groups["s"].Value != session) continue;
                if (int.TryParse(m.Groups["id"].Value.AsSpan(7), out int id))
                {
                    try { Pressed?.Invoke(id); }
                    catch (Exception ex) { Log.Write("hotkey press: " + ex.Message); }
                }
            }
        }
        catch { /* monitor ended: bindings die with it, status stays honest */ }
        finally
        {
            try { monitor.Kill(entireProcessTree: true); } catch { /* already gone */ }
            monitor.Dispose();
        }
    }
}

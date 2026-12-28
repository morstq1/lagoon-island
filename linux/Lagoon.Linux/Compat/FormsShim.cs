// WinForms Screen/SystemInformation и Microsoft.Win32 SystemEvents на Linux.
// Экраны — Avalonia Screens главного окна (Bounds/WorkingArea в физических
// пикселях, как WinForms). Питание — /sys/class/power_supply.
// SystemEvents: DisplaySettingsChanged поднимается из Screens.Changed главного
// окна (MainWindow подписывается); PowerModeChanged/SessionSwitch/UserPreferenceChanged
// на Linux без D-Bus logind не приходят — события честно молчат, потребители
// дополнительно поллят (погода/виджеты обновляются по таймерам).
using Avalonia.Controls;

namespace System.Windows.Forms
{
    public class Screen
    {
        private readonly Avalonia.Platform.Screen _screen;
        internal Screen(Avalonia.Platform.Screen screen) => _screen = screen;

        private static Avalonia.Controls.Window? Main =>
            (Avalonia.Application.Current?.ApplicationLifetime
                as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;

        public static Screen[] AllScreens =>
            Main?.Screens?.All.Select(s => new Screen(s)).ToArray() ?? Array.Empty<Screen>();
        public static Screen? PrimaryScreen =>
            Main?.Screens?.Primary is { } p ? new Screen(p) : AllScreens.FirstOrDefault();

        public System.Drawing.Rectangle Bounds => new(
            _screen.Bounds.X, _screen.Bounds.Y, _screen.Bounds.Width, _screen.Bounds.Height);
        public System.Drawing.Rectangle WorkingArea => new(
            _screen.WorkingArea.X, _screen.WorkingArea.Y, _screen.WorkingArea.Width, _screen.WorkingArea.Height);
        public bool Primary => _screen.IsPrimary;
        public double Scaling => _screen.Scaling;
        /// <summary>Stable enough to remember which monitor the island belongs to
        /// (the display name when the compositor gives one, else its bounds).</summary>
        public string DeviceName => _screen.DisplayName ?? Bounds.ToString();

        public static Screen FromPoint(System.Drawing.Point point) =>
            AllScreens.FirstOrDefault(s => s.Bounds.Contains(point)) ?? PrimaryScreen
            ?? throw new InvalidOperationException("нет экранов");
        public static Screen FromHandle(IntPtr handle) => PrimaryScreen
            ?? throw new InvalidOperationException("нет экранов");
    }

    [Flags]
    public enum BatteryChargeStatus { High = 1, Low = 2, Critical = 4, Charging = 8, NoSystemBattery = 128, Unknown = 255 }
    public enum PowerLineStatus { Offline = 0, Online = 1, Unknown = 255 }
    public enum DialogResult { None = 0, OK = 1, Cancel = 2, Yes = 6, No = 7 }

    public class PowerStatus
    {
        private static string? Read(string name)
        {
            try
            {
                foreach (var dir in Directory.EnumerateDirectories("/sys/class/power_supply"))
                {
                    var type = File.ReadAllText(Path.Combine(dir, "type")).Trim();
                    if (type != "Battery") continue;
                    var path = Path.Combine(dir, name);
                    if (File.Exists(path)) return File.ReadAllText(path).Trim();
                }
            }
            catch { }
            return null;
        }

        public BatteryChargeStatus BatteryChargeStatus
        {
            get
            {
                var status = Read("status");
                if (status == null) return BatteryChargeStatus.NoSystemBattery;
                var result = status == "Charging" ? BatteryChargeStatus.Charging : 0;
                if (float.TryParse(Read("capacity"), out var cap))
                    result |= cap > 66 ? BatteryChargeStatus.High : cap > 33 ? 0 : BatteryChargeStatus.Low;
                return result == 0 ? BatteryChargeStatus.High : result;
            }
        }
        public float BatteryLifePercent =>
            float.TryParse(Read("capacity"), out var cap) ? cap / 100f : 255f;
        public PowerLineStatus PowerLineStatus
        {
            get
            {
                try
                {
                    foreach (var dir in Directory.EnumerateDirectories("/sys/class/power_supply"))
                    {
                        var type = File.ReadAllText(Path.Combine(dir, "type")).Trim();
                        if (type is "Mains" or "USB" or "USB_C")
                        {
                            var online = Path.Combine(dir, "online");
                            if (File.Exists(online))
                                return File.ReadAllText(online).Trim() == "1"
                                    ? PowerLineStatus.Online : PowerLineStatus.Offline;
                        }
                    }
                }
                catch { }
                return Read("status") is "Charging" or "Full" ? PowerLineStatus.Online : PowerLineStatus.Offline;
            }
        }
    }

    public static class SystemInformation
    {
        public static PowerStatus PowerStatus => new();
        public static System.Drawing.Rectangle VirtualScreen
        {
            get
            {
                var all = Screen.AllScreens;
                if (all.Length == 0) return System.Drawing.Rectangle.Empty;
                int x = all.Min(s => s.Bounds.X), y = all.Min(s => s.Bounds.Y);
                int r = all.Max(s => s.Bounds.Right), b = all.Max(s => s.Bounds.Bottom);
                return new System.Drawing.Rectangle(x, y, r - x, b - y);
            }
        }
    }
}

namespace Microsoft.Win32
{
    public enum PowerModes { Resume, StatusChange, Suspend }
    public enum SessionSwitchReason { ConsoleConnect, ConsoleDisconnect, RemoteConnect, RemoteDisconnect, SessionLogon, SessionLogoff, SessionLock, SessionUnlock, SessionRemoteControl }
    public enum UserPreferenceCategory { Accessibility, Color, Desktop, General, Icon, Keyboard, Locale, Menu, Mouse, Policy, Power, Screensaver, VisualStyle, Window }

    public class PowerModeChangedEventArgs(PowerModes mode) : EventArgs { public PowerModes Mode { get; } = mode; }
    public class SessionSwitchEventArgs(SessionSwitchReason reason) : EventArgs { public SessionSwitchReason Reason { get; } = reason; }
    public class UserPreferenceChangedEventArgs(UserPreferenceCategory category) : EventArgs { public UserPreferenceCategory Category { get; } = category; }

    public delegate void PowerModeChangedEventHandler(object sender, PowerModeChangedEventArgs e);
    public delegate void SessionSwitchEventHandler(object sender, SessionSwitchEventArgs e);
    public delegate void UserPreferenceChangedEventHandler(object sender, UserPreferenceChangedEventArgs e);

    public static class SystemEvents
    {
        public static event EventHandler? DisplaySettingsChanged;
        public static event PowerModeChangedEventHandler? PowerModeChanged;
        public static event SessionSwitchEventHandler? SessionSwitch;
        public static event UserPreferenceChangedEventHandler? UserPreferenceChanged;

        internal static void RaiseDisplaySettingsChanged() =>
            DisplaySettingsChanged?.Invoke(null, EventArgs.Empty);
        internal static void RaisePowerModeChanged(PowerModes mode) =>
            PowerModeChanged?.Invoke(null, new PowerModeChangedEventArgs(mode));
        internal static void RaiseSessionSwitch(SessionSwitchReason reason) =>
            SessionSwitch?.Invoke(null, new SessionSwitchEventArgs(reason));
        internal static void RaiseUserPreferenceChanged(UserPreferenceCategory category) =>
            UserPreferenceChanged?.Invoke(null, new UserPreferenceChangedEventArgs(category));
    }
}

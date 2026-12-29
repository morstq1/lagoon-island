using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Lagoon.Services;

public enum WallpaperFit { Center = 0, Tile = 1, Stretch = 2, Fit = 3, Fill = 4, Span = 5 }

/// <summary>Where the desktop draws a wallpaper picture on a monitor (pure maths, unit-tested).</summary>
public static class WallpaperLayout
{
    /// <summary>
    /// The rectangle the picture covers, in the same units as <paramref name="monitor"/> (Tile and Center use
    /// the picture's own size; Span uses <paramref name="virtualScreen"/> as the area to fill).
    /// </summary>
    public static Rect Place(WallpaperFit fit, Size image, Rect monitor, Rect virtualScreen)
    {
        if (image.Width <= 0 || image.Height <= 0) return monitor;
        var area = fit == WallpaperFit.Span ? virtualScreen : monitor;
        switch (fit)
        {
            case WallpaperFit.Stretch:
                return area;
            case WallpaperFit.Fit:
            {
                double s = Math.Min(area.Width / image.Width, area.Height / image.Height);
                return Centered(area, image.Width * s, image.Height * s);
            }
            case WallpaperFit.Center:
            case WallpaperFit.Tile:
                return fit == WallpaperFit.Tile ? new Rect(area.X, area.Y, image.Width, image.Height) : Centered(area, image.Width, image.Height);
            default:   // Fill, Span
            {
                double s = Math.Max(area.Width / image.Width, area.Height / image.Height);
                return Centered(area, image.Width * s, image.Height * s);
            }
        }
    }

    private static Rect Centered(Rect area, double w, double h) => new(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);

    /// <summary>
    /// The part of a monitor's (scaled-down) blurred picture behind a rectangle given in screen pixels.
    /// scale = bitmap pixels per screen pixel.
    /// </summary>
    public static Rect Crop(Rect screenPx, Rect monitorPx, double scale) =>
        new((screenPx.X - monitorPx.X) * scale, (screenPx.Y - monitorPx.Y) * scale, screenPx.Width * scale, screenPx.Height * scale);

    /// <summary>The monitor that holds the centre of r (the first one if none does).</summary>
    public static int MonitorAt(IReadOnlyList<Rect> monitors, Rect r)
    {
        var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        for (int i = 0; i < monitors.Count; i++) if (monitors[i].Contains(c)) return i;
        int best = 0; double bestD = double.MaxValue;
        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            double dx = Math.Max(0, Math.Max(m.Left - c.X, c.X - m.Right)), dy = Math.Max(0, Math.Max(m.Top - c.Y, c.Y - m.Bottom));
            if (dx * dx + dy * dy < bestD) { bestD = dx * dx + dy * dy; best = i; }
        }
        return best;
    }

    /// <summary>Relative luminance (sRGB, 0..1) as used for WCAG contrast.</summary>
    public static double Luminance(Color c)
    {
        static double Lin(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    public static double Contrast(double l1, double l2) => (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);

    /// <summary>
    /// How much black (light text) or white (dark text) must go over a background of luminance bg for the text to
    /// reach a 4.5:1 contrast — at least <paramref name="min"/>.
    /// </summary>
    public static double ScrimFor(double bg, bool lightText, double min = 0)
    {
        const double target = 4.5;
        if (lightText)
        {
            double maxBg = 1.05 / target - 0.05;                    // white text needs the background at or below this
            return Math.Clamp(bg <= maxBg ? min : Math.Max(min, 1 - maxBg / bg), 0, 0.85);
        }
        double minBg = target * (0.011 + 0.05) - 0.05;   // dark text #1C1C1E has luminance ≈ 0.011
        return Math.Clamp(bg >= minBg ? min : Math.Max(min, (minBg - bg) / (1 - bg)), 0, 0.85);
    }
}

/// <summary>
/// The desktop's picture for glass: what the desktop shows on each monitor
/// (picture + fit mode, or a plain colour), built once per change, scaled
/// down and blurred, kept in memory. Widgets show the piece behind them, so
/// nothing is blurred per frame. The picture comes from wherever the desktop
/// keeps it: GNOME gsettings picture-uri(-dark), KDE's plasma appletsrc,
/// XFCE xfconf, sway's config, ~/.fehbg, nitrogen. When a live-wallpaper
/// program draws the desktop instead (linux-wallpaperengine, Hidamari,
/// Komorebi), the still picture isn't what's on screen:
/// <see cref="LiveWallpaper"/> says so and no monitors are offered.
/// </summary>
public sealed class WallpaperService
{
    /// <summary>Blurred: the frosted middle of the glass. Clear: barely blurred, what the rim's lens bends.</summary>
    public sealed record Monitor(Rect BoundsPx, Bitmap Blurred, Bitmap Clear, double Scale);

    private const double Downscale = 1 / 3.0;
    public double BlurPx { get; set; } = 36;

    public IReadOnlyList<Monitor> Monitors { get; private set; } = [];
    public bool Available => Monitors.Count > 0;
    public bool LiveWallpaper { get; private set; }
    /// <summary>A live wallpaper is drawn, but its preview picture stands in for it (no Linux source does this yet).</summary>
    public bool FromLivePreview { get; private set; }
    public event Action? Changed;

    /// <summary>Tests: a picture used instead of the real wallpaper (on the main monitor).</summary>
    public Bitmap? Override { get; set; }

    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly List<FileSystemWatcher> _watchers = [];

    public WallpaperService()
    {
        _debounce.Tick += (_, _) => { _debounce.Stop(); Rebuild(); };
    }

    public void Start()
    {
        // asking gsettings where the wallpaper lives is external work: background,
        // or a slow D-Bus freezes the island at startup (the GNOME freeze)
        Task.Run(StartWatching);
        Rebuild();
    }

    private void StartWatching()
    {
        // watch the places desktops record the wallpaper: a change there (or a
        // slideshow swapping the file) rebuilds the glass picture
        foreach (var (dir, filter) in WatchTargets())
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                var watch = new FileSystemWatcher(dir, filter)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                };
                watch.Changed += (_, _) => Dispatcher.UIThread.Post(Soon);
                watch.Created += (_, _) => Dispatcher.UIThread.Post(Soon);
                watch.EnableRaisingEvents = true;
                _watchers.Add(watch);
            }
            catch (Exception e) { Log.Write("wallpaper watch: " + e.Message); }
        }
    }

    private static IEnumerable<(string Dir, string Filter)> WatchTargets()
    {
        var config = Path.Combine(LinuxEnv.Home, ".config");
        yield return (Path.Combine(config, "dconf"), "user");
        yield return (config, "plasma-org.kde.plasma.desktop-appletsrc");
        yield return (Path.Combine(config, "xfce4/xfconf/xfce-perchannel-xml"), "xfce4-desktop.xml");
        yield return (LinuxEnv.Home, ".fehbg");
        if (WallpaperPath() is { } path && Path.GetDirectoryName(path) is { } dir)
            yield return (dir, Path.GetFileName(path));
    }

    public void Soon() { _debounce.Stop(); _debounce.Start(); }

    /// <summary>Is a live-wallpaper program drawing the desktop right now?</summary>
    public static bool DetectLiveWallpaper()
    {
        foreach (var name in new[] { "linux-wallpaperengine", "hidamari", "komorebi", "wallpaperengine" })
        {
            var ps = Process.GetProcessesByName(name);
            bool any = ps.Length > 0;
            foreach (var p in ps) p.Dispose();
            if (any) return true;
        }
        return false;
    }

    private int _rebuilding;
    private volatile bool _rebuildAgain;

    public void Rebuild()
    {
        // gsettings probes + picture decode/blur in the background; the UI only
        // receives the finished monitors. On the UI thread this froze the pill.
        if (Interlocked.Exchange(ref _rebuilding, 1) == 1) { _rebuildAgain = true; return; }
        Task.Run(() =>
        {
            try
            {
                do
                {
                    _rebuildAgain = false;
                    var sw = Stopwatch.StartNew();
                    bool live = Override == null && DetectLiveWallpaper();
                    var list = new List<Monitor>();
                    try
                    {
                        if (Override != null)
                            list.Add(Build(PrimaryPx(), Override, WallpaperFit.Fill, Colors.Black, PrimaryPx()));
                        else if (!live)
                            list.AddRange(FromDesktop());
                    }
                    catch (Exception e) { Log.Write("wallpaper: " + e.Message); }
                    Log.Write($"wallpaper: {list.Count} monitor(s), live wallpaper={live}, built in {sw.ElapsedMilliseconds} ms");
                    Dispatcher.UIThread.Post(() =>
                    {
                        LiveWallpaper = live;
                        FromLivePreview = false;
                        Monitors = list;
                        Changed?.Invoke();
                    });
                } while (_rebuildAgain);
            }
            finally { Interlocked.Exchange(ref _rebuilding, 0); }
        });
    }

    private static Rect PrimaryPx()
    {
        var m = Services.Monitors.All().FirstOrDefault();
        return m == null ? new Rect(0, 0, 1920, 1080)
            : new Rect(m.Bounds.X, m.Bounds.Y, m.Bounds.Width, m.Bounds.Height);
    }

    private IEnumerable<Monitor> FromDesktop()
    {
        var monitors = Services.Monitors.All();
        if (monitors.Count == 0) yield break;
        var virt = monitors.Select(m => new Rect(m.Bounds.X, m.Bounds.Y, m.Bounds.Width, m.Bounds.Height))
            .Aggregate((a, b) => a.Union(b));
        var path = WallpaperPath();
        var fit = WallpaperFitMode();
        Bitmap? img = null;
        if (path != null && File.Exists(path))
        {
            try { img = new Bitmap(path); }
            catch (Exception e) { Log.Write("wallpaper picture: " + e.Message); }
        }
        var background = BackgroundColor();
        foreach (var m in monitors)
            yield return Build(new Rect(m.Bounds.X, m.Bounds.Y, m.Bounds.Width, m.Bounds.Height),
                img, fit, background, virt);
    }

    /// <summary>Where the current desktop records its wallpaper picture, or null.</summary>
    internal static string? WallpaperPath()
    {
        // GNOME (and Budgie/Cinnamon read the same keys)
        if (LinuxEnv.Has("gsettings"))
        {
            bool dark = LinuxEnv.Run("gsettings", ["get", "org.gnome.desktop.interface", "color-scheme"], 3000)
                .Out.Contains("dark", StringComparison.OrdinalIgnoreCase);
            foreach (var key in dark ? new[] { "picture-uri-dark", "picture-uri" } : new[] { "picture-uri", "picture-uri-dark" })
            {
                var r = LinuxEnv.Run("gsettings", ["get", "org.gnome.desktop.background", key], 3000);
                var uri = r.Out.Trim().Trim('\'');
                if (r.Ok && uri.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                {
                    var p = Uri.UnescapeDataString(uri[7..]);
                    if (File.Exists(p)) return p;
                }
            }
        }
        // KDE Plasma
        var plasma = Path.Combine(LinuxEnv.Home, ".config/plasma-org.kde.plasma.desktop-appletsrc");
        if (File.Exists(plasma))
        {
            try
            {
                foreach (var line in File.ReadLines(plasma))
                {
                    var t = line.Trim();
                    if (!t.StartsWith("Image=", StringComparison.Ordinal)) continue;
                    var v = t[6..].Trim();
                    if (v.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) v = Uri.UnescapeDataString(v[7..]);
                    if (File.Exists(v)) return v;
                    if (Directory.Exists(v))
                    {
                        var first = Directory.EnumerateFiles(v).FirstOrDefault(f =>
                            f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                            || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
                        if (first != null) return first;
                    }
                }
            }
            catch { /* unreadable config */ }
        }
        // XFCE
        if (LinuxEnv.Has("xfconf-query"))
        {
            var r = LinuxEnv.Run("xfconf-query",
                ["-c", "xfce4-desktop", "-p", "/backdrop/screen0/monitor0/workspace0/last-image"], 3000);
            var p = r.Out.Trim();
            if (r.Ok && File.Exists(p)) return p;
        }
        // sway / i3 style configs and feh/nitrogen state files
        foreach (var (file, marker) in new[]
                 {
                     (Path.Combine(LinuxEnv.Home, ".config/sway/config"), "output * bg "),
                     (Path.Combine(LinuxEnv.Home, ".fehbg"), "--bg-"),
                     (Path.Combine(LinuxEnv.Home, ".config/nitrogen/bg-saved.cfg"), "file="),
                 })
        {
            try
            {
                if (!File.Exists(file)) continue;
                foreach (var line in File.ReadLines(file))
                {
                    int at = line.IndexOf(marker, StringComparison.Ordinal);
                    if (at < 0) continue;
                    var rest = line[(at + marker.Length)..].Trim();
                    var candidate = rest.Split(' ', '\'', '"')[0].Replace("~", LinuxEnv.Home);
                    if (File.Exists(candidate)) return candidate;
                    var quoted = System.Text.RegularExpressions.Regex.Match(line, @"['""]([^'""]+)['""]");
                    if (quoted.Success && File.Exists(quoted.Groups[1].Value)) return quoted.Groups[1].Value;
                }
            }
            catch { /* unreadable config */ }
        }
        return null;
    }

    private static WallpaperFit WallpaperFitMode()
    {
        if (LinuxEnv.Has("gsettings"))
        {
            var r = LinuxEnv.Run("gsettings", ["get", "org.gnome.desktop.background", "picture-options"], 3000);
            if (r.Ok)
                return r.Out.Trim().Trim('\'') switch
                {
                    "none" => WallpaperFit.Center,
                    "wallpaper" => WallpaperFit.Tile,
                    "centered" => WallpaperFit.Center,
                    "scaled" => WallpaperFit.Fit,
                    "stretched" => WallpaperFit.Stretch,
                    "spanned" => WallpaperFit.Span,
                    _ => WallpaperFit.Fill,   // "zoom"
                };
        }
        return WallpaperFit.Fill;
    }

    private static Color BackgroundColor()
    {
        if (LinuxEnv.Has("gsettings"))
        {
            var r = LinuxEnv.Run("gsettings", ["get", "org.gnome.desktop.background", "primary-color"], 3000);
            if (r.Ok && Theme.Parse(r.Out.Trim().Trim('\'')) is { } c) return c;
        }
        return Colors.Black;
    }

    private Monitor Build(Rect px, Bitmap? img, WallpaperFit fit, Color background, Rect virt)
    {
        int w = Math.Max(16, (int)Math.Round(px.Width * Downscale));
        int h = Math.Max(16, (int)Math.Round(px.Height * Downscale));
        double blur = Math.Max(2, BlurPx * Downscale);
        int pad = (int)Math.Ceiling(blur * 2);
        int cw = w + 2 * pad, ch = h + 2 * pad;
        // the desktop as the desktop draws it, on a canvas a little larger than the monitor
        // (so the blur has something to pull in at the edges instead of fading to black)
        var canvas = new byte[cw * ch * 4];
        for (int i = 0; i < cw * ch; i++)
        {
            canvas[i * 4] = background.B; canvas[i * 4 + 1] = background.G;
            canvas[i * 4 + 2] = background.R; canvas[i * 4 + 3] = 255;
        }
        if (img != null)
        {
            var src = BitmapTools.ToBgra(img, out int iw, out int ih);
            var place = WallpaperLayout.Place(fit, new Size(iw, ih), px, virt);
            double sx = (double)cw / w, sy = (double)ch / h;
            Rect ToCanvas(Rect r) => new((r.X - px.X) * Downscale * sx, (r.Y - px.Y) * Downscale * sy,
                r.Width * Downscale * sx, r.Height * Downscale * sy);
            if (fit == WallpaperFit.Tile)
            {
                for (double ty = place.Y; ty < px.Bottom; ty += place.Height)
                    for (double tx = place.X; tx < px.Right; tx += place.Width)
                        DrawInto(canvas, cw, ch, src, iw, ih, ToCanvas(new Rect(tx, ty, place.Width, place.Height)));
            }
            else DrawInto(canvas, cw, ch, src, iw, ih, ToCanvas(place));
        }
        Bitmap Blurred(double radius)
        {
            var blurred = BitmapTools.BlurBgra(canvas, cw, ch, Math.Max(1, (int)Math.Round(radius)));
            var cut = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                Buffer.BlockCopy(blurred, ((y + pad) * cw + pad) * 4, cut, y * w * 4, w * 4);
            return BitmapTools.FromBgra(cut, w, h);
        }
        var clear = Blurred(Math.Max(1, 4 * Downscale));
        var final = Blurred(blur);
        return new Monitor(px, final, clear, Downscale);
    }

    /// <summary>Nearest-neighbour draw of the whole picture into a canvas rectangle (blurred right after).</summary>
    private static void DrawInto(byte[] canvas, int cw, int ch, byte[] src, int iw, int ih, Rect dest)
    {
        int x0 = Math.Max(0, (int)Math.Floor(dest.X)), y0 = Math.Max(0, (int)Math.Floor(dest.Y));
        int x1 = Math.Min(cw, (int)Math.Ceiling(dest.Right)), y1 = Math.Min(ch, (int)Math.Ceiling(dest.Bottom));
        if (dest.Width <= 0 || dest.Height <= 0) return;
        for (int y = y0; y < y1; y++)
        {
            int sy = Math.Clamp((int)((y - dest.Y) / dest.Height * ih), 0, ih - 1);
            for (int x = x0; x < x1; x++)
            {
                int sx = Math.Clamp((int)((x - dest.X) / dest.Width * iw), 0, iw - 1);
                Buffer.BlockCopy(src, (sy * iw + sx) * 4, canvas, (y * cw + x) * 4, 4);
            }
        }
    }

    /// <summary>The average colour of the blurred desktop behind a rectangle in screen pixels (null: unknown).</summary>
    public Color? AverageBehind(Rect screenPx)
    {
        if (Monitors.Count == 0) return null;
        var m = Monitors[WallpaperLayout.MonitorAt(Monitors.Select(x => x.BoundsPx).ToList(), screenPx)];
        var c = WallpaperLayout.Crop(screenPx, m.BoundsPx, m.Scale);
        int w = m.Blurred.PixelSize.Width, h = m.Blurred.PixelSize.Height;
        int x0 = Math.Clamp((int)c.X, 0, w - 1), y0 = Math.Clamp((int)c.Y, 0, h - 1);
        int x1 = Math.Clamp((int)c.Right, x0 + 1, w), y1 = Math.Clamp((int)c.Bottom, y0 + 1, h);
        long r = 0, g = 0, b = 0, n = 0;
        int step = Math.Max(1, (x1 - x0) / 24);
        int cw = x1 - x0, ch = y1 - y0, stride = cw * 4;
        var buf = System.Buffers.ArrayPool<byte>.Shared.Rent(stride * ch);
        try
        {
            var pin = System.Runtime.InteropServices.GCHandle.Alloc(buf, System.Runtime.InteropServices.GCHandleType.Pinned);
            try { m.Blurred.CopyPixels(new PixelRect(x0, y0, cw, ch), pin.AddrOfPinnedObject(), stride * ch, stride); }
            finally { pin.Free(); }
            for (int y = 0; y < ch; y += step)
                for (int x = 0; x < cw; x += step)
                {
                    int i = y * stride + x * 4;
                    b += buf[i]; g += buf[i + 1]; r += buf[i + 2]; n++;
                }
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buf); }
        return n == 0 ? null : Color.FromRgb((byte)(r / n), (byte)(g / n), (byte)(b / n));
    }
}

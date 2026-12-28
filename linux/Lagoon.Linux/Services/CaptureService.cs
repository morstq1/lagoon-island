using System.IO;
using System.Net.Http;
using System.Text.Json;
using Avalonia;
using Avalonia.Media.Imaging;
using ZXing;

namespace Lagoon.Services;

/// <summary>
/// Screen capture, OCR, QR decoding and translation. Capture: X11 directly
/// (XGetImage, fast enough for the glass); on Wayland the compositor owns the
/// screen, so grim (wlroots) / gnome-screenshot / spectacle / scrot / maim /
/// ImageMagick import are tried in that order — whichever is installed.
/// OCR is tesseract (rus+eng when its language packs are there).
/// </summary>
public static class CaptureService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static string PicturesFolder
    {
        get
        {
            var dir = Path.Combine(LinuxEnv.PicturesDir, "Lagoon");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>Whole virtual desktop (all monitors), in physical pixels.</summary>
    public static (Bitmap Image, PixelRect Bounds) CaptureDesktop()
    {
        var bounds = Monitors.VirtualScreen();
        return (CaptureRect(bounds), bounds);
    }

    /// <summary>
    /// An explicit screenshot the user asked for: on Wayland the portal goes
    /// first (the compositor's own capture, permission and all), then the
    /// grim/X11 fallbacks. Never used for the frosted glass — a portal dialog
    /// must not appear because the island opened.
    /// </summary>
    public static async Task<(Bitmap Image, PixelRect Bounds)> CaptureDesktopAsync()
    {
        var bounds = Monitors.VirtualScreen();
        if (LinuxEnv.IsWayland && Portals.ScreenshotAvailable)
        {
            var path = await Portals.ScreenshotAsync();
            if (path != null)
            {
                try
                {
                    using var shot = new Bitmap(path);
                    var px = BitmapTools.ToBgra(shot, out int w, out int h);
                    if (w == bounds.Width && h == bounds.Height)
                        return (BitmapTools.FromBgra(px, w, h), bounds);
                    // the portal shot may be one monitor or scaled: use it as the
                    // desktop picture at its own size rather than stretching it
                    return (BitmapTools.FromBgra(px, w, h), new PixelRect(bounds.X, bounds.Y, w, h));
                }
                catch (Exception ex) { Log.Write("portal screenshot: " + ex.Message); }
                finally { try { File.Delete(path); } catch { /* the portal's temp file */ } }
            }
        }
        return CaptureDesktop();
    }

    /// <summary>The monitor under the mouse.</summary>
    public static Bitmap CaptureMonitorUnderCursor()
    {
        Native.GetCursorPos(out var p);
        var mon = Monitors.All().FirstOrDefault(m => m.Bounds.Contains(new PixelPoint(p.X, p.Y)));
        return CaptureRect(mon?.Bounds ?? Monitors.VirtualScreen());
    }

    /// <summary>Full-screen shot the user asked for: portal first on Wayland, cropped to the monitor.</summary>
    public static async Task<Bitmap> CaptureMonitorUnderCursorAsync()
    {
        if (!LinuxEnv.IsWayland || !Portals.ScreenshotAvailable) return CaptureMonitorUnderCursor();
        Native.GetCursorPos(out var p);
        var mon = Monitors.All().FirstOrDefault(m => m.Bounds.Contains(new PixelPoint(p.X, p.Y)));
        var (desktop, bounds) = await CaptureDesktopAsync();
        if (mon == null || bounds.Width <= mon.Bounds.Width) return desktop;
        var cut = new PixelRect(mon.Bounds.X - bounds.X, mon.Bounds.Y - bounds.Y,
            mon.Bounds.Width, mon.Bounds.Height);
        return Crop(desktop, cut);
    }

    public static Bitmap CaptureRect(PixelRect r)
    {
        var bgra = CaptureBgra(r) ?? throw new InvalidOperationException(CaptureHint);
        return BitmapTools.FromBgra(bgra, r.Width, r.Height);
    }

    /// <summary>What to install when capture is impossible here.</summary>
    public static string CaptureHint => LinuxEnv.IsWayland
        ? L.T("Нечем снять экран: портал скриншотов не ответил, а grim (wlroots) / gnome-screenshot / spectacle не установлены.")
        : L.T("Не удалось снять экран (нет X11).");

    internal static byte[]? CaptureBgra(PixelRect r)
    {
        if (r.Width < 1 || r.Height < 1) return null;
        if (X11Native.Available)
        {
            var img = X11Native.CaptureRoot(r.X, r.Y, r.Width, r.Height);
            if (img != null) return img;
        }
        var tmp = Path.Combine(Path.GetTempPath(), "lagoon-shot-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            string geom = $"{r.X},{r.Y} {r.Width}x{r.Height}";
            var attempts = new (string Tool, string[] Args)[]
            {
                ("grim", ["-g", geom, tmp]),
                ("gnome-screenshot", ["-f", tmp]),          // whole screen; cropped below when needed
                ("spectacle", ["-b", "-n", "-f", "-o", tmp]),
                ("scrot", ["-a", $"{r.X},{r.Y},{r.Width},{r.Height}", tmp]),
                ("maim", ["-g", $"{r.Width}x{r.Height}+{r.X}+{r.Y}", tmp]),
                ("import", ["-window", "root", "-crop", $"{r.Width}x{r.Height}+{r.X}+{r.Y}", tmp]),
            };
            foreach (var (tool, args) in attempts)
            {
                if (!LinuxEnv.Has(tool)) continue;
                var res = LinuxEnv.Run(tool, args, 15000);
                if (!res.Ok || !File.Exists(tmp)) continue;
                using var bmp = new Bitmap(tmp);
                var px = BitmapTools.ToBgra(bmp, out int w, out int h);
                if (w == r.Width && h == r.Height) return px;
                // a whole-screen shot: cut the asked rectangle out of it
                if (w >= r.X + r.Width && h >= r.Y + r.Height && r.X >= 0 && r.Y >= 0)
                {
                    var cut = new byte[r.Width * r.Height * 4];
                    for (int y = 0; y < r.Height; y++)
                        Buffer.BlockCopy(px, ((r.Y + y) * w + r.X) * 4, cut, y * r.Width * 4, r.Width * 4);
                    return cut;
                }
                return BitmapTools.ShrinkBgra(px, w, h, r.Width, r.Height);
            }
            return null;
        }
        catch (Exception e) { Log.Write("capture: " + e.Message); return null; }
        finally { try { File.Delete(tmp); } catch { /* temp */ } }
    }

    /// <summary>Like CaptureSmall, but from a picture of the desktop taken earlier (whose top-left is at screen point at).</summary>
    public static byte[]? CropSmall(Bitmap plate, PixelPoint at, PixelRect r, int w, int h, byte[]? buffer)
    {
        if (w < 1 || h < 1 || r.Width < 1 || r.Height < 1) return null;
        var px = BitmapTools.ToBgra(plate, out int pw, out int ph);
        int x0 = Math.Clamp(r.X - at.X, 0, Math.Max(0, pw - 1));
        int y0 = Math.Clamp(r.Y - at.Y, 0, Math.Max(0, ph - 1));
        int cw = Math.Min(r.Width, pw - x0), ch = Math.Min(r.Height, ph - y0);
        if (cw < 1 || ch < 1) return null;
        var cut = new byte[cw * ch * 4];
        for (int y = 0; y < ch; y++)
            Buffer.BlockCopy(px, ((y0 + y) * pw + x0) * 4, cut, y * cw * 4, cw * 4);
        return BitmapTools.ShrinkBgra(cut, cw, ch, w, h, buffer);
    }

    private static readonly object SmallLock = new();

    /// <summary>
    /// A screen area shrunk to (w, h) pixels, as BGRA bytes (reuses one buffer). For the frosted glass:
    /// it's blurred anyway, so a quarter of the resolution looks the same and costs a fraction.
    /// Note: unlike Windows StretchBlt this picture includes the island itself; the glass
    /// falls back to the wallpaper blur where that would feed back (MagCapture is a stub on Linux).
    /// </summary>
    public static byte[]? CaptureSmall(PixelRect r, int w, int h, byte[]? buffer)
    {
        if (w < 1 || h < 1 || r.Width < 1 || r.Height < 1) return null;
        lock (SmallLock)
        {
            var px = CaptureBgra(r);
            return px == null ? null : BitmapTools.ShrinkBgra(px, r.Width, r.Height, w, h, buffer);
        }
    }

    /// <summary>Crop to a real Bitmap (Avalonia's CroppedBitmap is only an IImage).</summary>
    public static Bitmap Crop(Bitmap src, PixelRect rect)
    {
        var r = rect.Intersect(new PixelRect(src.PixelSize));
        if (r.Width <= 0 || r.Height <= 0) return src;
        var bgra = BitmapTools.ToBgra(src, out _, out _);
        int stride = src.PixelSize.Width * 4;
        var outPx = new byte[r.Width * r.Height * 4];
        for (int y = 0; y < r.Height; y++)
            Array.Copy(bgra, (r.Y + y) * stride + r.X * 4, outPx, y * r.Width * 4, r.Width * 4);
        return BitmapTools.FromBgra(outPx, r.Width, r.Height);
    }

    public static string SavePng(Bitmap bmp, string? path = null)
    {
        path ??= Path.Combine(PicturesFolder, L.T("Скриншот") + DateTime.Now.ToString(" yyyy-MM-dd HH-mm-ss") + ".png");
        bmp.Save(path);
        return path;
    }

    /// <summary>The file selected in the file manager.</summary>
    public static void Reveal(string path) => LinuxEnv.Reveal(path);

    // ------------------------------------------------------------------ OCR

    public static async Task<string> RecognizeTextAsync(Bitmap bmp)
    {
        if (!LinuxEnv.Has("tesseract"))
            throw new InvalidOperationException(LinuxEnv.Hint("tesseract", "tesseract-ocr tesseract-ocr-rus"));
        var tmp = Path.Combine(Path.GetTempPath(), "lagoon-ocr-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            // small crops are recognised much better when upscaled
            Bitmap input = bmp;
            if (bmp.PixelSize.Height < 300)
            {
                double k = Math.Min(3, 300.0 / bmp.PixelSize.Height);
                var px = BitmapTools.ToBgra(bmp, out int w, out int h);
                int nw = (int)(w * k), nh = (int)(h * k);
                var big = new byte[nw * nh * 4];
                for (int y = 0; y < nh; y++)
                    for (int x = 0; x < nw; x++)
                        Buffer.BlockCopy(px, ((int)(y / k) * w + (int)(x / k)) * 4, big, (y * nw + x) * 4, 4);
                input = BitmapTools.FromBgra(big, nw, nh);
            }
            input.Save(tmp);
            var langs = LinuxEnv.Run("tesseract", ["--list-langs"], 5000).Out;
            string lang = langs.Contains("rus") && langs.Contains("eng") ? "rus+eng"
                : langs.Contains("rus") ? "rus" : "eng";
            var r = await LinuxEnv.RunAsync("tesseract", [tmp, "stdout", "-l", lang], 60000);
            if (!r.Ok) throw new InvalidOperationException(L.T("tesseract не смог распознать текст: ") + r.Err.Trim());
            return r.Out.Trim();
        }
        finally { try { File.Delete(tmp); } catch { /* temp */ } }
    }

    // ------------------------------------------------------------------- QR

    public static string? DecodeQr(Bitmap bmp)
    {
        var bgra = BitmapTools.ToBgra(bmp, out int w, out int h);
        var source = new RGBLuminanceSource(bgra, w, h, RGBLuminanceSource.BitmapFormat.BGRA32);
        var reader = new BarcodeReaderGeneric
        {
            AutoRotate = true,
            Options = { TryHarder = true, TryInverted = true },
        };
        return reader.Decode(source)?.Text;
    }

    // ------------------------------------------------------------ translate

    /// <summary>Google Translate public endpoint (no key). Only called when the user presses "Перевести".</summary>
    public static async Task<string> TranslateAsync(string text, string to)
        => (await TranslateDetailedAsync(text, to)).Text;

    /// <summary>
    /// Translate with Google's public endpoint. If the text is already in the target language
    /// (a Russian text "to Russian"), it goes the other way - to English, or to Russian when the target is English.
    /// </summary>
    public static async Task<(string Text, string From, string To)> TranslateDetailedAsync(string text, string to)
    {
        var (result, from) = await TranslateOnceAsync(text, to);
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase) || result.Trim() == text.Trim())
        {
            // already in the target language: go to English, or to Russian/the UI language when the target is English
            var other = !to.Equals("en", StringComparison.OrdinalIgnoreCase) ? "en" : Loc.Lang != "en" ? Loc.Lang : "ru";
            (result, from) = await TranslateOnceAsync(text, other);
            return (result, from, other);
        }
        return (result, from, to);
    }

    /// <summary>Translate a known pair (the selection translator: RU ↔ EN, direction by the text itself).</summary>
    public static async Task<string> TranslatePairAsync(string text, string from, string to) =>
        (await TranslateOnceAsync(text, to, from)).Text;

    private static async Task<(string Text, string From)> TranslateOnceAsync(string text, string to, string from = "auto")
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["q"] = text });
        var url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl={Uri.EscapeDataString(from)}&tl={Uri.EscapeDataString(to)}&dt=t";
        using var resp = await Http.PostAsync(url, content);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var sb = new System.Text.StringBuilder();
        foreach (var part in doc.RootElement[0].EnumerateArray())
            if (part.ValueKind == JsonValueKind.Array && part[0].ValueKind == JsonValueKind.String)
                sb.Append(part[0].GetString());
        var detected = doc.RootElement.GetArrayLength() > 2 && doc.RootElement[2].ValueKind == JsonValueKind.String
            ? doc.RootElement[2].GetString() ?? "" : "";
        return (sb.ToString(), detected);
    }

    // ----------------------------------------------------------- clean text

    public static string CleanText(string s)
    {
        s = s.Replace(' ', ' ')
             .Replace("​", "").Replace("‌", "").Replace("‍", "").Replace("﻿", "")
             .Replace("\r\n", "\n").Replace('\r', '\n')
             .Replace('“', '"').Replace('”', '"').Replace('„', '"').Replace('«', '"').Replace('»', '"')
             .Replace('‘', '\'').Replace('’', '\'')
             .Replace('\t', ' ');
        var lines = s.Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l, " {2,}", " ").Trim());
        var joined = string.Join(Environment.NewLine, lines);
        return System.Text.RegularExpressions.Regex.Replace(joined, @"(\r?\n){3,}", Environment.NewLine + Environment.NewLine).Trim();
    }
}

/// <summary>Monitors from xrandr (X11) / wlr-randr (Wayland), primary first.</summary>
internal static class Monitors
{
    public sealed record Monitor(string Name, PixelRect Bounds, bool Primary);

    private static List<Monitor>? _cache;
    private static DateTime _cacheAt;

    public static List<Monitor> All()
    {
        if (_cache != null && DateTime.UtcNow - _cacheAt < TimeSpan.FromSeconds(5)) return _cache;
        var list = FromXrandr();
        if (list.Count == 0) list = FromWlrRandr();
        if (list.Count == 0)
        {
            var (w, h) = X11Native.ScreenSize;
            if (w > 0) list.Add(new Monitor("", new PixelRect(0, 0, w, h), true));
        }
        _cache = list.OrderByDescending(m => m.Primary).ToList();
        _cacheAt = DateTime.UtcNow;
        return _cache;
    }

    public static PixelRect VirtualScreen()
    {
        var all = All();
        if (all.Count == 0) return new PixelRect(0, 0, 1920, 1080);
        int x = all.Min(m => m.Bounds.X), y = all.Min(m => m.Bounds.Y);
        int r = all.Max(m => m.Bounds.Right), b = all.Max(m => m.Bounds.Bottom);
        return new PixelRect(x, y, r - x, b - y);
    }

    private static List<Monitor> FromXrandr()
    {
        var list = new List<Monitor>();
        if (!LinuxEnv.Has("xrandr")) return list;
        var r = LinuxEnv.Run("xrandr", ["--query"], 4000);
        if (!r.Ok) return list;
        foreach (var line in r.Out.Split('\n'))
        {
            // "DP-1 connected primary 2560x1440+0+0 (normal ...) 597mm x 336mm"
            var m = System.Text.RegularExpressions.Regex.Match(line,
                @"^(\S+) connected( primary)? (\d+)x(\d+)\+(-?\d+)\+(-?\d+)");
            if (!m.Success) continue;
            list.Add(new Monitor(m.Groups[1].Value,
                new PixelRect(int.Parse(m.Groups[5].Value), int.Parse(m.Groups[6].Value),
                    int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value)),
                m.Groups[2].Success));
        }
        return list;
    }

    private static List<Monitor> FromWlrRandr()
    {
        var list = new List<Monitor>();
        if (!LinuxEnv.Has("wlr-randr")) return list;
        var r = LinuxEnv.Run("wlr-randr", [], 4000);
        if (!r.Ok) return list;
        string name = "";
        int w = 0, h = 0, x = 0, y = 0;
        bool haveMode = false;
        void Flush()
        {
            if (name.Length > 0 && haveMode) list.Add(new Monitor(name, new PixelRect(x, y, w, h), list.Count == 0));
            name = ""; haveMode = false; x = y = 0;
        }
        foreach (var line in r.Out.Split('\n'))
        {
            if (line.Length > 0 && !char.IsWhiteSpace(line[0]))
            {
                Flush();
                name = line.Split(' ')[0];
                continue;
            }
            var mode = System.Text.RegularExpressions.Regex.Match(line, @"(\d+)x(\d+) px.*\(current\)");
            if (mode.Success) { w = int.Parse(mode.Groups[1].Value); h = int.Parse(mode.Groups[2].Value); haveMode = true; }
            var pos = System.Text.RegularExpressions.Regex.Match(line, @"Position: (-?\d+),(-?\d+)");
            if (pos.Success) { x = int.Parse(pos.Groups[1].Value); y = int.Parse(pos.Groups[2].Value); }
        }
        Flush();
        return list;
    }
}

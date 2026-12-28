using System.Globalization;
using System.IO;
using Avalonia;

namespace Lagoon.Services;

/// <summary>
/// Where the photo widget's pictures come from and how they are framed. The file lists and dates are read in the
/// background; pictures are decoded at the widget's size only (never whole 24-megapixel originals in memory).
/// </summary>
public static class PhotoLibrary
{
    public static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".heic"];

    public static bool IsPicture(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>The pictures in a folder (and its subfolders, if asked), at most <paramref name="limit"/>.</summary>
    public static List<string> Scan(string folder, bool subfolders, int limit = 3000)
    {
        var found = new List<string>();
        if (!Directory.Exists(folder)) return found;
        var opts = new EnumerationOptions { RecurseSubdirectories = subfolders, MaxRecursionDepth = 6, IgnoreInaccessible = true };
        foreach (var f in Directory.EnumerateFiles(folder, "*", opts))
        {
            if (IsPicture(f)) found.Add(f);
            if (found.Count >= limit) break;
        }
        found.Sort(StringComparer.OrdinalIgnoreCase);
        return found;
    }

    /// <summary>The order to show them in: as they are, or shuffled (the same shuffle for the same seed).</summary>
    public static List<string> Order(IReadOnlyList<string> files, bool shuffle, int seed)
    {
        var list = files.ToList();
        if (!shuffle) return list;
        var rnd = new Random(seed);
        for (int i = list.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); }
        return list;
    }

    /// <summary>EXIF "2019:06:14 18:03:22" (DateTimeOriginal) to a date; null when it isn't one.</summary>
    public static DateTime? ParseExifDate(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim().TrimEnd('\0');
        foreach (var f in new[] { "yyyy:MM:dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss", "yyyy:MM:dd", "yyyy-MM-ddTHH:mm:ss" })
            if (DateTime.TryParseExact(s, f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year > 1900) return d;
        return null;
    }

    /// <summary>When a photo was taken: EXIF first (read without decoding the picture), else the file's date.</summary>
    public static DateTime TakenOn(string path, out bool fromExif)
    {
        fromExif = false;
        try
        {
            if (ReadExifDate(path) is { } d) { fromExif = true; return d; }
        }
        catch (Exception e) { Log.Write($"photos: date of {Path.GetFileName(path)}: {e.Message}"); }
        try { return File.GetLastWriteTime(path); } catch { return DateTime.MinValue; }
    }

    /// <summary>
    /// Minimal JPEG EXIF reader: APP1 "Exif\0\0", TIFF IFD0 → ExifIFD,
    /// DateTimeOriginal (36867), DateTimeDigitized (36868), DateTime (306).
    /// </summary>
    internal static DateTime? ReadExifDate(string path)
    {
        using var fs = File.OpenRead(path);
        var buf = new byte[Math.Min(fs.Length, 256 * 1024)];
        int read = fs.Read(buf, 0, buf.Length);
        if (read < 4 || buf[0] != 0xFF || buf[1] != 0xD8) return null;   // not JPEG
        int pos = 2;
        while (pos + 4 <= read)
        {
            if (buf[pos] != 0xFF) return null;
            byte marker = buf[pos + 1];
            int len = (buf[pos + 2] << 8) | buf[pos + 3];
            if (len < 2 || pos + 2 + len > read + 2) return null;
            if (marker == 0xE1 && len > 8
                && buf[pos + 4] == 'E' && buf[pos + 5] == 'x' && buf[pos + 6] == 'i' && buf[pos + 7] == 'f')
                return ParseTiff(buf, pos + 4 + 6, Math.Min(read, pos + 2 + len));
            if (marker == 0xDA) break;   // start of scan: metadata is over
            pos += 2 + len;
        }
        return null;
    }

    private static DateTime? ParseTiff(byte[] buf, int tiff, int end)
    {
        if (tiff + 8 > end) return null;
        bool le = buf[tiff] == 'I' && buf[tiff + 1] == 'I';
        if (!le && !(buf[tiff] == 'M' && buf[tiff + 1] == 'M')) return null;
        ushort U16(int at) => le ? (ushort)(buf[at] | buf[at + 1] << 8) : (ushort)(buf[at] << 8 | buf[at + 1]);
        uint U32(int at) => le
            ? (uint)(buf[at] | buf[at + 1] << 8 | buf[at + 2] << 16 | buf[at + 3] << 24)
            : (uint)(buf[at] << 24 | buf[at + 1] << 16 | buf[at + 2] << 8 | buf[at + 3]);
        if (U16(tiff + 2) != 42) return null;

        string? TagValue(int ifd, ushort tag)
        {
            if (ifd < 0 || tiff + ifd + 2 > end) return null;
            int count = U16(tiff + ifd);
            for (int i = 0; i < count; i++)
            {
                int e = tiff + ifd + 2 + i * 12;
                if (e + 12 > end) return null;
                if (U16(e) != tag) continue;
                ushort type = U16(e + 2);
                uint n = U32(e + 4);
                if (type == 2)   // ASCII
                {
                    int at = n <= 4 ? e + 8 : tiff + (int)U32(e + 8);
                    if (at < 0 || at + n > end) return null;
                    return System.Text.Encoding.ASCII.GetString(buf, at, (int)n);
                }
                if (type is 3 or 4) return U32(e + 8).ToString();   // SHORT/LONG (the ExifIFD pointer)
                return null;
            }
            return null;
        }

        int ifd0 = (int)U32(tiff + 4);
        int exifIfd = int.TryParse(TagValue(ifd0, 34665), out var p) ? p : -1;
        foreach (var (ifd, tag) in new[] { (exifIfd, (ushort)36867), (exifIfd, (ushort)36868), (ifd0, (ushort)306) })
        {
            if (ifd < 0) continue;
            if (ParseExifDate(TagValue(ifd, tag)) is { } d) return d;
        }
        return null;
    }

    /// <summary>"This day": photos taken on today's day and month in earlier years, newest year first.</summary>
    public static List<string> ThisDay(IEnumerable<(string Path, DateTime Taken)> photos, DateTime today) =>
        photos.Where(p => p.Taken.Month == today.Month && p.Taken.Day == today.Day && p.Taken.Year < today.Year)
              .OrderByDescending(p => p.Taken).Select(p => p.Path).ToList();

    /// <summary>"3 года назад", "год назад" — for the "this day" caption.</summary>
    public static string YearsAgo(DateTime taken, DateTime today)
    {
        int y = today.Year - taken.Year;
        if (y <= 1) return L.T("год назад");
        if (y % 10 == 1 && y % 100 != 11) return L.F("{0} год назад", y);
        if (y % 10 is >= 2 and <= 4 && y % 100 is < 12 or > 14) return L.F("{0} года назад", y);
        return L.F("{0} лет назад", y);
    }

    /// <summary>
    /// The part of the picture to show (relative to the picture, 0..1) so that it fills a view of this shape with the
    /// focus point as close to the middle as the picture allows — nothing important is cut when the widget changes size.
    /// </summary>
    public static Rect Crop(double imageW, double imageH, double viewW, double viewH, double fx, double fy)
    {
        if (imageW <= 0 || imageH <= 0 || viewW <= 0 || viewH <= 0) return new Rect(0, 0, 1, 1);
        double imageAspect = imageW / imageH, viewAspect = viewW / viewH;
        double w = 1, h = 1;
        if (imageAspect > viewAspect) w = viewAspect / imageAspect; else h = imageAspect / viewAspect;
        double x = Math.Clamp(Math.Clamp(fx, 0, 1) - w / 2, 0, 1 - w), y = Math.Clamp(Math.Clamp(fy, 0, 1) - h / 2, 0, 1 - h);
        return new Rect(x, y, w, h);
    }

    /// <summary>The middle of the faces found (relative 0..1), weighted by their size; null when there are none.</summary>
    public static Point? FacesCenter(IReadOnlyList<Rect> faces, double imageW, double imageH)
    {
        if (faces.Count == 0 || imageW <= 0 || imageH <= 0) return null;
        double sx = 0, sy = 0, sw = 0;
        foreach (var f in faces)
        {
            double a = f.Width * f.Height;
            sx += (f.X + f.Width / 2) * a; sy += (f.Y + f.Height / 2) * a; sw += a;
        }
        // a face sits in the upper part of the subject: aim a little below it, so heads aren't cut at the chin
        return new Point(Math.Clamp(sx / sw / imageW, 0, 1), Math.Clamp(sy / sw / imageH + 0.06, 0, 1));
    }

    /// <summary>
    /// The faces' centre in a picture. Windows had a built-in face detector;
    /// Linux has none a client can rely on (OpenCV would be a heavy extra
    /// dependency), so this honestly returns null and the crop centres.
    /// </summary>
    public static Task<Point?> DetectFacesAsync(string path) => Task.FromResult<Point?>(null);
}

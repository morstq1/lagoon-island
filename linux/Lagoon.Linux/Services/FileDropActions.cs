using System.IO;
using System.IO.Compression;
using Avalonia.Media.Imaging;

namespace Lagoon.Services;

/// <summary>What you can do with files dropped on the island.</summary>
public static class FileDropActions
{
    private static readonly string[] ImageExt = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".ico"];

    public static bool IsImage(string path) => ImageExt.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Puts the files on the clipboard - paste them into Telegram, a chat, a folder…</summary>
    public static void CopyFiles(IEnumerable<string> files) => ClipboardService.SetFiles(files.ToList());

    /// <summary>All the bytes the paths hold (folders counted through).</summary>
    public static long SizeOf(IEnumerable<string> paths) => paths.Sum(p =>
        Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length)
        : File.Exists(p) ? new FileInfo(p).Length : 0);

    /// <summary>Zips the paths next to the first one. Progress (0…1) comes by the bytes read, a megabyte at a time.</summary>
    public static string Zip(IReadOnlyList<string> paths, IProgress<double>? progress = null)
    {
        long total = Math.Max(1, SizeOf(paths)), done = 0;
        var buffer = new byte[1 << 20];
        void Add(ZipArchive archive, string file, string entryName)
        {
            var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
            entry.LastWriteTime = File.GetLastWriteTime(file);
            using var src = File.OpenRead(file);
            using var dst = entry.Open();
            int n;
            while ((n = src.Read(buffer, 0, buffer.Length)) > 0)
            {
                dst.Write(buffer, 0, n);
                done += n;
                progress?.Report((double)done / total);
            }
        }
        var dir = Path.GetDirectoryName(paths[0])!;
        var name = paths.Count == 1 ? Path.GetFileNameWithoutExtension(paths[0]) : L.T("Архив") + DateTime.Now.ToString(" yyyy-MM-dd HH-mm");
        var zip = Unique(Path.Combine(dir, name + ".zip"));
        using var archive = ZipFile.Open(zip, ZipArchiveMode.Create);
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                var root = Path.GetDirectoryName(p.TrimEnd('/', '\\'))!;
                foreach (var f in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories))
                    Add(archive, f, Path.GetRelativePath(root, f));
            }
            else Add(archive, p, Path.GetFileName(p));
        }
        progress?.Report(1);
        return zip;
    }

    /// <summary>Converts / shrinks an image. maxSide 0 = keep size. PNG is native;
    /// jpg/bmp go through ImageMagick or ffmpeg when installed.</summary>
    public static string ConvertImage(string path, string format, int quality = 90, int maxSide = 0)
    {
        var suffix = maxSide > 0 ? L.T(" (сжато)") : "";
        var output = Unique(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + suffix + "." + format));
        if (format == "png")
        {
            using var src = new Bitmap(path);
            Bitmap img = src;
            if (maxSide > 0 && Math.Max(src.PixelSize.Width, src.PixelSize.Height) > maxSide)
            {
                double k = (double)maxSide / Math.Max(src.PixelSize.Width, src.PixelSize.Height);
                var px = BitmapTools.ToBgra(src, out int w, out int h);
                int nw = Math.Max(1, (int)(w * k)), nh = Math.Max(1, (int)(h * k));
                img = BitmapTools.FromBgra(BitmapTools.ShrinkBgra(px, w, h, nw, nh), nw, nh);
            }
            img.Save(output);
            return output;
        }
        var resize = maxSide > 0 ? $"{maxSide}x{maxSide}>" : null;
        if (LinuxEnv.FirstOf("magick", "convert") is { } magick)
        {
            var args = new List<string> { path };
            if (resize != null) { args.Add("-resize"); args.Add(resize); }
            if (format is "jpg" or "jpeg") { args.Add("-quality"); args.Add(quality.ToString()); }
            args.Add(output);
            var r = LinuxEnv.Run(magick, args, 60000);
            if (r.Ok && File.Exists(output)) return output;
            throw new InvalidOperationException(L.F("{0} не смог конвертировать: {1}", magick, r.Err.Trim()));
        }
        if (LinuxEnv.Has("ffmpeg"))
        {
            var args = new List<string> { "-y", "-i", path };
            if (maxSide > 0) { args.Add("-vf"); args.Add($"scale='min({maxSide},iw)':-2"); }
            if (format is "jpg" or "jpeg") { args.Add("-q:v"); args.Add(Math.Clamp(31 - quality * 30 / 100, 2, 31).ToString()); }
            args.Add(output);
            var r = LinuxEnv.Run("ffmpeg", args, 60000);
            if (r.Ok && File.Exists(output)) return output;
            throw new InvalidOperationException(L.F("ffmpeg не смог конвертировать: {0}", r.Err.Trim()));
        }
        throw new InvalidOperationException(
            L.T("Для конвертации в ") + format + L.T(" поставьте ImageMagick или ffmpeg (PNG работает без них)."));
    }

    private static string Unique(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!;
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (int i = 2; ; i++)
        {
            var p = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(p)) return p;
        }
    }

    /// <summary>
    /// Linux has no system share sheet: the files go on the clipboard (paste
    /// them into the chat/mail/folder) and a notification says so, honestly.
    /// </summary>
    public static void Share(IntPtr hwnd, IReadOnlyList<string> files)
    {
        CopyFiles(files);
        LinuxEnv.Notify("Lagoon", L.T("Файлы скопированы — вставьте их, куда нужно (Ctrl+V)."));
        Log.Write("share: no share sheet on Linux, files copied to the clipboard");
    }
}

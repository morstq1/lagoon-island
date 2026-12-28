using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// The file converter. Pictures convert natively (png) or via ImageMagick/ffmpeg (jpg/bmp).
/// Audio (mp3/wav/ogg) goes through ffmpeg: the system one when present, else a static build
/// fetched once and verified against its published checksum. PDF gives its text (extracted
/// from the content streams); scanned PDFs honestly yield nothing.
/// </summary>
public static class FileConvert
{
    public enum Kind { Image, Audio, Pdf, Unknown }

    public static Kind KindOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".tif" or ".tiff" or ".webp" or ".heic" => Kind.Image,
        ".mp3" or ".wav" or ".ogg" or ".m4a" or ".flac" => Kind.Audio,
        ".pdf" => Kind.Pdf,
        _ => Kind.Unknown,
    };

    /// <summary>Target formats offered for a file (pure, unit-tested).</summary>
    public static string[] TargetsFor(string path) => KindOf(path) switch
    {
        Kind.Image => ["png", "jpg", "bmp"],
        Kind.Audio => ["mp3", "wav", "ogg"],
        Kind.Pdf => ["txt"],
        _ => [],
    };

    public static string OutputPath(string input, string format)
    {
        var dir = Path.Combine(LinuxEnv.DownloadsDir, "Lagoon");
        Directory.CreateDirectory(dir);
        var name = Path.GetFileNameWithoutExtension(input) + "." + format;
        var path = Path.Combine(dir, name);
        for (int i = 2; File.Exists(path); i++)
            path = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(input)} ({i}).{format}");
        return path;
    }

    /// <summary>Convert one file; returns the result path. Throws with a readable reason.</summary>
    public static async Task<string> ConvertAsync(string input, string format,
        IProgress<string>? status = null, CancellationToken cancel = default)
    {
        var output = OutputPath(input, format);
        switch (KindOf(input))
        {
            case Kind.Image:
                status?.Report(L.T("Конвертирую картинку…"));
                await Task.Run(() =>
                {
                    var made = FileDropActions.ConvertImage(input, format);
                    File.Move(made, output, overwrite: true);
                }, cancel);
                return output;
            case Kind.Pdf:
                status?.Report(L.T("Достаю текст из PDF…"));
                var text = await Task.Run(() => PdfText(File.ReadAllBytes(input)), cancel);
                if (text.Trim().Length == 0)
                    throw new InvalidOperationException(
                        L.T("В этом PDF нет текстового слоя (похоже на скан) — текст достать не получилось."));
                await File.WriteAllTextAsync(output, text, Encoding.UTF8, cancel);
                return output;
            case Kind.Audio:
                await Ffmpeg.EnsureAsync(status, cancel);
                status?.Report(L.T("Конвертирую аудио…"));
                await Ffmpeg.ConvertAudioAsync(input, output, cancel);
                return output;
            default:
                throw new InvalidOperationException(L.T("Этот формат остров пока не конвертирует."));
        }
    }

    // ------------------------------------------------------------------ PDF text

    /// <summary>
    /// Text from a PDF's content streams: FlateDecode streams are inflated, Tj/TJ strings collected.
    /// Good enough for ordinary text PDFs; scanned PDFs honestly yield nothing.
    /// </summary>
    public static string PdfText(byte[] pdf)
    {
        var sb = new StringBuilder();
        var latin = Encoding.Latin1.GetString(pdf);
        foreach (Match m in Regex.Matches(latin, @"stream\r?\n"))
        {
            int start = m.Index + m.Length;
            int end = latin.IndexOf("endstream", start, StringComparison.Ordinal);
            if (end < 0) continue;
            var raw = pdf.AsSpan(start, end - start).ToArray();
            string content;
            try
            {
                using var input = new MemoryStream(raw);
                using var zlib = new ZLibStream(input, CompressionMode.Decompress);
                using var reader = new StreamReader(zlib, Encoding.Latin1);
                content = reader.ReadToEnd();
            }
            catch { continue; }   // not a flate stream (a picture, a font…): skip
            if (!content.Contains("BT")) continue;
            foreach (Match t in Regex.Matches(content, @"\((?:\\.|[^\\()])*\)\s*(?:Tj|'|"")|\[(?:[^\]])*\]\s*TJ"))
            {
                foreach (Match s in Regex.Matches(t.Value, @"\((?:\\.|[^\\()])*\)"))
                    sb.Append(UnescapePdf(s.Value[1..^1]));
                sb.Append(' ');
            }
            sb.AppendLine();
        }
        return Regex.Replace(sb.ToString(), @"[ \t]{2,}", " ").Trim();
    }

    private static string UnescapePdf(string s)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 >= s.Length) { sb.Append(s[i]); continue; }
            char c = s[++i];
            sb.Append(c switch
            {
                'n' => '\n', 'r' => '\r', 't' => '\t', '(' => '(', ')' => ')', '\\' => '\\',
                >= '0' and <= '7' => Octal(s, ref i),
                _ => c,
            });
        }
        return sb.ToString();
    }

    private static char Octal(string s, ref int i)
    {
        int v = s[i] - '0';
        for (int k = 0; k < 2 && i + 1 < s.Length && s[i + 1] is >= '0' and <= '7'; k++)
            v = v * 8 + (s[++i] - '0');
        return (char)v;
    }
}

/// <summary>
/// ffmpeg for audio conversion: the system ffmpeg when present; otherwise a
/// static build (johnvansickle.com) downloaded once and verified against its
/// published MD5 before it runs. Extraction needs the system tar+xz; without
/// them the error says to install ffmpeg from the distro instead.
/// </summary>
public static class Ffmpeg
{
    private const string TarUrl = "https://johnvansickle.com/ffmpeg/releases/ffmpeg-release-amd64-static.tar.xz";
    private const string Md5Url = TarUrl + ".md5";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    private static string DownloadedPath => Path.Combine(LinuxEnv.ToolsDir, "ffmpeg");

    public static string ToolPath => LinuxEnv.Which("ffmpeg") ?? DownloadedPath;

    public static bool Installed => LinuxEnv.Has("ffmpeg") || File.Exists(DownloadedPath);

    /// <summary>The hash from a checksum file's text (pure, unit-tested).</summary>
    public static string? ExpectedHash(string text)
    {
        var m = Regex.Match(text, @"[0-9a-fA-F]{64}");
        return m.Success ? m.Value.ToLowerInvariant() : null;
    }

    internal static string? ExpectedMd5(string text)
    {
        var m = Regex.Match(text, @"\b[0-9a-fA-F]{32}\b");
        return m.Success ? m.Value.ToLowerInvariant() : null;
    }

    public static async Task EnsureAsync(IProgress<string>? status = null, CancellationToken cancel = default)
    {
        if (Installed) return;
        if (!LinuxEnv.Has("tar"))
            throw new InvalidOperationException(LinuxEnv.Hint("ffmpeg", "ffmpeg"));
        status?.Report(L.T("Скачиваю ffmpeg (один раз, ~30 МБ)…"));
        Directory.CreateDirectory(LinuxEnv.ToolsDir);
        var expected = ExpectedMd5(await Http.GetStringAsync(Md5Url, cancel))
            ?? throw new InvalidOperationException("no ffmpeg checksum published");
        var tmpTar = DownloadedPath + ".tar.xz.part";
        await using (var src = await Http.GetStreamAsync(TarUrl, cancel))
        await using (var dst = File.Create(tmpTar))
            await src.CopyToAsync(dst, cancel);
        string actual;
        await using (var fs = File.OpenRead(tmpTar))
            actual = Convert.ToHexString(await MD5.HashDataAsync(fs, cancel)).ToLowerInvariant();
        if (actual != expected)
        {
            File.Delete(tmpTar);
            throw new InvalidOperationException("ffmpeg checksum mismatch");
        }
        var staging = Path.Combine(LinuxEnv.ToolsDir, "ffmpeg-extract");
        Directory.CreateDirectory(staging);
        var untar = LinuxEnv.Run("tar", ["-xJf", tmpTar, "-C", staging, "--wildcards", "*/ffmpeg"], 120000);
        File.Delete(tmpTar);
        var found = Directory.EnumerateFiles(staging, "ffmpeg", SearchOption.AllDirectories).FirstOrDefault();
        if (untar.Code != 0 || found == null)
            throw new InvalidOperationException(LinuxEnv.Hint("ffmpeg", "ffmpeg"));
        File.Move(found, DownloadedPath, overwrite: true);
        try { Directory.Delete(staging, recursive: true); } catch { /* leftovers fine */ }
        LinuxEnv.Chmod(DownloadedPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
    }

    public static async Task ConvertAudioAsync(string input, string output, CancellationToken cancel = default)
    {
        var psi = new ProcessStartInfo(ToolPath)
        {
            UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true,
        };
        foreach (var a in new[] { "-y", "-i", input, "-vn", output }) psi.ArgumentList.Add(a);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg did not start");
        var err = await process.StandardError.ReadToEndAsync(cancel);
        await process.WaitForExitAsync(cancel);
        if (process.ExitCode != 0 || !File.Exists(output))
        {
            Log.Write("ffmpeg: " + err.Split('\n').LastOrDefault(l => l.Trim().Length > 0));
            throw new InvalidOperationException(L.T("ffmpeg не смог перекодировать этот файл."));
        }
    }
}

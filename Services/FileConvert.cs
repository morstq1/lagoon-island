using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// The file converter. Pictures convert with Windows' own codecs (png/jpg/bmp out; webp/heic in when
/// Windows can read them — there is no webp encoder in Windows, and we say so). Audio (mp3/wav/ogg)
/// goes through ffmpeg, fetched once on first use from the official gyan.dev build and verified
/// against its published SHA-256 before it runs — the same pattern as yt-dlp, nothing heavy ships
/// in the repo. PDF gives its text (extracted from the content streams); PDF page pictures would
/// need a renderer Windows does not ship, so that is honestly not offered.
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
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads", "Lagoon");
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
/// ffmpeg for audio conversion: the official gyan.dev essentials build, downloaded once on first
/// use and verified against the SHA-256 gyan.dev publishes next to it before it ever runs.
/// </summary>
public static class Ffmpeg
{
    private const string ZipUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";
    private const string HashUrl = ZipUrl + ".sha256";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    public static string ToolPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Lagoon", "tools", "ffmpeg.exe");

    public static bool Installed => File.Exists(ToolPath);

    /// <summary>The hash from a .sha256 file's text (pure, unit-tested).</summary>
    public static string? ExpectedHash(string text)
    {
        var m = Regex.Match(text, @"[0-9a-fA-F]{64}");
        return m.Success ? m.Value.ToLowerInvariant() : null;
    }

    public static async Task EnsureAsync(IProgress<string>? status = null, CancellationToken cancel = default)
    {
        if (Installed) return;
        status?.Report(L.T("Скачиваю ffmpeg (один раз, ~30 МБ)…"));
        Directory.CreateDirectory(Path.GetDirectoryName(ToolPath)!);
        var expected = ExpectedHash(await Http.GetStringAsync(HashUrl, cancel))
            ?? throw new InvalidOperationException("no ffmpeg hash published");
        var tmpZip = ToolPath + ".zip.part";
        await using (var src = await Http.GetStreamAsync(ZipUrl, cancel))
        await using (var dst = File.Create(tmpZip))
            await src.CopyToAsync(dst, cancel);
        string actual;
        await using (var fs = File.OpenRead(tmpZip))
            actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, cancel)).ToLowerInvariant();
        if (actual != expected)
        {
            File.Delete(tmpZip);
            throw new InvalidOperationException("ffmpeg hash mismatch");
        }
        using (var zip = ZipFile.OpenRead(tmpZip))
        {
            var entry = zip.Entries.FirstOrDefault(e =>
                e.FullName.EndsWith("bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("ffmpeg.exe not in the archive");
            entry.ExtractToFile(ToolPath, overwrite: true);
        }
        File.Delete(tmpZip);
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

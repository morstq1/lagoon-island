// WPF Clipboard (синхронный) на Linux: через wl-copy/wl-paste (Wayland) или
// xclip/xsel (X11). Если утилит нет — честно пустой буфер, остров не падает.
using System.Diagnostics;
using Avalonia.Media.Imaging;

namespace System.Windows;

public static class Clipboard
{
    private static bool Wayland =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));

    private static (string File, string[] Args)? Tool(bool write, bool image = false)
    {
        if (Wayland)
            return write
                ? ("wl-copy", image ? ["--type", "image/png"] : [])
                : ("wl-paste", image ? ["--type", "image/png"] : ["--no-newline"]);
        // xclip надёжнее держит selection; xsel — запасной
        return write
            ? ("xclip", image ? ["-selection", "clipboard", "-t", "image/png"] : ["-selection", "clipboard"])
            : ("xclip", image ? ["-selection", "clipboard", "-t", "image/png", "-o"] : ["-selection", "clipboard", "-o"]);
    }

    private static byte[]? Run(bool write, byte[]? input, bool image = false)
    {
        var tool = Tool(write, image);
        if (tool == null) return null;
        try
        {
            var psi = new ProcessStartInfo(tool.Value.File)
            {
                RedirectStandardInput = write,
                RedirectStandardOutput = !write,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var a in tool.Value.Args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p == null) return null;
            if (write)
            {
                // xclip/wl-copy форкаются и держат selection сами; не ждём их вечно
                if (input != null) p.StandardInput.BaseStream.Write(input, 0, input.Length);
                p.StandardInput.Close();
                p.WaitForExit(1500);
                return [];
            }
            using var ms = new MemoryStream();
            p.StandardOutput.BaseStream.CopyTo(ms);
            if (!p.WaitForExit(3000)) { try { p.Kill(); } catch { } return null; }
            return p.ExitCode == 0 ? ms.ToArray() : null;
        }
        catch { return null; }
    }

    public static void SetText(string text) =>
        Run(true, System.Text.Encoding.UTF8.GetBytes(text ?? ""));

    public static string GetText()
    {
        var bytes = Run(false, null);
        return bytes == null ? "" : System.Text.Encoding.UTF8.GetString(bytes);
    }

    public static bool ContainsText() => GetText().Length > 0;

    public static void Clear() => SetText("");

    public static void SetImage(Bitmap image)
    {
        using var ms = new MemoryStream();
        image.Save(ms);
        Run(true, ms.ToArray(), image: true);
    }

    public static Bitmap? GetImage()
    {
        var bytes = Run(false, null, image: true);
        if (bytes == null || bytes.Length == 0) return null;
        try { return new Bitmap(new MemoryStream(bytes)); }
        catch { return null; }
    }

    /// <summary>Windows-форматы приватности буфера на Linux не существуют.</summary>
    public static bool ContainsData(string format) => false;
    public static object? GetData(string format) => null;

    public static bool ContainsFileDropList() => GetFileDropList().Count > 0;

    public static System.Collections.Specialized.StringCollection GetFileDropList()
    {
        var result = new System.Collections.Specialized.StringCollection();
        // text/uri-list через xclip/wl-paste
        byte[]? bytes = null;
        try
        {
            var tool = Wayland ? ("wl-paste", new[] { "--type", "text/uri-list" })
                               : ("xclip", new[] { "-selection", "clipboard", "-t", "text/uri-list", "-o" });
            var psi = new ProcessStartInfo(tool.Item1)
            { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var a in tool.Item2) psi.ArgumentList.Add(a);
            using var proc = Process.Start(psi);
            if (proc != null)
            {
                using var ms = new MemoryStream();
                proc.StandardOutput.BaseStream.CopyTo(ms);
                if (proc.WaitForExit(3000) && proc.ExitCode == 0) bytes = ms.ToArray();
            }
        }
        catch { }
        if (bytes == null) return result;
        foreach (var line in System.Text.Encoding.UTF8.GetString(bytes).Split('\n'))
        {
            var uri = line.Trim();
            if (uri.StartsWith("file://", StringComparison.OrdinalIgnoreCase)
                && Uri.TryCreate(uri, UriKind.Absolute, out var parsed))
                result.Add(parsed.LocalPath);
        }
        return result;
    }

    public static bool ContainsImage()
    {
        var bytes = Run(false, null, image: true);
        return bytes is { Length: > 8 };
    }
}

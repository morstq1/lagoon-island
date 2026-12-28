using System.IO;
using Avalonia.Media.Imaging;

namespace Lagoon.Services;

/// <summary>
/// Clipboard for text, pictures and files. On Wayland through wl-copy/wl-paste
/// (wl-clipboard), on X11 through xclip (xsel for text). The desktop owns the
/// clipboard, so without one of those tools the honest answer is "install
/// wl-clipboard / xclip" — see <see cref="Hint"/>. Avalonia's own clipboard
/// only reliably carries text, which is why the tools do the rest.
/// </summary>
public static class ClipboardService
{
    public static bool Available => LinuxEnv.IsWayland
        ? LinuxEnv.Has("wl-copy") && LinuxEnv.Has("wl-paste")
        : LinuxEnv.Has("xclip") || LinuxEnv.Has("xsel");

    public static string? Hint => Available ? null
        : LinuxEnv.IsWayland ? LinuxEnv.Hint("wl-copy/wl-paste", "wl-clipboard")
        : LinuxEnv.Hint("xclip", "xclip");

    // ------------------------------------------------------------------ text

    public static string? GetText()
    {
        if (LinuxEnv.IsWayland && LinuxEnv.Has("wl-paste"))
        {
            var r = LinuxEnv.Run("wl-paste", ["--no-newline"], 3000);
            return r.Ok ? r.Out : null;
        }
        if (LinuxEnv.Has("xclip"))
        {
            var r = LinuxEnv.Run("xclip", ["-selection", "clipboard", "-o"], 3000);
            return r.Ok ? r.Out : null;
        }
        if (LinuxEnv.Has("xsel"))
        {
            var r = LinuxEnv.Run("xsel", ["--clipboard", "--output"], 3000);
            return r.Ok ? r.Out : null;
        }
        return null;
    }

    public static bool SetText(string text) => SetBytes(System.Text.Encoding.UTF8.GetBytes(text), "text/plain;charset=utf-8");

    // ------------------------------------------------------------------ files (text/uri-list)

    /// <summary>Put files on the clipboard so a file manager pastes them (copy semantics).</summary>
    public static bool SetFiles(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return false;
        var uris = string.Join("\r\n", paths.Select(p => new Uri(Path.GetFullPath(p)).AbsoluteUri)) + "\r\n";
        // x-special/gnome-copied-files wants a "copy" line first; uri-list is the portable one
        return SetBytes(System.Text.Encoding.UTF8.GetBytes(uris), "text/uri-list");
    }

    public static List<string> GetFiles()
    {
        var raw = GetBytes("text/uri-list");
        return raw == null ? [] : ParseUriList(System.Text.Encoding.UTF8.GetString(raw));
    }

    /// <summary>text/uri-list → local paths (comments and non-file URIs dropped).</summary>
    public static List<string> ParseUriList(string text)
    {
        var list = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            var t = line.Trim().TrimEnd('\r');
            if (t.Length == 0 || t.StartsWith('#')) continue;
            if (Uri.TryCreate(t, UriKind.Absolute, out var uri) && uri.IsFile) list.Add(uri.LocalPath);
        }
        return list;
    }

    // ------------------------------------------------------------------ pictures

    public static bool SetImage(Bitmap image)
    {
        try
        {
            using var ms = new MemoryStream();
            image.Save(ms);
            return SetBytes(ms.ToArray(), "image/png");
        }
        catch (Exception e) { Log.Write("clipboard image: " + e.Message); return false; }
    }

    public static Bitmap? GetImage()
    {
        var raw = GetBytes("image/png") ?? GetBytes("image/jpeg") ?? GetBytes("image/bmp");
        if (raw == null || raw.Length == 0) return null;
        try { return new Bitmap(new MemoryStream(raw)); }
        catch { return null; }
    }

    // ------------------------------------------------------------------ plumbing

    private static bool SetBytes(byte[] bytes, string mime)
    {
        // wl-copy/xclip fork and stay as the selection owner; feed them and let go
        if (LinuxEnv.IsWayland && LinuxEnv.Has("wl-copy"))
            return Feed("wl-copy", ["--type", mime], bytes);
        if (LinuxEnv.Has("xclip"))
            return Feed("xclip", ["-selection", "clipboard", "-t", mime, "-i"], bytes);
        if (mime.StartsWith("text/plain") && LinuxEnv.Has("xsel"))
            return Feed("xsel", ["--clipboard", "--input"], bytes);
        return false;
    }

    private static bool Feed(string tool, string[] args, byte[] bytes)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(LinuxEnv.Which(tool)!)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            var p = System.Diagnostics.Process.Start(psi);
            if (p == null) return false;
            p.StandardInput.BaseStream.Write(bytes);
            p.StandardInput.Close();
            return true;   // the tool now owns the selection in the background
        }
        catch (Exception e) { Log.Write("clipboard: " + e.Message); return false; }
    }

    private static byte[]? GetBytes(string mime)
    {
        try
        {
            System.Diagnostics.ProcessStartInfo psi;
            if (LinuxEnv.IsWayland && LinuxEnv.Has("wl-paste"))
            {
                psi = new(LinuxEnv.Which("wl-paste")!) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                psi.ArgumentList.Add("--type"); psi.ArgumentList.Add(mime);
            }
            else if (LinuxEnv.Has("xclip"))
            {
                psi = new(LinuxEnv.Which("xclip")!) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                foreach (var a in new[] { "-selection", "clipboard", "-t", mime, "-o" }) psi.ArgumentList.Add(a);
            }
            else return null;
            using var p = System.Diagnostics.Process.Start(psi);
            if (p == null) return null;
            using var ms = new MemoryStream();
            var copy = p.StandardOutput.BaseStream.CopyToAsync(ms);
            if (!p.WaitForExit(3000)) { try { p.Kill(); } catch { /* gone */ } return null; }
            copy.GetAwaiter().GetResult();
            return p.ExitCode == 0 && ms.Length > 0 ? ms.ToArray() : null;
        }
        catch { return null; }
    }
}

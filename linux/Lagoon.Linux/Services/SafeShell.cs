using System.Diagnostics;

namespace Lagoon.Services;

/// <summary>
/// Opening links safely. Text from a QR code, a screenshot or a web page is untrusted:
/// handing it straight to the shell could start a program or a custom protocol handler.
/// Only plain web addresses (http / https) are ever opened.
/// </summary>
public static class SafeShell
{
    public static bool IsWebUrl(string? text, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(text) || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u)) return false;
        if (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp) return false;
        uri = u;
        return true;
    }

    public static bool IsWebUrl(string? text) => IsWebUrl(text, out _);

    /// <summary>Open a web page in the default browser. Anything that is not http(s) is ignored.</summary>
    public static bool OpenUrl(string? text)
    {
        if (!IsWebUrl(text, out var uri)) return false;
        try
        {
            Process.Start(new ProcessStartInfo(uri!.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// The user's own shell command (Settings → command, command bar "&gt; …"): run it with
    /// /bin/sh -c, detached, from the home folder. This is the user's text typed by the user,
    /// never untrusted input — that is what OpenUrl above is for.
    /// </summary>
    public static void RunShell(string cmd)
    {
        var psi = new ProcessStartInfo("/bin/sh") { UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(cmd);
        Process.Start(psi);
    }

    /// <summary>The same command in a terminal window that stays open (the old "cmd /k").</summary>
    public static void RunInTerminal(string cmd)
    {
        string stay = cmd + "; echo; echo '[Lagoon] готово — Enter закроет окно'; read _";
        foreach (var term in new[] { "x-terminal-emulator", "gnome-terminal", "konsole", "xfce4-terminal",
                                     "alacritty", "kitty", "wezterm", "foot", "tilix", "pantheon-terminal" })
        {
            var exe = LinuxEnv.Which(term);
            if (exe == null) continue;
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
            if (term is "gnome-terminal" or "pantheon-terminal") psi.ArgumentList.Add("--");
            else if (term != "kitty" && term != "foot") psi.ArgumentList.Add("-e");
            psi.ArgumentList.Add("/bin/sh");
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add(stay);
            Process.Start(psi);
            return;
        }
        RunShell(cmd);   // no terminal installed: still run it, just without a window
    }

    /// <summary>True when the address is on one of these sites (or their subdomains) over https.</summary>
    public static bool IsOnHost(string? url, IEnumerable<string> hosts) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps &&
        hosts.Any(h => u.Host.Equals(h, StringComparison.OrdinalIgnoreCase) ||
                       u.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
}

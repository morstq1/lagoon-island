namespace Lagoon.Services;

/// <summary>
/// The desktop keyring (org.freedesktop.secrets — GNOME Keyring, KWallet)
/// through secret-tool, for the one thing Lagoon must keep between runs: the
/// seal key that encrypts API keys in settings.json. When no keyring answers,
/// Settings falls back to the AES-256-GCM file key (0600) and says so.
/// The key value itself is never logged.
/// </summary>
internal static class SecretService
{
    private static bool? _available;

    public static bool Available
    {
        get
        {
            if (_available is { } hit) return hit;
            bool ok = false;
            if (LinuxEnv.Has("secret-tool") && LinuxEnv.Has("gdbus")
                && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")))
            {
                var r = LinuxEnv.Run("gdbus",
                    ["introspect", "--session", "--dest", "org.freedesktop.secrets",
                     "--object-path", "/org/freedesktop/secrets"], 4000);
                ok = r.Ok && r.Out.Contains("org.freedesktop.Secret.Service", StringComparison.Ordinal);
            }
            _available = ok;
            return ok;
        }
    }

    private static readonly string[] LookupArgs = ["lookup", "application", "lagoon", "purpose", "seal-key"];

    /// <summary>The stored seal key (base64), or null when the keyring has none / does not answer.</summary>
    public static string? GetSealKey()
    {
        if (!Available) return null;
        var r = LinuxEnv.Run("secret-tool", LookupArgs, 6000);
        var value = r.Ok ? r.Out.Trim() : "";
        return value.Length > 0 ? value : null;
    }

    /// <summary>Store the seal key and read it back to prove it landed. False = keep the file fallback.</summary>
    public static bool StoreSealKey(string base64Key)
    {
        if (!Available) return false;
        var r = LinuxEnv.Run("secret-tool",
            ["store", "--label=Lagoon", "application", "lagoon", "purpose", "seal-key"],
            10000, input: base64Key);
        if (!r.Ok)
        {
            Log.Write("secret service: store failed");
            return false;
        }
        return GetSealKey() == base64Key;
    }
}

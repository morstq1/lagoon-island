namespace Lagoon.Services;

/// <summary>The standard Wi-Fi QR payload phones understand: WIFI:T:WPA;S:name;P:pass;;</summary>
public static class WifiQr
{
    public static string Escape(string value)
    {
        var sb = new System.Text.StringBuilder(value.Length);
        foreach (char c in value)
        {
            if (c is '\\' or ';' or ',' or ':' or '"') sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <param name="security">WPA, WEP or nopass.</param>
    public static string Payload(string ssid, string password, string security)
    {
        if (security == "nopass" || password.Length == 0)
            return $"WIFI:T:nopass;S:{Escape(ssid)};;";
        return $"WIFI:T:{security};S:{Escape(ssid)};P:{Escape(password)};;";
    }
}

using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace Lagoon.Services;

/// <summary>
/// Leak check via Have I Been Pwned Pwned Passwords, k-anonymity style: only the first 5 hex
/// characters of the password's SHA-1 hash are sent; the password itself and the rest of the
/// hash never leave this computer. Passwords are never logged.
/// </summary>
public static class PwnedPasswords
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Split a password into the 5-char prefix that may be sent and the suffix that stays.</summary>
    public static (string Prefix, string Suffix) Split(string password)
    {
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
        return (hash[..5], hash[5..]);
    }

    /// <summary>How many times the suffix appears in a range response (pure, unit-tested).</summary>
    public static int CountIn(string rangeResponse, string suffix)
    {
        foreach (var line in rangeResponse.Split('\n'))
        {
            var parts = line.Trim().Split(':');
            if (parts.Length == 2 && parts[0].Equals(suffix, StringComparison.OrdinalIgnoreCase)
                && int.TryParse(parts[1], out var n))
                return n;
        }
        return 0;
    }

    /// <summary>Times this password was seen in known leaks (0 = not found). Throws offline.</summary>
    public static async Task<int> CheckAsync(string password, CancellationToken cancel = default)
    {
        var (prefix, suffix) = Split(password);
        using var req = new HttpRequestMessage(HttpMethod.Get,
            "https://api.pwnedpasswords.com/range/" + prefix);
        req.Headers.UserAgent.ParseAdd("Lagoon");
        req.Headers.Add("Add-Padding", "true");
        using var resp = await Http.SendAsync(req, cancel);
        resp.EnsureSuccessStatusCode();
        return CountIn(await resp.Content.ReadAsStringAsync(cancel), suffix);
    }
}

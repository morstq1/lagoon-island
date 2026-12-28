using System.Security.Cryptography;
using System.Text;

namespace Lagoon.Services;

/// <summary>
/// The island lock-screen code, stored only as a salted PBKDF2 hash.
/// This is a light lock against casual eyes, not Windows security:
/// Ctrl+Alt+Del and Win+L remain Windows' own, untouched.
/// </summary>
public static class LockCode
{
    public static string Hash(string code)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(code, salt, 60_000, HashAlgorithmName.SHA256, 32);
        return Convert.ToBase64String(salt) + "." + Convert.ToBase64String(hash);
    }

    public static bool Verify(string code, string stored)
    {
        var parts = stored.Split('.');
        if (parts.Length != 2) return false;
        try
        {
            byte[] salt = Convert.FromBase64String(parts[0]);
            byte[] expected = Convert.FromBase64String(parts[1]);
            byte[] actual = Rfc2898DeriveBytes.Pbkdf2(code, salt, 60_000, HashAlgorithmName.SHA256, 32);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch { return false; }
    }

    /// <summary>A recovery code shown once when the code is set, e.g. "LAGOON-7K2P-9QX4".</summary>
    public static string NewRecoveryCode()
    {
        const string alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        string Part() => new(Enumerable.Range(0, 4)
            .Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]).ToArray());
        return $"LAGOON-{Part()}-{Part()}";
    }

    /// <summary>Wrong tries slow down: after 3 misses a pause grows 5s, 15s, 30s, 60s…</summary>
    public static TimeSpan PauseAfter(int misses) => misses switch
    {
        < 3 => TimeSpan.Zero,
        3 => TimeSpan.FromSeconds(5),
        4 => TimeSpan.FromSeconds(15),
        5 => TimeSpan.FromSeconds(30),
        _ => TimeSpan.FromSeconds(60),
    };
}

using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Lagoon.Services;

/// <summary>One saved login. Lives in memory only while the vault is unlocked.</summary>
public sealed class VaultEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public string Login { get; set; } = "";
    public string Password { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTime Updated { get; set; } = DateTime.Now;
}

/// <summary>Cryptographic password generator (RandomNumberGenerator, no modulo bias).</summary>
public static class PasswordGenerator
{
    public const string Lower = "abcdefghjkmnpqrstuvwxyz";          // no l, i, o — they read badly
    public const string Upper = "ABCDEFGHJKMNPQRSTUVWXYZ";          // no I, O
    public const string Digits = "23456789";                        // no 0, 1
    public const string Symbols = "!@#$%^&*()-_=+[]{}<>?";

    public static string Generate(int length = 20, bool lower = true, bool upper = true,
                                  bool digits = true, bool symbols = true)
    {
        var sets = new List<string>();
        if (lower) sets.Add(Lower);
        if (upper) sets.Add(Upper);
        if (digits) sets.Add(Digits);
        if (symbols) sets.Add(Symbols);
        if (sets.Count == 0) sets.Add(Lower);
        length = Math.Clamp(length, Math.Max(4, sets.Count), 128);

        var all = string.Concat(sets);
        var chars = new char[length];
        // one guaranteed character from every chosen set, the rest from the union
        for (int i = 0; i < sets.Count; i++) chars[i] = Pick(sets[i]);
        for (int i = sets.Count; i < length; i++) chars[i] = Pick(all);
        // Fisher–Yates with the crypto RNG so the guaranteed ones are not up front
        for (int i = length - 1; i > 0; i--)
        {
            int j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string(chars);
    }

    private static char Pick(string set) => set[RandomNumberGenerator.GetInt32(set.Length)];
}

/// <summary>
/// The password vault: a single encrypted file in %APPDATA%\Lagoon\vault.json.
/// Local only — nothing here touches the network, settings or logs.
///
/// Cryptography: the master password goes through PBKDF2-HMAC-SHA256
/// (600 000 iterations, random 16-byte salt) into a 256-bit key; the entries
/// JSON is encrypted with AES-256-GCM (fresh random 12-byte nonce on every
/// save, the KDF parameters bound as associated data so they cannot be
/// swapped). A wrong master password fails the GCM tag check and the file is
/// left untouched. There is no recovery: without the master password the
/// vault is unreadable, by design.
/// </summary>
public sealed class PasswordVault
{
    public const int Iterations = 600_000;
    private const int MaxIterations = 2_000_000;
    private const long MaxVaultBytes = 32 * 1024 * 1024;
    private const int SaltBytes = 16, NonceBytes = 12, KeyBytes = 32, TagBytes = 16;

    private readonly string _path;
    private byte[]? _key;
    private byte[]? _salt;
    private int _iterations = Iterations;

    public List<VaultEntry> Entries { get; private set; } = [];
    public bool IsUnlocked => _key != null;
    public bool Exists => File.Exists(_path);

    public PasswordVault(string? path = null) => _path = path ?? Path.Combine(LinuxEnv.ConfigDir, "vault.json");

    private sealed class VaultFile
    {
        public int V { get; set; } = 1;
        public string Kdf { get; set; } = "PBKDF2-SHA256";
        public int Iterations { get; set; }
        public string Salt { get; set; } = "";
        public string Nonce { get; set; } = "";
        public string Cipher { get; set; } = "";   // ciphertext with the 16-byte GCM tag appended
    }

    private static byte[] DeriveKey(string masterPassword, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(masterPassword), salt, iterations,
                                  HashAlgorithmName.SHA256, KeyBytes);

    private static byte[] Aad(byte[] salt, int iterations) =>
        Encoding.UTF8.GetBytes($"LagoonVault/1|PBKDF2-SHA256|{iterations}|{Convert.ToBase64String(salt)}");

    /// <summary>Create a fresh empty vault. Refuses to overwrite an existing one.</summary>
    public bool Create(string masterPassword)
    {
        if (Exists || masterPassword.Length == 0) return false;
        _salt = RandomNumberGenerator.GetBytes(SaltBytes);
        _iterations = Iterations;
        _key = DeriveKey(masterPassword, _salt, _iterations);
        Entries = [];
        Save();
        return true;
    }

    /// <summary>Unlock with the master password. False = wrong password (or no vault); the file is not touched.</summary>
    public bool Unlock(string masterPassword)
    {
        var bytes = ReadVault(_path);
        return bytes != null && UnlockBytes(bytes, masterPassword);
    }

    // an imported/corrupted vault must not hang or OOM the island: read at
    // most MaxVaultBytes, exactly the bytes that will be validated
    private static byte[]? ReadVault(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length is <= 0 or > MaxVaultBytes) return null;
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return stream.ReadByte() == -1 ? bytes : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private bool UnlockBytes(byte[] bytes, string masterPassword)
    {
        VaultFile file;
        try { file = JsonSerializer.Deserialize<VaultFile>(bytes) ?? new VaultFile(); }
        catch (JsonException) { return false; }
        if (file.V != 1 || file.Kdf != "PBKDF2-SHA256" || file.Iterations is < 100_000 or > MaxIterations) return false;
        byte[] salt, nonce, cipher;
        try
        {
            salt = Convert.FromBase64String(file.Salt);
            nonce = Convert.FromBase64String(file.Nonce);
            cipher = Convert.FromBase64String(file.Cipher);
        }
        catch { return false; }
        if (salt.Length != SaltBytes || nonce.Length != NonceBytes || cipher.Length < TagBytes) return false;

        var key = DeriveKey(masterPassword, salt, file.Iterations);
        var plain = new byte[cipher.Length - TagBytes];
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(nonce, cipher.AsSpan(0, plain.Length), cipher.AsSpan(plain.Length),
                        plain, Aad(salt, file.Iterations));
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
            return false;   // wrong master password
        }
        List<VaultEntry> entries;
        try
        {
            entries = JsonSerializer.Deserialize<List<VaultEntry>>(plain) ?? [];
        }
        catch
        {
            CryptographicOperations.ZeroMemory(key);
            return false;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
        Lock();   // clears any previous key/entries; assign the fresh ones after
        Entries = entries;
        _key = key;
        _salt = salt;
        _iterations = file.Iterations;
        return true;
    }

    /// <summary>Encrypt and write the vault atomically (temp file + replace), fresh nonce every time.</summary>
    public void Save()
    {
        if (_key == null || _salt == null || Settings.ReadOnly) return;
        var plain = JsonSerializer.SerializeToUtf8Bytes(Entries);
        if (plain.LongLength > (MaxVaultBytes - 4096) * 3 / 4)   // base64 headroom: never write a vault Unlock would refuse
        {
            CryptographicOperations.ZeroMemory(plain);
            throw new IOException("Vault exceeds the supported size.");
        }
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var cipher = new byte[plain.Length + TagBytes];
        try
        {
            using var aes = new AesGcm(_key, TagBytes);
            aes.Encrypt(nonce, plain, cipher.AsSpan(0, plain.Length),
                        cipher.AsSpan(plain.Length), Aad(_salt, _iterations));
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
        var file = new VaultFile
        {
            Iterations = _iterations,
            Salt = Convert.ToBase64String(_salt),
            Nonce = Convert.ToBase64String(nonce),
            Cipher = Convert.ToBase64String(cipher),
        };
        LinuxEnv.WritePrivate(_path, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Forget the key and every entry. The master password itself is never stored anywhere.</summary>
    public void Lock()
    {
        if (_key != null) CryptographicOperations.ZeroMemory(_key);
        _key = null;
        _salt = null;
        Entries = [];
    }

    public void Upsert(VaultEntry entry)
    {
        entry.Updated = DateTime.Now;
        int i = Entries.FindIndex(e => e.Id == entry.Id);
        if (i >= 0) Entries[i] = entry; else Entries.Add(entry);
        Save();
    }

    public void Delete(string id)
    {
        Entries.RemoveAll(e => e.Id == id);
        Save();
    }

    /// <summary>Copy the encrypted vault file as a backup. It stays encrypted — the master password still guards it.</summary>
    public bool ExportEncrypted(string destination)
    {
        if (!Exists) return false;
        File.Copy(_path, destination, overwrite: true);
        return true;
    }

    /// <summary>
    /// Replace the vault with an exported file, but only after proving the
    /// given master password really opens it — a bad import changes nothing.
    /// </summary>
    public bool ImportEncrypted(string source, string masterPassword)
    {
        if (Settings.ReadOnly) return false;
        var bytes = ReadVault(source);
        if (bytes == null) return false;
        var probe = new PasswordVault(source);
        if (!probe.UnlockBytes(bytes, masterPassword)) return false;
        try
        {
            // Commit exactly the bytes we validated (0600, atomic), then transfer the unlocked state.
            LinuxEnv.WritePrivate(_path, bytes);
            Lock();
            Entries = probe.Entries;
            _key = probe._key;
            _salt = probe._salt;
            _iterations = probe._iterations;
            probe._key = null;
            return true;
        }
        finally { probe.Lock(); }
    }

    /// <summary>Search by title, login and note (case-insensitive substring).</summary>
    public static List<VaultEntry> Search(IEnumerable<VaultEntry> entries, string query)
    {
        query = query.Trim();
        var list = entries.OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (query.Length == 0) return list;
        return list.Where(e =>
            e.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            e.Login.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            e.Note.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
    }
}

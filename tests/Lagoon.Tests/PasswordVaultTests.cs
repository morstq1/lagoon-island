using System.IO;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class PasswordVaultTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lagoon-vault-tests-" + Guid.NewGuid().ToString("N"));
    private string VaultPath => Path.Combine(_dir, "vault.json");

    public PasswordVaultTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, recursive: true); } catch { } }

    [Fact]
    public void CreateUnlockRoundTrip()
    {
        var vault = new PasswordVault(VaultPath);
        Assert.False(vault.Exists);
        Assert.True(vault.Create("correct horse battery"));
        vault.Upsert(new VaultEntry { Title = "GitHub", Login = "morstq1", Password = "s3cret!", Note = "main" });
        vault.Upsert(new VaultEntry { Title = "Почта", Login = "a@b.c", Password = "hunter2" });
        vault.Lock();
        Assert.False(vault.IsUnlocked);
        Assert.Empty(vault.Entries);

        var reopened = new PasswordVault(VaultPath);
        Assert.True(reopened.Exists);
        Assert.True(reopened.Unlock("correct horse battery"));
        Assert.Equal(2, reopened.Entries.Count);
        var github = reopened.Entries.Single(e => e.Title == "GitHub");
        Assert.Equal("morstq1", github.Login);
        Assert.Equal("s3cret!", github.Password);
        Assert.Equal("main", github.Note);
    }

    [Fact]
    public void WrongPasswordFailsAndFileSurvives()
    {
        var vault = new PasswordVault(VaultPath);
        Assert.True(vault.Create("right-password"));
        vault.Upsert(new VaultEntry { Title = "Bank", Password = "1234" });
        vault.Lock();
        var before = File.ReadAllBytes(VaultPath);

        var attempt = new PasswordVault(VaultPath);
        Assert.False(attempt.Unlock("wrong-password"));
        Assert.False(attempt.IsUnlocked);
        Assert.Equal(before, File.ReadAllBytes(VaultPath));   // untouched

        Assert.True(attempt.Unlock("right-password"));        // still opens with the right one
        Assert.Single(attempt.Entries);
    }

    [Fact]
    public void VaultFileContainsNoPlaintext()
    {
        var vault = new PasswordVault(VaultPath);
        Assert.True(vault.Create("master-password"));
        vault.Upsert(new VaultEntry { Title = "SecretSite", Login = "hidden-login", Password = "hidden-password" });
        var text = File.ReadAllText(VaultPath);
        Assert.DoesNotContain("SecretSite", text);
        Assert.DoesNotContain("hidden-login", text);
        Assert.DoesNotContain("hidden-password", text);
        Assert.DoesNotContain("master-password", text);
    }

    [Fact]
    public void CreateRefusesToOverwrite()
    {
        var vault = new PasswordVault(VaultPath);
        Assert.True(vault.Create("first-password"));
        Assert.False(new PasswordVault(VaultPath).Create("second-password"));
    }

    [Fact]
    public void TamperedCiphertextFails()
    {
        var vault = new PasswordVault(VaultPath);
        Assert.True(vault.Create("master-password"));
        vault.Upsert(new VaultEntry { Title = "X", Password = "y" });
        vault.Lock();
        var text = File.ReadAllText(VaultPath);
        int at = text.IndexOf("\"Cipher\"", StringComparison.Ordinal);
        int flip = text.IndexOf('"', text.IndexOf(':', at) + 2) + 5;
        var chars = text.ToCharArray();
        chars[flip] = chars[flip] == 'A' ? 'B' : 'A';
        File.WriteAllText(VaultPath, new string(chars));
        Assert.False(new PasswordVault(VaultPath).Unlock("master-password"));
    }

    [Fact]
    public void ExportImportRoundTrip()
    {
        var vault = new PasswordVault(VaultPath);
        Assert.True(vault.Create("export-password"));
        vault.Upsert(new VaultEntry { Title = "Steam", Login = "player", Password = "pw" });
        var backup = Path.Combine(_dir, "backup.json");
        Assert.True(vault.ExportEncrypted(backup));

        var other = new PasswordVault(Path.Combine(_dir, "other", "vault.json"));
        Assert.False(other.ImportEncrypted(backup, "wrong-password"));   // bad import changes nothing
        Assert.False(other.Exists);
        Assert.True(other.ImportEncrypted(backup, "export-password"));
        Assert.Single(other.Entries);
        Assert.Equal("Steam", other.Entries[0].Title);
    }

    [Fact]
    public void SearchMatchesTitleLoginNote()
    {
        var entries = new[]
        {
            new VaultEntry { Title = "GitHub", Login = "morstq1", Note = "код" },
            new VaultEntry { Title = "Почта", Login = "a@b.c", Note = "" },
            new VaultEntry { Title = "Steam", Login = "player", Note = "игры" },
        };
        Assert.Equal(3, PasswordVault.Search(entries, "").Count);
        Assert.Single(PasswordVault.Search(entries, "git"));
        Assert.Single(PasswordVault.Search(entries, "A@B"));
        Assert.Single(PasswordVault.Search(entries, "игр"));
        Assert.Empty(PasswordVault.Search(entries, "нет такого"));
    }

    [Theory]
    [InlineData(12, true, true, true, true)]
    [InlineData(20, true, true, true, true)]
    [InlineData(16, true, false, true, false)]
    [InlineData(32, false, false, true, false)]
    public void GeneratorHonoursLengthAndSets(int length, bool lower, bool upper, bool digits, bool symbols)
    {
        for (int i = 0; i < 50; i++)
        {
            var password = PasswordGenerator.Generate(length, lower, upper, digits, symbols);
            Assert.Equal(length, password.Length);
            if (lower) Assert.Contains(password, c => PasswordGenerator.Lower.Contains(c));
            if (upper) Assert.Contains(password, c => PasswordGenerator.Upper.Contains(c));
            if (digits) Assert.Contains(password, c => PasswordGenerator.Digits.Contains(c));
            if (symbols) Assert.Contains(password, c => PasswordGenerator.Symbols.Contains(c));
            if (!lower) Assert.DoesNotContain(password, c => PasswordGenerator.Lower.Contains(c));
            if (!upper) Assert.DoesNotContain(password, c => PasswordGenerator.Upper.Contains(c));
            if (!digits) Assert.DoesNotContain(password, c => PasswordGenerator.Digits.Contains(c));
            if (!symbols) Assert.DoesNotContain(password, c => PasswordGenerator.Symbols.Contains(c));
        }
    }

    [Fact]
    public void GeneratorIsNotPredictable()
    {
        var seen = new HashSet<string>();
        for (int i = 0; i < 100; i++) seen.Add(PasswordGenerator.Generate(20));
        Assert.Equal(100, seen.Count);
    }
}

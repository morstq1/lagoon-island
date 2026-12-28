using System.Text.Json;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Linux.Tests;

public sealed class RegressionTests
{
    [Fact]
    public void ConcurrentPrivateWritesKeepOneCompleteFileWithOwnerOnlyPermissions()
    {
        if (!OperatingSystem.IsLinux()) return;
        WithTempDirectory(dir =>
        {
            var path = Path.Combine(dir, "secret.json");
            // Old predictable temporary names, even if stale, must never be touched.
            File.WriteAllText(path + ".tmp", "old file");
            string[] contents = Enumerable.Range(0, 12).Select(i => new string((char)('a' + i), 8_192)).ToArray();
            Parallel.ForEach(contents, content => LinuxEnv.WritePrivate(path, content));
            Assert.Contains(File.ReadAllText(path), contents);
            if (OperatingSystem.IsLinux())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            Assert.Equal("old file", File.ReadAllText(path + ".tmp"));
            Assert.Empty(Directory.GetFiles(dir, ".lagoon-*.tmp"));
        });
    }

    [Fact]
    public async Task ProcessPumpDrainsOutputWhileWritingInputAndTimesOutStalledInput()
    {
        if (!OperatingSystem.IsLinux()) return;
        var input = new string('a', 1_000_000);
        var echoed = await LinuxEnv.RunAsync("/bin/cat", [], 4_000, input);
        Assert.True(echoed.Ok, echoed.Err);
        Assert.Equal(input, echoed.Out);
        var stalled = await LinuxEnv.RunAsync("/bin/sleep", ["20"], 250, input);
        Assert.Equal(-2, stalled.Code);
    }

    [Fact]
    public void VaultImportPreservesOldVaultAfterFailureAndCommitsVerifiedBytesOnSuccess()
    {
        WithTempDirectory(dir =>
        {
            var path = Path.Combine(dir, "current.json");
            var source = Path.Combine(dir, "import.json");
            var current = new PasswordVault(path);
            var import = new PasswordVault(source);
            Assert.True(current.Create("current-password"));
            Assert.True(import.Create("import-password"));
            import.Upsert(new VaultEntry { Title = "expected entry", Password = "not-on-disk-in-plain-text" });
            string before = File.ReadAllText(path);
            Assert.False(current.ImportEncrypted(source, "wrong password"));
            Assert.Equal(before, File.ReadAllText(path));
            Assert.True(current.IsUnlocked);
            Assert.True(current.ImportEncrypted(source, "import-password"));
            Assert.Equal("expected entry", Assert.Single(current.Entries).Title);
            Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(path));
            Assert.DoesNotContain("not-on-disk-in-plain-text", File.ReadAllText(path));
            import.Lock();
            current.Lock();
        });
    }

    [Fact]
    public void VaultRejectsUnsupportedCostBeforeDerivation()
    {
        WithTempDirectory(dir =>
        {
            var path = Path.Combine(dir, "vault.json");
            File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                V = 1, Iterations = int.MaxValue, Kdf = "PBKDF2-SHA256",
                Salt = Convert.ToBase64String(new byte[16]), Nonce = Convert.ToBase64String(new byte[12]),
                Cipher = Convert.ToBase64String(new byte[16]),
            }));
            Assert.False(new PasswordVault(path).Unlock("unused-password"));
        });
    }

    [Fact]
    public void ShippingLocaleDictionariesHaveIdenticalKeysAndNewLinuxCaption()
    {
        var assembly = typeof(Loc).Assembly;
        var dictionaries = Loc.Languages.Where(l => l.Code != "ru").Select(lang =>
        {
            using var stream = assembly.GetManifestResourceStream($"Lagoon.Assets.lang.{lang.Code}.json");
            Assert.NotNull(stream);
            var dictionary = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
            Assert.NotNull(dictionary);
            Assert.True(dictionary.TryGetValue("Запускать при входе в систему", out var text));
            Assert.False(string.IsNullOrWhiteSpace(text));
            return dictionary.Keys.Order(StringComparer.Ordinal).ToArray();
        }).ToArray();
        Assert.All(dictionaries, keys => Assert.Equal(dictionaries[0], keys));
    }

    [Theory]
    [InlineData(11, 30, false)]
    [InlineData(12, 1, true)]
    [InlineData(1, 15, true)]
    [InlineData(1, 16, false)]
    public void NewYearSeasonBoundaries(int month, int day, bool inSeason) =>
        Assert.Equal(inSeason, NewYear.InSeason(new DateTime(2026, month, day)));

    private static void WithTempDirectory(Action<string> action)
    {
        var dir = Directory.CreateTempSubdirectory("lagoon-tests-");
        try { action(dir.FullName); }
        finally { dir.Delete(recursive: true); }
    }
}

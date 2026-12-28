using System.IO;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class HardeningTests
{
    [Fact]
    public void RejectsUnboundedVaultKdf()
    {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "vault.json");
            var vault = new PasswordVault(path);
            Assert.True(vault.Create("test-only-password"));
            vault.Lock();
            var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
            root["Iterations"] = int.MaxValue;
            File.WriteAllText(path, root.ToJsonString());
            Assert.False(vault.Unlock("test-only-password"));
        }
        finally { Directory.Delete(dir, true); }
    }
}

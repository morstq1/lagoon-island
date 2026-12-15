using System.IO;
using Lagoon.Services;
using LagoonLauncher;
using Xunit;

namespace Lagoon.Tests;

public class LibraryCacheTests
{
    private static readonly GameEntry Fortnite = new(
        "epic:Fortnite", "Fortnite", GameLibrary.SourceEpic,
        "com.epicgames.launcher://apps/Fortnite?action=launch", @"D:\Epic\Fortnite",
        @"C:\covers\fortnite.jpg");

    [Fact]
    public void RoundTrip_KeepsGames()
    {
        var games = LibraryCache.Deserialize(LibraryCache.Serialize([Fortnite]));
        var game = Assert.Single(games);
        Assert.Equal(Fortnite, game);
    }

    [Fact]
    public void CorruptJson_IsEmptyCacheNotCrash()
    {
        Assert.Empty(LibraryCache.Deserialize("{not json"));
        Assert.Empty(LibraryCache.Deserialize("{}"));
        Assert.Empty(LibraryCache.Deserialize(""));
    }

    [Fact]
    public void SaveLoad_ThroughFile()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "cache.json");
        LibraryCache.Save([Fortnite], path);
        Assert.Equal(Fortnite, Assert.Single(LibraryCache.Load(path)));
        Assert.Empty(LibraryCache.Load(path + ".missing"));
    }
}

using System;
using System.IO;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>The seamless zip update: route choice and the rename-swap itself.</summary>
public class SeamlessUpdateTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "lagoon-swap-test-" + Guid.NewGuid().ToString("N")[..8])).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* temp leftovers are fine */ }
    }

    private string Dir(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    private static Updater.UpdateInfo Info(bool zip, bool setup) => new(
        new Version(9, 9, 9), "v9.9.9",
        setup ? "https://github.com/x/Lagoon-9.9.9-setup.exe" : null, 1, new string('A', 64),
        "https://github.com/x/releases/v9.9.9",
        zip ? "https://github.com/x/Lagoon-win-x64.zip" : null, 1, new string('B', 64));

    [Theory]
    // installed copy with a zip: seamless swap, no installer — the whole point
    [InlineData(true, true, false, true, Updater.Route.ZipSwap)]
    // portable copy with a zip: same swap
    [InlineData(true, true, false, false, Updater.Route.ZipSwap)]
    [InlineData(true, false, false, false, Updater.Route.ZipSwap)]
    // no zip: installer only for an installed copy
    [InlineData(false, true, false, true, Updater.Route.Installer)]
    [InlineData(false, true, false, false, Updater.Route.ReleasePage)]
    [InlineData(false, false, false, true, Updater.Route.ReleasePage)]
    // a dev build never updates itself, whatever the release carries
    [InlineData(true, true, true, true, Updater.Route.ReleasePage)]
    [InlineData(true, true, true, false, Updater.Route.ReleasePage)]
    public void TheZipSwapWinsAndTheInstallerIsOnlyTheFallback(
        bool zip, bool setup, bool dev, bool installed, Updater.Route route) =>
        Assert.Equal(route, Updater.ChooseRoute(Info(zip, setup), dev, installed));

    [Fact]
    public void SwapReplacesFilesAndRenamesTheRunningOnesAside()
    {
        var staging = Dir("staging");
        var target = Dir("target");
        File.WriteAllText(Path.Combine(staging, "Lagoon.exe"), "new");
        Directory.CreateDirectory(Path.Combine(staging, "sub"));
        File.WriteAllText(Path.Combine(staging, "sub", "lib.dll"), "new lib");
        File.WriteAllText(Path.Combine(target, "Lagoon.exe"), "old");
        Directory.CreateDirectory(Path.Combine(target, "sub"));
        File.WriteAllText(Path.Combine(target, "sub", "lib.dll"), "old lib");
        File.WriteAllText(Path.Combine(target, "unins000.exe"), "uninstaller");

        var aside = PortableUpdate.SwapInPlace(staging, target);

        Assert.Equal("new", File.ReadAllText(Path.Combine(target, "Lagoon.exe")));
        Assert.Equal("new lib", File.ReadAllText(Path.Combine(target, "sub", "lib.dll")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(target, "Lagoon.exe" + PortableUpdate.OldSuffix)));
        Assert.Equal(2, aside.Count);
        // files only in the target (the uninstaller) are untouched
        Assert.Equal("uninstaller", File.ReadAllText(Path.Combine(target, "unins000.exe")));
        Assert.False(File.Exists(Path.Combine(target, "unins000.exe" + PortableUpdate.OldSuffix)));
    }

    [Fact]
    public void AFreshFileWithNoOldVersionJustLands()
    {
        var staging = Dir("staging");
        var target = Dir("target");
        File.WriteAllText(Path.Combine(staging, "brand-new.dll"), "new");
        var aside = PortableUpdate.SwapInPlace(staging, target);
        Assert.Empty(aside);
        Assert.Equal("new", File.ReadAllText(Path.Combine(target, "brand-new.dll")));
    }

    [Fact]
    public void AFailedSwapPutsTheOldVersionBackWhole()
    {
        var staging = Dir("staging");
        var target = Dir("target");
        File.WriteAllText(Path.Combine(staging, "Lagoon.exe"), "new");
        File.WriteAllText(Path.Combine(staging, "blocked.dll"), "new lib");
        File.WriteAllText(Path.Combine(target, "Lagoon.exe"), "old");
        // a directory where the new file must land: the copy cannot succeed
        Directory.CreateDirectory(Path.Combine(target, "blocked.dll"));

        Assert.ThrowsAny<Exception>(() => PortableUpdate.SwapInPlace(staging, target));

        Assert.Equal("old", File.ReadAllText(Path.Combine(target, "Lagoon.exe")));
        Assert.False(File.Exists(Path.Combine(target, "Lagoon.exe" + PortableUpdate.OldSuffix)));
    }

    [Fact]
    public void CleanupRemovesOnlyTheRenamedLeftovers()
    {
        var target = Dir("target");
        File.WriteAllText(Path.Combine(target, "Lagoon.exe"), "new");
        File.WriteAllText(Path.Combine(target, "Lagoon.exe" + PortableUpdate.OldSuffix), "old");
        Directory.CreateDirectory(Path.Combine(target, "sub"));
        File.WriteAllText(Path.Combine(target, "sub", "lib.dll" + PortableUpdate.OldSuffix), "old lib");

        PortableUpdate.CleanupOldFiles(target, attempts: 1);

        Assert.True(File.Exists(Path.Combine(target, "Lagoon.exe")));
        Assert.False(File.Exists(Path.Combine(target, "Lagoon.exe" + PortableUpdate.OldSuffix)));
        Assert.False(File.Exists(Path.Combine(target, "sub", "lib.dll" + PortableUpdate.OldSuffix)));
    }
}

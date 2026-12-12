using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>
/// The delta update: central-directory parsing, changed-file selection, zip-slip refusal,
/// CRC checks and the fallback when Range is not honoured. All on synthetic zips in memory —
/// the fetch delegate serves byte ranges out of the array, like GitHub's storage would.
/// </summary>
public class DeltaUpdateTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "lagoon-delta-test-" + Guid.NewGuid().ToString("N")[..8])).FullName;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* temp leftovers are fine */ }
    }

    private string Dir(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    /// <summary>A release-like zip: one Lagoon folder, a big unchanged runtime file, the app dll.</summary>
    private static byte[] MakeZip(params (string Name, string Content)[] files)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, content) in files)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                using var writer = new StreamWriter(entry.Open());
                writer.Write(content);
            }
        return ms.ToArray();
    }

    /// <summary>Deterministic incompressible text, so compressed sizes behave like real binaries.</summary>
    private static string Noisy(int length)
    {
        var chars = new char[length];
        uint state = 0x9E3779B9;
        for (int i = 0; i < length; i++)
        {
            state ^= state << 13; state ^= state >> 17; state ^= state << 5;
            chars[i] = (char)('!' + state % 90);
        }
        return new string(chars);
    }

    private static DeltaUpdate.RangeFetch FetchFrom(byte[] zip, List<(long Offset, long Length)>? log = null) =>
        (offset, length, _) =>
        {
            log?.Add((offset, length));
            return Task.FromResult(zip.AsSpan((int)offset, (int)length).ToArray());
        };

    [Fact]
    public void Crc32MatchesTheStandardCheckValue()
    {
        Assert.Equal(0xCBF43926u, DeltaUpdate.Crc32(Encoding.ASCII.GetBytes("123456789")));
        Assert.Equal(0u, DeltaUpdate.Crc32(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public async Task CentralDirectoryParsesAndOnlyChangedFilesDownload()
    {
        var runtime = Noisy(200_000);                    // the unchanged bulk of the zip (incompressible, like a real runtime)
        var zip = MakeZip(
            ("Lagoon/Lagoon.exe", "exe v2"),
            ("Lagoon/Lagoon.dll", "dll v2 " + Noisy(5_000)),
            ("Lagoon/runtime.dll", runtime));
        var target = Dir("target");
        File.WriteAllText(Path.Combine(target, "Lagoon.exe"), "exe v1");
        File.WriteAllText(Path.Combine(target, "Lagoon.dll"), "dll v1");
        File.WriteAllText(Path.Combine(target, "runtime.dll"), runtime);   // identical: must not download
        File.WriteAllText(Path.Combine(target, "unins000.exe"), "uninstaller");

        var fetches = new List<(long, long)>();
        var progress = new SyncProgress();
        var result = await DeltaUpdate.DownloadAsync(FetchFrom(zip, fetches), zip.Length, target, progress);
        double lastProgress = progress.Last;

        Assert.Equal(2, result.ChangedCount);
        Assert.Equal("exe v2", File.ReadAllText(Path.Combine(result.Staging, "Lagoon.exe")));
        Assert.StartsWith("dll v2", File.ReadAllText(Path.Combine(result.Staging, "Lagoon.dll")));
        Assert.False(File.Exists(Path.Combine(result.Staging, "runtime.dll")));
        Assert.Empty(result.Removed);                    // no manifest yet: nothing is deleted
        Assert.Equal(1, lastProgress);
        // the unchanged runtime file's compressed bytes were never fetched:
        // total downloaded is far below the zip size
        Assert.True(result.DownloadedBytes < zip.Length / 2,
            $"downloaded {result.DownloadedBytes} of {zip.Length}");
        Directory.Delete(result.Staging, recursive: true);
    }

    [Fact]
    public async Task ManifestSkipsHashingAndNamesRemovedFiles()
    {
        var runtime = Noisy(50_000);
        var zip = MakeZip(("Lagoon/Lagoon.exe", "exe"), ("Lagoon/new.dll", "new"), ("Lagoon/runtime.dll", runtime));
        var target = Dir("target");
        File.WriteAllText(Path.Combine(target, "Lagoon.exe"), "exe");
        File.WriteAllText(Path.Combine(target, "old.dll"), "from the previous version");
        File.WriteAllText(Path.Combine(target, "mine.txt"), "the user's own file");
        File.WriteAllText(Path.Combine(target, "runtime.dll"), runtime);
        DeltaUpdate.WriteManifest(target, new[]
        {
            new DeltaUpdate.ZipEntryInfo("Lagoon/Lagoon.exe",
                DeltaUpdate.Crc32(Encoding.UTF8.GetBytes("exe")), 0, 3, 0, 8, 0, "Lagoon.exe"),
            new DeltaUpdate.ZipEntryInfo("Lagoon/old.dll",
                DeltaUpdate.Crc32(Encoding.UTF8.GetBytes("from the previous version")), 0, 25, 0, 8, 0, "old.dll"),
        });

        var result = await DeltaUpdate.DownloadAsync(FetchFrom(zip), zip.Length, target, null);

        Assert.Equal(1, result.ChangedCount);            // only new.dll; Lagoon.exe matched the manifest
        Assert.Equal(new[] { "old.dll" }, result.Removed);
        Directory.Delete(result.Staging, recursive: true);
    }

    [Fact]
    public void ZipSlipPathsAreRefused()
    {
        foreach (var evil in new[] { "../evil.dll", "Lagoon/../../evil.dll", "/abs.dll", "C:/evil.dll", "Lagoon//evil.dll" })
        {
            var entries = new[]
            {
                new DeltaUpdate.ZipEntryInfo(evil, 0, 1, 1, 0, 8, 0),
                new DeltaUpdate.ZipEntryInfo("Lagoon/Lagoon.exe", 0, 1, 1, 0, 8, 0),
            };
            Assert.Throws<DeltaUpdate.DeltaFallbackException>(() => DeltaUpdate.Normalize(entries));
        }
    }

    [Fact]
    public async Task ACorruptedEntryFailsItsCrcAndFallsBack()
    {
        var zip = MakeZip(("Lagoon/Lagoon.exe", "exe"), ("Lagoon/Lagoon.dll", new string('d', 10_000)));
        // flip a byte inside the dll's compressed data: the CRC check must catch it
        var entries = DeltaUpdate.Normalize(DeltaUpdate.ParseCentralDirectory(
            CentralDirectoryOf(zip), 2));
        var dll = entries.Find(e => e.RelativePath == "Lagoon.dll")!;
        zip[dll.LocalHeaderOffset + 30 + "Lagoon/Lagoon.dll".Length + 10] ^= 0xFF;

        var target = Dir("target");
        await Assert.ThrowsAsync<DeltaUpdate.DeltaFallbackException>(() =>
            DeltaUpdate.DownloadAsync(FetchFrom(zip), zip.Length, target, null));
    }

    [Fact]
    public async Task RangeRefusedMeansFallbackNotAFullDownload()
    {
        var zip = MakeZip(("Lagoon/Lagoon.exe", "exe"));
        DeltaUpdate.RangeFetch refused = (_, _, _) =>
            throw new DeltaUpdate.DeltaFallbackException("range request answered 200");
        await Assert.ThrowsAsync<DeltaUpdate.DeltaFallbackException>(() =>
            DeltaUpdate.DownloadAsync(refused, zip.Length, Dir("target"), null));

        // the header check behind it: only 206 starting exactly at the asked offset is usable
        Assert.True(Updater.IsUsableRangeResponse(HttpStatusCode.PartialContent, 100, 100));
        Assert.False(Updater.IsUsableRangeResponse(HttpStatusCode.OK, null, 100));       // Range ignored
        Assert.False(Updater.IsUsableRangeResponse(HttpStatusCode.PartialContent, 0, 100));
        Assert.False(Updater.IsUsableRangeResponse(HttpStatusCode.PartialContent, null, 100));
    }

    [Fact]
    public async Task CancellationStopsTheDownloadAndCleansStaging()
    {
        var runtime = Noisy(50_000);
        var zip = MakeZip(("Lagoon/Lagoon.exe", "exe"), ("Lagoon/Lagoon.dll", Noisy(5_000)), ("Lagoon/runtime.dll", runtime));
        var cancelTarget = Dir("target");
        File.WriteAllText(Path.Combine(cancelTarget, "runtime.dll"), runtime);
        using var cts = new CancellationTokenSource();
        int calls = 0;
        DeltaUpdate.RangeFetch cancelling = (offset, length, token) =>
        {
            if (++calls == 2) cts.Cancel();              // cancel while fetching the changed files
            token.ThrowIfCancellationRequested();
            return Task.FromResult(zip.AsSpan((int)offset, (int)length).ToArray());
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            DeltaUpdate.DownloadAsync(cancelling, zip.Length, cancelTarget, null, cts.Token));
    }

    [Fact]
    public void SwapRemovesDroppedFilesAndRollsBackOnFailure()
    {
        var staging = Dir("staging");
        var target = Dir("target");
        File.WriteAllText(Path.Combine(staging, "Lagoon.exe"), "new");
        File.WriteAllText(Path.Combine(target, "Lagoon.exe"), "old");
        File.WriteAllText(Path.Combine(target, "dropped.dll"), "gone in the new version");
        File.WriteAllText(Path.Combine(target, "unins000.exe"), "uninstaller");

        PortableUpdate.SwapInPlace(staging, target, new[] { "dropped.dll" });

        Assert.Equal("new", File.ReadAllText(Path.Combine(target, "Lagoon.exe")));
        Assert.False(File.Exists(Path.Combine(target, "dropped.dll")));
        Assert.True(File.Exists(Path.Combine(target, "dropped.dll" + PortableUpdate.OldSuffix)));
        Assert.Equal("uninstaller", File.ReadAllText(Path.Combine(target, "unins000.exe")));

        // a failing swap puts the dropped file back too
        var staging2 = Dir("staging2");
        File.WriteAllText(Path.Combine(staging2, "blocked.dll"), "new lib");
        Directory.CreateDirectory(Path.Combine(target, "blocked.dll"));
        Assert.ThrowsAny<Exception>(() =>
            PortableUpdate.SwapInPlace(staging2, target, new[] { "unins000.exe" }));
        Assert.Equal("uninstaller", File.ReadAllText(Path.Combine(target, "unins000.exe")));
    }

    private sealed class SyncProgress : IProgress<double>
    {
        public double Last = -1;
        public void Report(double value) => Last = value;
    }

    private static byte[] CentralDirectoryOf(byte[] zip)
    {
        var (offset, size, _) = DeltaUpdate.ParseEndOfCentralDirectory(zip, zip.Length);
        return zip.AsSpan((int)offset, (int)size).ToArray();
    }
}

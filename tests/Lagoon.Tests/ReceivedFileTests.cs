using System.IO;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public sealed class ReceivedFileTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "lagoon-test-" + Guid.NewGuid().ToString("N"));
    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task PublishesOnlyCompleteBytesAndLeavesNoStagingFile()
    {
        using var source = new MemoryStream([1, 2, 3]);
        var path = await ReceivedFile.SaveAsync(source, _folder, "note.txt", 3, 3, CancellationToken.None);
        Assert.Equal(Path.Combine(_folder, "note.txt"), path);
        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(path));
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Theory]
    [InlineData(2L, null)]
    [InlineData(4L, 4L)]
    [InlineData(4L, 2L)]
    [InlineData(2L, 3L)]
    public async Task RejectsInvalidSizesAndDoesNotTouchExistingFile(long cap, long? expected)
    {
        Directory.CreateDirectory(_folder);
        await File.WriteAllTextAsync(Path.Combine(_folder, "note.txt"), "keep");
        using var source = new MemoryStream([1, 2, 3]);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            ReceivedFile.SaveAsync(source, _folder, "note.txt", cap, expected, CancellationToken.None));
        Assert.Equal("keep", await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(_folder))));
    }

    [Fact]
    public async Task ConcurrentTransfersNeverReplaceAnExistingFile()
    {
        Directory.CreateDirectory(_folder);
        await File.WriteAllTextAsync(Path.Combine(_folder, "note.txt"), "keep");
        var paths = await Task.WhenAll(Enumerable.Range(1, 8).Select(async i =>
        {
            using var source = new MemoryStream([(byte)i]);
            return await ReceivedFile.SaveAsync(source, _folder, "note.txt", 1, 1, CancellationToken.None);
        }));
        Assert.Equal(8, paths.Distinct().Count());
        Assert.Equal(9, Directory.GetFiles(_folder).Length);
        for (int i = 0; i < paths.Length; i++)
            Assert.Equal((byte)(i + 1), Assert.Single(await File.ReadAllBytesAsync(paths[i])));
    }

    [Fact]
    public async Task CancellationMidStreamCleansUp()
    {
        using var cts = new CancellationTokenSource();
        using var source = new CancelAfterFirstRead(cts);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ReceivedFile.SaveAsync(source, _folder, "note.txt", 3, 3, cts.Token));
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Theory]
    [InlineData("../out")]
    [InlineData("folder\\out")]
    [InlineData(".")]
    public async Task RejectsNamesOutsideTheFolder(string name)
    {
        using var source = new MemoryStream([1]);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            ReceivedFile.SaveAsync(source, _folder, name, 1, 1, CancellationToken.None));
        Assert.False(Directory.Exists(_folder));
    }


    private sealed class CancelAfterFirstRead(CancellationTokenSource cts) : MemoryStream([1, 2, 3])
    {
        private bool _reading;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_reading)
            {
                cts.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }
            _reading = true;
            return base.ReadAsync(buffer[..1], cancellationToken);
        }
    }
}

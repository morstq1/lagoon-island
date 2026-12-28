using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Lagoon.Services;

/// <summary>
/// Delta update: instead of downloading the whole 87 MB release zip, fetch only its tail
/// (end-of-central-directory + central directory) with HTTP Range requests, compare every
/// entry's CRC32 with the files already in the island's folder, and download the compressed
/// data of just the changed entries — typically Lagoon.dll and a few small files, about a
/// megabyte. Unchanged runtime files are not downloaded at all, and the swap then copies
/// only the changed files instead of the whole 194 MB publish folder.
///
/// Anything that does not line up — the server ignores Range (200 instead of 206), a
/// redirect drops it, zip64, an unsafe path, a CRC mismatch — raises
/// <see cref="DeltaFallbackException"/> and the caller falls back to the full zip download
/// with its SHA-256 check. The delta itself rides on HTTPS to GitHub plus a CRC32 check of
/// every extracted file against the central directory; CRC is an integrity check against
/// corruption, not a signature, so the trust anchor is the TLS connection to GitHub, the
/// same one the release page and the API answer come over.
/// </summary>
public static class DeltaUpdate
{
    /// <summary>Written into the island folder after every successful update: what the
    /// installed version consists of (name, size, CRC32). Lets the next delta skip hashing
    /// 194 MB of local files and know which files a newer version removed. Files that were
    /// never in a manifest (the uninstaller, anything the user dropped in) are never deleted.</summary>
    public const string ManifestFileName = ".lagoon-manifest.json";

    private const int MaxEntries = 5000;
    private const long MaxEntrySize = 256L * 1024 * 1024;
    private const long MaxTotalSize = 1024L * 1024 * 1024;
    private const long MaxCentralDirectorySize = 16L * 1024 * 1024;
    private const int LocalHeaderAllowance = 4096;   // room for the local header's extra field

    /// <summary>The delta route cannot be used for this release/download; use the full zip.</summary>
    public sealed class DeltaFallbackException(string message) : Exception(message);

    /// <summary>Fetch exactly <paramref name="length"/> bytes at <paramref name="offset"/>,
    /// or throw <see cref="DeltaFallbackException"/> when Range is not honoured.</summary>
    public delegate Task<byte[]> RangeFetch(long offset, long length, CancellationToken ct);

    /// <summary>One file entry of the release zip. RelativePath is the entry name with the
    /// zip's single top folder stripped and safety-checked (filled by Normalize).</summary>
    public sealed record ZipEntryInfo(string Name, uint Crc, long CompressedSize, long Size,
                                      long LocalHeaderOffset, ushort Method, ushort Flags,
                                      string RelativePath = "");

    public sealed record ManifestEntry(string Name, long Size, uint Crc);

    public sealed record DeltaResult(string Staging, IReadOnlyList<string> Removed,
                                     IReadOnlyList<ZipEntryInfo> Entries, long DownloadedBytes,
                                     int ChangedCount);

    // ------------------------------------------------------------------ CRC32

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }

    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data) crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }

    public static uint Crc32(Stream stream)
    {
        uint crc = 0xFFFFFFFFu;
        var buf = new byte[81920];
        int n;
        while ((n = stream.Read(buf, 0, buf.Length)) > 0)
            for (int i = 0; i < n; i++) crc = CrcTable[(crc ^ buf[i]) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }

    // ------------------------------------------------------------------ zip structure

    /// <summary>Locate the central directory from the zip's tail (EOCD record).</summary>
    internal static (long CdOffset, long CdSize, int Count) ParseEndOfCentralDirectory(byte[] tail, long fileSize)
    {
        long tailStart = fileSize - tail.Length;
        for (int i = tail.Length - 22; i >= 0; i--)
        {
            if (BitConverter.ToUInt32(tail, i) != 0x06054b50) continue;   // EOCD signature
            int commentLength = BitConverter.ToUInt16(tail, i + 20);
            if (i + 22 + commentLength != tail.Length) continue;            // not the real record
            ushort disk = BitConverter.ToUInt16(tail, i + 4);
            ushort cdDisk = BitConverter.ToUInt16(tail, i + 6);
            ushort countHere = BitConverter.ToUInt16(tail, i + 8);
            ushort count = BitConverter.ToUInt16(tail, i + 10);
            uint cdSize = BitConverter.ToUInt32(tail, i + 12);
            uint cdOffset = BitConverter.ToUInt32(tail, i + 16);
            if (disk != 0 || cdDisk != 0) throw new DeltaFallbackException("multi-disk zip");
            if (count == 0xFFFF || cdSize == 0xFFFFFFFF || cdOffset == 0xFFFFFFFF)
                throw new DeltaFallbackException("zip64 is not handled by the delta route");
            if (count != countHere || count == 0 || count > MaxEntries)
                throw new DeltaFallbackException("implausible entry count in the zip");
            if (cdSize > MaxCentralDirectorySize || cdOffset + cdSize > fileSize)
                throw new DeltaFallbackException("central directory does not fit the file");
            _ = tailStart;
            return (cdOffset, cdSize, count);
        }
        throw new DeltaFallbackException("no end-of-central-directory record found");
    }

    /// <summary>Parse the central directory records.</summary>
    internal static List<ZipEntryInfo> ParseCentralDirectory(byte[] cd, int expectedCount)
    {
        var entries = new List<ZipEntryInfo>(expectedCount);
        int pos = 0;
        for (int e = 0; e < expectedCount; e++)
        {
            if (pos + 46 > cd.Length || BitConverter.ToUInt32(cd, pos) != 0x02014b50)
                throw new DeltaFallbackException("broken central directory record");
            ushort flags = BitConverter.ToUInt16(cd, pos + 8);
            ushort method = BitConverter.ToUInt16(cd, pos + 10);
            uint crc = BitConverter.ToUInt32(cd, pos + 16);
            uint compressed = BitConverter.ToUInt32(cd, pos + 20);
            uint size = BitConverter.ToUInt32(cd, pos + 24);
            int nameLength = BitConverter.ToUInt16(cd, pos + 28);
            int extraLength = BitConverter.ToUInt16(cd, pos + 30);
            int commentLength = BitConverter.ToUInt16(cd, pos + 32);
            uint localOffset = BitConverter.ToUInt32(cd, pos + 42);
            if (compressed == 0xFFFFFFFF || size == 0xFFFFFFFF || localOffset == 0xFFFFFFFF)
                throw new DeltaFallbackException("zip64 entry is not handled by the delta route");
            if (nameLength == 0 || nameLength > 1024 || pos + 46 + nameLength > cd.Length)
                throw new DeltaFallbackException("implausible entry name in the zip");
            string name = Encoding.UTF8.GetString(cd, pos + 46, nameLength);
            entries.Add(new ZipEntryInfo(name, crc, compressed, size, localOffset, method, flags));
            pos += 46 + nameLength + extraLength + commentLength;
            if (pos > cd.Length) throw new DeltaFallbackException("central directory overruns its size");
        }
        return entries;
    }

    /// <summary>
    /// Safety-check entry paths (zip-slip: no absolute paths, no drive letters, no ".."),
    /// drop directory entries and strip the zip's single top folder ("Lagoon/") so paths are
    /// relative to the island's own folder.
    /// </summary>
    internal static List<ZipEntryInfo> Normalize(IReadOnlyList<ZipEntryInfo> entries)
    {
        var files = new List<ZipEntryInfo>();
        long total = 0;
        foreach (var entry in entries)
        {
            string name = entry.Name.Replace('\\', '/');
            if (name.EndsWith('/')) continue;   // directory entry
            if ((entry.Flags & 0x1) != 0) throw new DeltaFallbackException("encrypted zip entry");
            if (entry.Method is not (0 or 8)) throw new DeltaFallbackException($"unsupported zip method {entry.Method}");
            if (entry.Size > MaxEntrySize || entry.CompressedSize > MaxEntrySize)
                throw new DeltaFallbackException("implausibly large zip entry");
            total += entry.Size;
            if (total > MaxTotalSize) throw new DeltaFallbackException("zip unpacks implausibly large");
            if (!IsSafeRelativePath(name))
                throw new DeltaFallbackException($"unsafe path in the zip: {entry.Name}");
            files.Add(entry with { Name = name, RelativePath = name });
        }
        if (files.Count == 0) throw new DeltaFallbackException("the zip holds no files");

        // one shared top folder (the release zip holds Lagoon/…) is not part of the target path
        string? top = null;
        foreach (var file in files)
        {
            int slash = file.RelativePath.IndexOf('/');
            if (slash <= 0) { top = null; break; }
            string head = file.RelativePath[..slash];
            if (top == null) top = head;
            else if (top != head) { top = null; break; }
        }
        if (top != null)
            files = files.Select(f => f with { RelativePath = f.RelativePath[(top.Length + 1)..] }).ToList();
        if (files.Any(f => f.RelativePath.Length == 0 || !IsSafeRelativePath(f.RelativePath)))
            throw new DeltaFallbackException("unsafe path in the zip after stripping the top folder");
        if (files.GroupBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            throw new DeltaFallbackException("duplicate paths in the zip");
        return files;
    }

    internal static bool IsSafeRelativePath(string path)
    {
        if (path.Length == 0 || path.StartsWith('/') || path.Contains(':')) return false;
        foreach (var segment in path.Split('/'))
            if (segment is "" or "." or "..") return false;
        return true;
    }

    // ------------------------------------------------------------------ manifest

    public static IReadOnlyList<ManifestEntry>? ReadManifest(string target)
    {
        try
        {
            var path = Path.Combine(target, ManifestFileName);
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<List<ManifestEntry>>(File.ReadAllText(path));
        }
        catch { return null; }   // a broken manifest just means: hash the local files instead
    }

    /// <summary>Best effort: a manifest that cannot be written only costs the next update
    /// a local hashing pass, it never blocks this one.</summary>
    public static void WriteManifest(string target, IReadOnlyList<ZipEntryInfo> entries)
    {
        try
        {
            var manifest = entries.Select(e => new ManifestEntry(e.RelativePath, e.Size, e.Crc)).ToList();
            File.WriteAllText(Path.Combine(target, ManifestFileName), JsonSerializer.Serialize(manifest));
        }
        catch (Exception ex) { Log.Write("update manifest: " + ex.Message); }
    }

    // ------------------------------------------------------------------ selection

    /// <summary>
    /// Which entries differ from what is already in the target folder, and which files of the
    /// previous version (per its manifest) the new version no longer carries.
    /// </summary>
    internal static (List<ZipEntryInfo> Changed, List<string> Removed) SelectChanged(
        IReadOnlyList<ZipEntryInfo> entries, string target, IReadOnlyList<ManifestEntry>? manifest)
    {
        var known = manifest?
            .Where(m => IsSafeRelativePath(m.Name))
            .GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var changed = new ConcurrentBag<ZipEntryInfo>();
        Parallel.ForEach(entries, new ParallelOptions { MaxDegreeOfParallelism = 4 }, entry =>
        {
            var local = Path.Combine(target, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            var info = new FileInfo(local);
            if (!info.Exists || info.Length != entry.Size) { changed.Add(entry); return; }
            // the manifest remembers the installed file's CRC: no need to hash 194 MB again,
            // the size check above already caught a replaced/truncated file
            if (known != null && known.TryGetValue(entry.RelativePath, out var was))
            {
                if (was.Size == entry.Size && was.Crc == entry.Crc) return;
                changed.Add(entry);   // the installed file is the manifest's, and it differs
                return;
            }
            try
            {
                using var stream = File.OpenRead(local);
                if (Crc32(stream) != entry.Crc) changed.Add(entry);
            }
            catch { changed.Add(entry); }   // unreadable counts as changed; the swap will surface real errors
        });

        var removed = new List<string>();
        if (known != null)
        {
            var present = entries.Select(e => e.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            removed = known.Keys
                .Where(name => !present.Contains(name)
                               && !name.Equals(ManifestFileName, StringComparison.OrdinalIgnoreCase)
                               && File.Exists(Path.Combine(target, name.Replace('/', Path.DirectorySeparatorChar))))
                .ToList();
        }
        return (changed.OrderBy(e => e.LocalHeaderOffset).ToList(), removed);
    }

    // ------------------------------------------------------------------ download

    /// <summary>
    /// Download only the changed entries of the release zip into a staging folder.
    /// Progress is 0..1 of the bytes this route actually has to fetch (tail + central
    /// directory + changed entries), not of the whole zip.
    /// </summary>
    public static async Task<DeltaResult> DownloadAsync(RangeFetch fetch, long zipSize, string target,
                                                        IProgress<double>? progress, CancellationToken ct = default)
    {
        if (zipSize <= 0) throw new DeltaFallbackException("the release does not say the zip size");

        long downloaded = 0;
        long totalEstimate = 0;
        void Report()
        {
            if (totalEstimate > 0) progress?.Report(Math.Clamp((double)downloaded / totalEstimate, 0, 1));
        }
        async Task<byte[]> CountingFetch(long offset, long length, CancellationToken token)
        {
            var bytes = await fetch(offset, length, token);
            if (bytes.LongLength != length)
                throw new DeltaFallbackException("a range answer had the wrong length");
            Interlocked.Add(ref downloaded, bytes.LongLength);
            Report();
            return bytes;
        }

        // the tail: EOCD is at most 22 + 65535 bytes of comment
        long tailLength = Math.Min(zipSize, 22 + 65535 + 1024);
        var tail = await CountingFetch(zipSize - tailLength, tailLength, ct);
        var (cdOffset, cdSize, count) = ParseEndOfCentralDirectory(tail, zipSize);

        byte[] cd;
        long tailStart = zipSize - tailLength;
        if (cdOffset >= tailStart && cdOffset + cdSize <= zipSize)
            cd = tail.AsSpan((int)(cdOffset - tailStart), (int)cdSize).ToArray();
        else
            cd = await CountingFetch(cdOffset, cdSize, ct);

        var entries = Normalize(ParseCentralDirectory(cd, count));
        if (!entries.Any(e => e.RelativePath is "Lagoon" or "LagoonLinux" or "lagoon"
                || e.RelativePath.Equals("Lagoon.exe", StringComparison.OrdinalIgnoreCase)))
            throw new DeltaFallbackException("the update archive has no Lagoon binary");

        var (changed, removed) = SelectChanged(entries, target, ReadManifest(target));
        if (changed.Count == 0)
            throw new DeltaFallbackException("nothing differs from the installed version");

        long changedBytes = changed.Sum(e => e.CompressedSize + 30 + Encoding.UTF8.GetByteCount(e.Name) + LocalHeaderAllowance);
        // most of the zip changed (a runtime bump): the plain full download with its SHA-256
        // check is then just as fast and better verified
        if (changedBytes > zipSize * 7 / 10)
            throw new DeltaFallbackException("most of the zip changed; the full download is the better route");

        totalEstimate = downloaded + changedBytes;
        Report();

        var staging = Path.Combine(Path.GetTempPath(), "Lagoon-update-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(staging);
        try
        {
            using var gate = new SemaphoreSlim(4);
            var tasks = changed.Select(async entry =>
            {
                await gate.WaitAsync(ct);
                try { await DownloadEntryAsync(CountingFetch, zipSize, entry, staging, ct); }
                finally { gate.Release(); }
            });
            await Task.WhenAll(tasks);
        }
        catch
        {
            try { Directory.Delete(staging, recursive: true); } catch { /* temp leftovers are fine */ }
            throw;
        }
        progress?.Report(1);
        return new DeltaResult(staging, removed, entries, downloaded, changed.Count);
    }

    private static async Task DownloadEntryAsync(RangeFetch fetch, long zipSize, ZipEntryInfo entry,
                                                 string staging, CancellationToken ct)
    {
        // local header (30 bytes + name + extra) sits right before the compressed data;
        // fetch it together with the data, with room for the extra field
        long guess = 30 + Encoding.UTF8.GetByteCount(entry.Name) + LocalHeaderAllowance + entry.CompressedSize;
        long length = Math.Min(guess, zipSize - entry.LocalHeaderOffset);
        if (length <= 0) throw new DeltaFallbackException("entry points outside the zip");
        var buffer = await fetch(entry.LocalHeaderOffset, length, ct);
        if (buffer.Length < 30 || BitConverter.ToUInt32(buffer, 0) != 0x04034b50)
            throw new DeltaFallbackException("broken local header in the zip");
        int nameLength = BitConverter.ToUInt16(buffer, 26);
        int extraLength = BitConverter.ToUInt16(buffer, 28);
        if (30 + nameLength > buffer.Length)
            throw new DeltaFallbackException("broken local header in the zip");
        string localName = Encoding.UTF8.GetString(buffer, 30, nameLength).Replace('\\', '/');
        if (!localName.Equals(entry.Name, StringComparison.Ordinal))
            throw new DeltaFallbackException("local header and central directory disagree");

        long dataStart = 30L + nameLength + extraLength;
        byte[] compressed;
        if (dataStart + entry.CompressedSize <= buffer.LongLength)
            compressed = buffer.AsSpan((int)dataStart, (int)entry.CompressedSize).ToArray();
        else   // an extra field bigger than the allowance: fetch the data exactly
            compressed = await fetch(entry.LocalHeaderOffset + dataStart, entry.CompressedSize, ct);

        var dest = Path.Combine(staging, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        await using (var file = File.Create(dest))
        {
            if (entry.Method == 0)
            {
                await file.WriteAsync(compressed, ct);
            }
            else
            {
                try
                {
                    using var deflate = new DeflateStream(new MemoryStream(compressed), CompressionMode.Decompress);
                    var buf = new byte[81920];
                    long written = 0;
                    int n;
                    while ((n = await deflate.ReadAsync(buf, ct)) > 0)
                    {
                        written += n;
                        if (written > entry.Size)
                            throw new DeltaFallbackException("an entry unpacks larger than the directory says");
                        await file.WriteAsync(buf.AsMemory(0, n), ct);
                    }
                }
                catch (InvalidDataException ex)
                {
                    throw new DeltaFallbackException("a downloaded entry does not unpack: " + ex.Message);
                }
            }
        }
        // every downloaded file must match the central directory exactly
        var info = new FileInfo(dest);
        if (info.Length != entry.Size)
            throw new DeltaFallbackException("a downloaded entry has the wrong size");
        await using var check = File.OpenRead(dest);
        if (Crc32(check) != entry.Crc)
            throw new DeltaFallbackException("a downloaded entry failed its CRC check");
    }
}

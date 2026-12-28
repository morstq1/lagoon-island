using System.Buffers;
using System.IO;
using System.Runtime.InteropServices;

namespace Lagoon.Services;

/// <summary>Stages a bounded download privately by name, then publishes it without replacing an existing file.</summary>
internal static class ReceivedFile
{
    internal static async Task<string> SaveAsync(Stream source, string folder, string name, long maximumBytes,
        long? expectedBytes, CancellationToken cancellationToken)
    {
        if (maximumBytes < 0 || expectedBytes is < 0 || expectedBytes > maximumBytes)
            throw new InvalidDataException("Invalid download size.");
        if (name.Length == 0 || name is "." or ".." || name.Contains('/') || name.Contains('\\') || Path.IsPathRooted(name))
            throw new ArgumentException("Expected a single file name.", nameof(name));

        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, $".lagoon-{Guid.NewGuid():N}.part");
        bool ownsTemporary = false;
        int bufferSize = 64 * 1024;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, bufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                ownsTemporary = true;
                long total = 0, limit = expectedBytes ?? maximumBytes;
                int count;
                while ((count = await source.ReadAsync(buffer.AsMemory(0, bufferSize), cancellationToken)) > 0)
                {
                    if (count > limit - total) throw new InvalidDataException("Download exceeds its allowed size.");
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                    total += count;
                }
                if (expectedBytes is long expected && total != expected)
                    throw new InvalidDataException("Download ended before the expected size.");
                await output.FlushAsync(cancellationToken);
            }

            var stem = Path.GetFileNameWithoutExtension(name);
            var extension = Path.GetExtension(name);
            for (int i = 1; i <= 10_000; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string destination = Path.Combine(folder, i == 1 ? name : $"{stem} ({i}){extension}");
                try
                {
                    if (!Publish(temporary, destination)) continue;
                    ownsTemporary = false;
                    return destination;
                }
                catch (IOException) when (File.Exists(destination) || Directory.Exists(destination))
                {
                    // Another transfer (or another application) owns this name. Keep both files.
                }
            }
            throw new IOException("Unable to find a free download name.");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            if (ownsTemporary)
            {
                try { File.Delete(temporary); }
                catch (IOException) { /* preserve the original error */ }
                catch (UnauthorizedAccessException) { /* preserve the original error */ }
            }
        }
    }

    private static bool Publish(string source, string destination)
    {
        if (!OperatingSystem.IsLinux())
        {
            File.Move(source, destination, overwrite: false);
            return true;
        }

        // File.Move's Unix fallback can become a check followed by a replacing rename
        // on filesystems where its hard-link attempt fails. Require atomic NOREPLACE.
        if (RenameNoReplace(-100, source, -100, destination, 1) == 0) return true;
        int error = Marshal.GetLastPInvokeError();
        if (error == 17) return false; // Linux EEXIST
        if (error is 38 or 22)   // ENOSYS/EINVAL: old kernel or a filesystem without RENAME_NOREPLACE
        {
            try { File.Move(source, destination, overwrite: false); return true; }
            catch (IOException) when (File.Exists(destination) || Directory.Exists(destination)) { return false; }
        }
        throw new IOException("Unable to publish the received file.", new System.ComponentModel.Win32Exception(error));
    }

    [DllImport("libc", EntryPoint = "renameat2", SetLastError = true)]
    private static extern int RenameNoReplace(int oldDirectory,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string source, int newDirectory,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination, uint flags);
}

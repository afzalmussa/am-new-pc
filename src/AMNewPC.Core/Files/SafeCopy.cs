using System.Security.Cryptography;

namespace AMNewPC.Core.Files;

/// <summary>
/// Copies one file without ever replacing anything, working out its fingerprint (SHA-256) as it goes.
/// Used both for backing up and for unpacking.
/// </summary>
public static class SafeCopy
{
    private const int BufferSize = 1024 * 1024;

    // Windows error codes for a full drive, a drive that's gone (unplugged), and a file another program has open.
    private const int DiskFull = unchecked((int)0x80070070);
    private const int HandleDiskFull = unchecked((int)0x80070027);
    private const int DeviceNotReady = unchecked((int)0x80070015);
    private const int DeviceRemoved = unchecked((int)0x80070037);
    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);
    private const int FileExists = unchecked((int)0x80070050);
    private const int AlreadyExists = unchecked((int)0x800700B7);

    /// <summary>
    /// Copies <paramref name="source"/> to <paramref name="target"/>. It's written under a temporary
    /// ".partial" name first and only given its real name once it's all there, so a half-copied file
    /// never looks finished. Throws <see cref="IOException"/> if anything is already at either name.
    /// </summary>
    /// <returns>The fingerprint of what was read, as lowercase hex.</returns>
    public static string Copy(string source, string target, DateTime lastWriteUtc, CancellationToken cancellationToken) =>
        Copy(() => OpenForReading(source), target, lastWriteUtc, cancellationToken);

    /// <summary>Opens one of the person's files to read, letting other programs carry on using it.</summary>
    public static Stream OpenForReading(string path) =>
        new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, FileOptions.SequentialScan);

    /// <summary>The same, reading from a stream such as a file arriving from the old PC over the network.</summary>
    public static string Copy(Func<Stream> openSource, string target, DateTime lastWriteUtc, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var partial = target + ".partial";
        var madePartial = false;
        try
        {
            string hash;
            using (var input = openSource())
            // CreateNew: if anything is already there, stop rather than overwrite it.
            using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize))
            using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                madePartial = true;
                var buffer = new byte[BufferSize];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    sha.AppendData(buffer, 0, read);
                    output.Write(buffer, 0, read);
                }

                output.Flush(flushToDisk: true);
                hash = Convert.ToHexStringLower(sha.GetHashAndReset());
            }

            File.Move(partial, target, overwrite: false);
            madePartial = false;
            TrySetTime(target, lastWriteUtc);
            return hash;
        }
        finally
        {
            // Only tidy up a half-written copy made here. Anything that was already there is left alone.
            if (madePartial)
            {
                TryDelete(partial);
            }
        }
    }

    /// <summary>A file's fingerprint, as lowercase hex.</summary>
    public static string Hash(string path, CancellationToken cancellationToken)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.SequentialScan);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[BufferSize];
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            sha.AppendData(buffer, 0, read);
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>The drive filled up or was unplugged.</summary>
    public static bool IsDriveGone(Exception ex) =>
        ex.HResult is DiskFull or HandleDiskFull or DeviceNotReady or DeviceRemoved;

    /// <summary>Another program has the file open.</summary>
    public static bool IsInUse(Exception ex) => ex.HResult is SharingViolation or LockViolation;

    /// <summary>Something appeared at the name between checking and copying.</summary>
    public static bool IsAlreadyThere(Exception ex) => ex.HResult is FileExists or AlreadyExists || (ex is IOException && ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase));

    /// <summary>Deletes a file this app made itself, such as a copy that didn't check out. Never used on the person's own files.</summary>
    public static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void TrySetTime(string path, DateTime lastWriteUtc)
    {
        try
        {
            File.SetLastWriteTimeUtc(path, lastWriteUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            // The file is copied and checked either way. Only the date shown in File Explorer differs.
        }
    }
}

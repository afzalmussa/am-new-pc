using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AMNewPC.Core.Configuration;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Programs;

namespace AMNewPC.Core.Backup;

/// <param name="AppPath">This app's own .exe. A copy goes on the drive so it's there to open on the new PC.</param>
public sealed record BackupRequest(
    BackupDrive Drive,
    IReadOnlyList<FolderScan> Folders,
    IReadOnlyList<InstalledProgram> Programs,
    string PcName,
    string UserName,
    DateTimeOffset When,
    string? AppPath = null);

public enum BackupStage
{
    Copying,
    Checking,
    Finishing,
}

public sealed record BackupProgress(BackupStage Stage, int FilesDone, int FilesTotal, long BytesDone, long BytesTotal, string CurrentFile);

/// <param name="Reason">Why, in everyday words, from <see cref="BackupText"/>.</param>
public sealed record FileProblem(string Folder, string Path, string Reason);

public enum BackupOutcome
{
    /// <summary>Every file was copied and checked.</summary>
    Done,

    /// <summary>Finished, but some files couldn't be copied or didn't check out.</summary>
    DoneWithProblems,

    /// <summary>The person stopped it.</summary>
    Stopped,

    /// <summary>The drive filled up or was unplugged.</summary>
    DriveProblem,
}

public sealed record BackupResult(
    BackupOutcome Outcome,
    string BackupFolder,
    int FilesCopied,
    int FilesChecked,
    long BytesCopied,
    IReadOnlyList<FileProblem> Problems,
    bool DryRun);

public interface IBackupWriter
{
    Task<BackupResult> RunAsync(BackupRequest request, IProgress<BackupProgress>? progress, CancellationToken cancellationToken);
}

/// <summary>
/// Copies the chosen folders to the drive and checks every copy against the original.
/// Never changes or deletes anything on this PC, and never overwrites anything on the drive:
/// each backup goes in a new folder of its own.
/// </summary>
public sealed class BackupWriter(IAppLog log, bool dryRun) : IBackupWriter
{
    public const string BackupsFolderName = "AM New PC backups";
    public const string NotFinishedFileName = "This backup didn't finish.txt";
    public const string ReadMeFileName = "About this backup.txt";

    private const int BufferSize = 1024 * 1024;

    // Windows error codes for a full drive, and for a drive that's gone (unplugged).
    private const int DiskFull = unchecked((int)0x80070070);
    private const int HandleDiskFull = unchecked((int)0x80070027);
    private const int DeviceNotReady = unchecked((int)0x80070015);
    private const int DeviceRemoved = unchecked((int)0x80070037);
    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);

    public Task<BackupResult> RunAsync(BackupRequest request, IProgress<BackupProgress>? progress, CancellationToken cancellationToken) =>
        Task.Run(() => Run(request, progress, cancellationToken), CancellationToken.None);

    private BackupResult Run(BackupRequest request, IProgress<BackupProgress>? progress, CancellationToken cancellationToken)
    {
        var limit = request.Drive.LargestFileBytes;
        var problems = new List<FileProblem>();
        var work = new List<(FolderScan Scan, ScannedFile File)>();
        foreach (var scan in request.Folders)
        {
            foreach (var file in scan.Files)
            {
                if (limit is { } l && file.Size > l)
                {
                    problems.Add(new FileProblem(scan.Folder.Name, file.RelativePath, BackupText.ProblemTooBigForDrive));
                    continue;
                }

                work.Add((scan, file));
            }
        }

        var bytesTotal = work.Sum(w => w.File.Size);
        var destination = NewBackupFolder(request);
        log.Info($"Starting a backup of {work.Count} files ({bytesTotal} bytes) from {string.Join(", ", request.Folders.Select(f => f.Folder.Name))} to {destination}.");

        if (dryRun)
        {
            log.Info($"Test mode: would copy {work.Count} files to {destination} and check each one. Nothing was written.");
            return new BackupResult(BackupOutcome.Done, destination, work.Count, work.Count, bytesTotal, problems, DryRun: true);
        }

        try
        {
            Directory.CreateDirectory(destination);
            File.WriteAllText(Path.Combine(destination, NotFinishedFileName), BackupText.NotFinishedNote, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Error($"Couldn't make the backup folder {destination}.", ex);
            return new BackupResult(BackupOutcome.DriveProblem, destination, 0, 0, 0, problems, false);
        }

        var copied = new List<(FolderScan Scan, ScannedFile File, string Target, string Hash)>();
        long bytesDone = 0;
        var outcome = BackupOutcome.Done;

        // 1. Copy, working out each original's fingerprint as it's read.
        for (var i = 0; i < work.Count; i++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                outcome = BackupOutcome.Stopped;
                break;
            }

            var (scan, file) = work[i];
            progress?.Report(new BackupProgress(BackupStage.Copying, i, work.Count, bytesDone, bytesTotal, file.RelativePath));
            var target = Path.Combine(destination, scan.Folder.Name, file.RelativePath);

            try
            {
                var hash = CopyFile(file.FullPath, target, file.LastWriteUtc, cancellationToken);
                copied.Add((scan, file, target, hash));
                bytesDone += file.Size;
            }
            catch (OperationCanceledException)
            {
                outcome = BackupOutcome.Stopped;
                break;
            }
            catch (Exception ex) when (IsDriveGone(ex))
            {
                log.Error($"The drive stopped working while copying {file.FullPath}.", ex);
                outcome = BackupOutcome.DriveProblem;
                break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.Warning($"Couldn't copy {file.FullPath}: {ex.Message}");
                problems.Add(new FileProblem(scan.Folder.Name, file.RelativePath, ReasonFor(ex)));
            }
        }

        // 2. Read every copy back from the drive and compare it with the original's fingerprint.
        var checkedOk = new List<ManifestFile>();
        if (outcome is BackupOutcome.Done)
        {
            for (var i = 0; i < copied.Count; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    outcome = BackupOutcome.Stopped;
                    break;
                }

                var (scan, file, target, hash) = copied[i];
                progress?.Report(new BackupProgress(BackupStage.Checking, i, copied.Count, 0, 0, file.RelativePath));
                try
                {
                    var info = new FileInfo(target);
                    if (info.Length != file.Size || HashFile(target, cancellationToken) != hash)
                    {
                        log.Warning($"The copy of {file.FullPath} at {target} didn't match the original.");
                        problems.Add(new FileProblem(scan.Folder.Name, file.RelativePath, BackupText.ProblemDidNotMatch));
                        continue;
                    }

                    checkedOk.Add(new ManifestFile(scan.Folder.Name, file.RelativePath, file.Size, hash, file.LastWriteUtc));
                }
                catch (OperationCanceledException)
                {
                    outcome = BackupOutcome.Stopped;
                    break;
                }
                catch (Exception ex) when (IsDriveGone(ex))
                {
                    log.Error($"The drive stopped working while checking {target}.", ex);
                    outcome = BackupOutcome.DriveProblem;
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    log.Warning($"Couldn't read back {target}: {ex.Message}");
                    problems.Add(new FileProblem(scan.Folder.Name, file.RelativePath, BackupText.ProblemDidNotMatch));
                }
            }
        }

        // 3. The details file, the programs list, a note about the backup and a copy of the app.
        progress?.Report(new BackupProgress(BackupStage.Finishing, copied.Count, copied.Count, bytesDone, bytesTotal, ""));
        var complete = outcome is BackupOutcome.Done;
        if (outcome is not BackupOutcome.DriveProblem)
        {
            try
            {
                WriteExtras(request, destination, checkedOk, complete);
                if (complete)
                {
                    File.Delete(Path.Combine(destination, NotFinishedFileName));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.Error("Couldn't save the backup's details file.", ex);
                outcome = IsDriveGone(ex) ? BackupOutcome.DriveProblem : BackupOutcome.DoneWithProblems;
                problems.Add(new FileProblem("", BackupManifest.FileName, BackupText.ProblemDetailsFile));
            }
        }

        if (outcome is BackupOutcome.Done && problems.Count > 0)
        {
            outcome = BackupOutcome.DoneWithProblems;
        }

        log.Info($"Backup to {destination} ended: {outcome}. Copied {copied.Count} files, checked {checkedOk.Count}, problems with {problems.Count}.");
        foreach (var problem in problems)
        {
            log.Info($"Not in the backup: {problem.Folder}\\{problem.Path}. {problem.Reason}");
        }

        return new BackupResult(outcome, destination, copied.Count, checkedOk.Count, bytesDone, problems, false);
    }

    /// <returns>The original's fingerprint.</returns>
    internal static string CopyFile(string source, string target, DateTime lastWriteUtc, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var partial = target + ".partial";
        var madePartial = false;
        try
        {
            string hash;
            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, FileOptions.SequentialScan))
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
            TrySetTime(target, lastWriteUtc);
            return hash;
        }
        catch
        {
            // Only tidy up a half-written copy this backup made. Anything that was already there is left alone.
            if (madePartial)
            {
                TryDelete(partial);
            }

            throw;
        }
    }

    internal static string HashFile(string path, CancellationToken cancellationToken)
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

    private void WriteExtras(BackupRequest request, string destination, IReadOnlyList<ManifestFile> files, bool complete)
    {
        var manifest = new BackupManifest
        {
            AppVersion = AppInfo.Version,
            Created = request.When,
            PcName = request.PcName,
            UserName = request.UserName,
            Complete = complete,
            Folders = request.Folders.Select(f => new ManifestFolder(f.Folder.Kind, f.Folder.Name, f.Folder.Path)).ToList(),
            Files = files,
            Programs = request.Programs,
        };
        File.WriteAllText(Path.Combine(destination, BackupManifest.FileName), manifest.ToJson(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(destination, ProgramListPage.FileName), ProgramListPage.Build(request.Programs, request.PcName, request.When), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(destination, ReadMeFileName), BackupText.ReadMe(request.PcName, request.When), Encoding.UTF8);

        if (request.AppPath is { } app && File.Exists(app))
        {
            var copy = Path.Combine(Path.GetDirectoryName(destination)!, Path.GetFileName(app));
            if (!string.Equals(Path.GetFullPath(app), Path.GetFullPath(copy), StringComparison.OrdinalIgnoreCase) && !File.Exists(copy))
            {
                try
                {
                    File.Copy(app, copy, overwrite: false);
                    log.Info($"Put a copy of the app at {copy}, ready to open on the new PC.");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Nice to have, not part of the backup itself.
                    log.Warning($"Couldn't put a copy of the app on the drive: {ex.Message}");
                }
            }
        }
    }

    /// <summary>A new folder for each backup, such as "E:\AM New PC backups\KITCHEN-PC 2026-12-27 1530". Never an existing one.</summary>
    internal static string NewBackupFolder(BackupRequest request)
    {
        var parent = Path.Combine(request.Drive.Root, BackupsFolderName);
        var name = SafeName($"{request.PcName} {request.When.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture)}");
        var candidate = Path.Combine(parent, name);
        for (var n = 2; Directory.Exists(candidate) || File.Exists(candidate); n++)
        {
            candidate = Path.Combine(parent, $"{name} ({n})");
        }

        return candidate;
    }

    internal static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '-' : c).ToArray()).Trim(' ', '.');
        return cleaned.Length == 0 ? "Backup" : cleaned;
    }

    internal static string ReasonFor(Exception ex) => ex switch
    {
        UnauthorizedAccessException => BackupText.ProblemNotAllowed,
        FileNotFoundException or DirectoryNotFoundException => BackupText.ProblemGone,
        PathTooLongException => BackupText.ProblemNameTooLong,
        IOException io when io.HResult is SharingViolation or LockViolation => BackupText.ProblemInUse,
        _ => BackupText.ProblemCouldNotCopy,
    };

    private static bool IsDriveGone(Exception ex) =>
        ex.HResult is DiskFull or HandleDiskFull or DeviceNotReady or DeviceRemoved;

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

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}

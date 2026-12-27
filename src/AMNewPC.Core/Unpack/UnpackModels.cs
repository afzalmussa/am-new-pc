using AMNewPC.Core.Backup;

namespace AMNewPC.Core.Unpack;

/// <summary>A backup found on a drive.</summary>
/// <param name="Folder">The backup's own folder, such as "E:\AM New PC backups\KITCHEN-PC 2026-12-27 1530".</param>
public sealed record FoundBackup(string Folder, BackupManifest Manifest)
{
    public long TotalBytes => Manifest.Files.Sum(f => f.Size);

    public int FileCount => Manifest.Files.Count;
}

/// <summary>A backup folder that can't be used, so the person can be told why.</summary>
public sealed record UnusableBackup(string Folder, UnusableReason Reason);

public enum UnusableReason
{
    /// <summary>It was stopped before it finished.</summary>
    NotFinished,

    /// <summary>Its details file is missing or can't be read.</summary>
    NoDetails,

    /// <summary>Made by a newer version of AM New PC.</summary>
    TooNew,
}

public sealed record BackupSearch(IReadOnlyList<FoundBackup> Backups, IReadOnlyList<UnusableBackup> Unusable);

public enum UnpackAction
{
    /// <summary>Copied to the same place it was on the old PC.</summary>
    Copy,

    /// <summary>A different file already has that name here, so it's copied with "(from old PC)" added to its name.</summary>
    CopyRenamed,

    /// <summary>The very same file is already here, for example from an earlier unpack, so it's left as it is.</summary>
    AlreadyThere,
}

/// <param name="Source">Where it is in the backup.</param>
/// <param name="Target">Where it will go on this PC.</param>
public sealed record UnpackItem(ManifestFile File, string Source, string Target, UnpackAction Action);

/// <summary>Where one of the backup's folders goes on this PC.</summary>
/// <param name="PartTargets">
/// For a folder whose parts go to different places, such as Game saves: where each folder inside it goes,
/// by name. Files in a part that isn't listed go into <paramref name="TargetPath"/>.
/// </param>
public sealed record FolderDestination(ManifestFolder Folder, string? TargetPath, bool InOneDrive, IReadOnlyDictionary<string, string>? PartTargets = null);

public sealed record UnpackPlan(FoundBackup Backup, IReadOnlyList<UnpackItem> Items, IReadOnlyList<FileProblem> Problems)
{
    public IEnumerable<UnpackItem> ToCopy => Items.Where(i => i.Action != UnpackAction.AlreadyThere);

    public long BytesToCopy => ToCopy.Sum(i => i.File.Size);

    public int Renamed => Items.Count(i => i.Action == UnpackAction.CopyRenamed);

    public int AlreadyThere => Items.Count(i => i.Action == UnpackAction.AlreadyThere);
}

public enum UnpackOutcome
{
    Done,
    DoneWithProblems,
    Stopped,
    DriveProblem,
}

/// <param name="Renamed">Files given "(from old PC)" in their name, as paths on this PC.</param>
public sealed record UnpackResult(
    UnpackOutcome Outcome,
    int FilesCopied,
    long BytesCopied,
    int AlreadyThere,
    IReadOnlyList<string> Renamed,
    IReadOnlyList<FileProblem> Problems,
    bool DryRun);

public sealed record UnpackProgress(BackupStage Stage, int FilesDone, int FilesTotal, long BytesDone, long BytesTotal, string CurrentFile);

/// <summary>Free space on the drive a folder is on.</summary>
public interface IFreeSpace
{
    long? FreeBytes(string path);
}

/// <summary>Reads free space with <see cref="DriveInfo"/>, which works on any system.</summary>
public sealed class DriveFreeSpace : IFreeSpace
{
    public long? FreeBytes(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}

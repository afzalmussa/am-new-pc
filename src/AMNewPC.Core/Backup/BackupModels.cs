namespace AMNewPC.Core.Backup;

/// <summary>
/// The personal folders AM New PC knows about, then the extra things it gathers from around the PC.
/// Desktop is first because it's where most people keep things.
/// </summary>
public enum FolderKind
{
    Desktop,
    Documents,
    Pictures,
    Music,
    Videos,
    Downloads,

    /// <summary>Outlook data files (.pst), which hold email kept on the PC rather than online.</summary>
    Email,

    /// <summary>The picture on the desktop.</summary>
    Wallpaper,

    /// <summary>The Saved Games folder and Documents\My Games, where most PC games keep their saves.</summary>
    GameSaves,

    /// <summary>Web browser bookmarks, saved as files any browser can bring in.</summary>
    Bookmarks,
}

/// <summary>A folder on this PC that can be backed up.</summary>
/// <param name="Name">The everyday name shown on screen, which is also the folder's name in the backup.</param>
/// <param name="InOneDrive">
/// True if Windows keeps this folder inside OneDrive. Those files come back on the new PC by signing in
/// to OneDrive, so the folder isn't ticked to start with.
/// </param>
public sealed record SourceFolder(FolderKind Kind, string Name, string Path, bool InOneDrive);

/// <summary>Why a file or folder was left out of a backup.</summary>
public enum SkipReason
{
    /// <summary>A shortcut to a program (.lnk). It won't work on another PC; the program goes on the programs list instead.</summary>
    Shortcut,

    /// <summary>Kept only online (for example in OneDrive), with no copy on this PC to back up.</summary>
    OnlineOnly,

    /// <summary>A hidden file Windows or Office makes for itself, such as desktop.ini. Never shown to the person.</summary>
    SystemFile,

    /// <summary>Windows didn't let the app read it.</summary>
    CantRead,

    /// <summary>A folder that's really a link to somewhere else. Following it could copy things twice or loop forever.</summary>
    LinkedFolder,

    /// <summary>Bigger than the chosen drive can hold in one file (4 GB on drives formatted as FAT32).</summary>
    TooBigForDrive,
}

public sealed record SkippedItem(string Path, SkipReason Reason);

/// <param name="RelativePath">The path inside its folder, such as "Holiday\beach.jpg".</param>
public sealed record ScannedFile(string FullPath, string RelativePath, long Size, DateTime LastWriteUtc);

/// <summary>What's in one folder, ready to back up.</summary>
public sealed record FolderScan(SourceFolder Folder, IReadOnlyList<ScannedFile> Files, IReadOnlyList<SkippedItem> Skipped)
{
    public long TotalBytes { get; } = Files.Sum(f => f.Size);

    public int FileCount => Files.Count;

    /// <summary>Things left out that the person should hear about. Windows' own hidden files aren't mentioned.</summary>
    public IEnumerable<SkippedItem> WorthMentioning => Skipped.Where(s => s.Reason != SkipReason.SystemFile);
}

/// <summary>A drive the backup can be saved to, such as a USB drive.</summary>
/// <param name="Root">For example "E:\".</param>
/// <param name="Format">The file system, such as "NTFS", "exFAT" or "FAT32".</param>
public sealed record BackupDrive(string Root, string Label, long FreeBytes, long TotalBytes, string Format, bool IsRemovable)
{
    /// <summary>FAT32 can't hold a single file of 4 GB or more.</summary>
    public long? LargestFileBytes => string.Equals(Format, "FAT32", StringComparison.OrdinalIgnoreCase) || string.Equals(Format, "FAT", StringComparison.OrdinalIgnoreCase)
        ? uint.MaxValue
        : null;
}

/// <summary>Finds the personal folders of the person using the PC.</summary>
public interface IFolderSource
{
    IReadOnlyList<SourceFolder> GetFolders();
}

/// <summary>Lists drives a backup could go on. Never includes the drive Windows is on.</summary>
public interface IDriveList
{
    IReadOnlyList<BackupDrive> GetDrives();
}

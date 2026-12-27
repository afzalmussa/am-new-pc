namespace AMNewPC.Core.Backup;

/// <summary>Lists what's in a folder, ready to back up. Only reads.</summary>
public interface IFolderScanner
{
    FolderScan Scan(SourceFolder folder, CancellationToken cancellationToken = default);
}

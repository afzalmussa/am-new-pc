using AMNewPC.Core.Backup;

namespace AMNewPC.Core.Extras;

/// <summary>
/// Some extras live inside a personal folder, such as Documents\My Games. When that folder is being
/// copied too, the files are taken out of the extra so they're only copied once.
/// </summary>
public static class ScanOverlap
{
    public static FolderScan Without(FolderScan scan, IEnumerable<string> folders)
    {
        var roots = folders
            .Select(f => Path.TrimEndingDirectorySeparator(Path.GetFullPath(f)) + Path.DirectorySeparatorChar)
            .ToList();
        if (roots.Count == 0)
        {
            return scan;
        }

        var kept = scan.Files
            .Where(f => !roots.Any(root => Path.GetFullPath(f.FullPath).StartsWith(root, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        // A new scan rather than "with", so the total size is worked out again.
        return kept.Count == scan.Files.Count ? scan : new FolderScan(scan.Folder, kept, scan.Skipped);
    }
}

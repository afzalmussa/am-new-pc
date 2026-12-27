using AMNewPC.Core.Backup;
using AMNewPC.Core.Logging;
using AMNewPC.Windows.Platform;

namespace AMNewPC.Windows.Backup;

/// <summary>Finds the personal folders of the account the app is running as, wherever Windows keeps them.</summary>
public sealed class WindowsFolderSource(IAppLog log) : IFolderSource
{
    public IReadOnlyList<SourceFolder> GetFolders()
    {
        var oneDriveRoots = new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }
            .Select(Environment.GetEnvironmentVariable)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p!)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var candidates = new (FolderKind Kind, string Name, string? Path)[]
        {
            (FolderKind.Desktop, "Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            (FolderKind.Documents, "Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            (FolderKind.Pictures, "Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            (FolderKind.Music, "Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
            (FolderKind.Videos, "Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
            (FolderKind.Downloads, "Downloads", KnownFolders.Path(KnownFolders.Downloads)),
        };

        var folders = new List<SourceFolder>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (kind, name, path) in candidates)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            {
                log.Info($"No {name} folder on this PC.");
                continue;
            }

            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (!seen.Add(full))
            {
                // Two folders pointing at the same place would copy everything twice.
                log.Info($"The {name} folder is the same as another folder ({full}), so it's only listed once.");
                continue;
            }

            var inOneDrive = oneDriveRoots.Any(root => full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                                                       || string.Equals(full, root, StringComparison.OrdinalIgnoreCase));
            folders.Add(new SourceFolder(kind, name, full, inOneDrive));
        }

        log.Info($"Personal folders: {string.Join("; ", folders.Select(f => $"{f.Name} = {f.Path}{(f.InOneDrive ? " (OneDrive)" : "")}"))}.");
        return folders;
    }
}

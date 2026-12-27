using AMNewPC.Core.Backup;
using AMNewPC.Core.Extras;
using AMNewPC.Core.Files;
using AMNewPC.Core.Logging;

namespace AMNewPC.Core.Unpack;

/// <summary>Works out where each file in a backup goes. Only reads.</summary>
public interface IUnpackPlanner
{
    UnpackPlan Plan(FoundBackup backup, IReadOnlyList<FolderDestination> chosen, CancellationToken cancellationToken = default);
}

/// <summary>
/// Works out where each file in a backup goes on this PC, before anything is copied. A file never
/// replaces one that's already here: if the very same file is there it's left alone, and if a
/// different file has the name, the copy gets "(from old PC)" added to its name.
/// </summary>
public sealed class UnpackPlanner(IAppLog log) : IUnpackPlanner
{
    public const string RenameSuffix = "from old PC";

    /// <summary>Matches each of the backup's folders to the same folder on this PC.</summary>
    /// <param name="extras">Where this PC keeps the extras, such as its Saved Games folder.</param>
    public static IReadOnlyList<FolderDestination> Destinations(FoundBackup backup, IReadOnlyList<SourceFolder> here, ExtraLocations? extras = null) =>
        backup.Manifest.Folders.Select(f => Destination(f, here, extras)).ToList();

    private static FolderDestination Destination(ManifestFolder folder, IReadOnlyList<SourceFolder> here, ExtraLocations? extras)
    {
        var documents = here.FirstOrDefault(h => h.Kind == FolderKind.Documents);
        var pictures = here.FirstOrDefault(h => h.Kind == FolderKind.Pictures);
        switch (folder.Kind)
        {
            case FolderKind.Email:
                return Inside(folder, documents, "Outlook Files");
            case FolderKind.Wallpaper:
                return Inside(folder, pictures, WallpaperFolderName);
            case FolderKind.Bookmarks:
                return Inside(folder, documents, BookmarksFolderName);
            case FolderKind.GameSaves:
                var parts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (extras?.SavedGames is { Length: > 0 } savedGames)
                {
                    parts[ExtrasFinder.SavedGamesPart] = savedGames;
                }

                if (documents is not null)
                {
                    parts[ExtrasFinder.MyGamesPart] = Path.Combine(documents.Path, ExtrasFinder.MyGamesPart);
                }

                // A part with nowhere to go isn't unpacked, rather than landing somewhere games won't look.
                return parts.Count == 0
                    ? new FolderDestination(folder, null, false)
                    : new FolderDestination(folder, parts.Values.First(), false, parts);
            default:
                return here.FirstOrDefault(h => h.Kind == folder.Kind) is { } match
                    ? new FolderDestination(folder, match.Path, match.InOneDrive)
                    : new FolderDestination(folder, null, false);
        }
    }

    private static FolderDestination Inside(ManifestFolder folder, SourceFolder? parent, string name) =>
        parent is null ? new FolderDestination(folder, null, false) : new FolderDestination(folder, Path.Combine(parent.Path, name), parent.InOneDrive);

    public const string WallpaperFolderName = "Wallpaper from old PC";
    public const string BookmarksFolderName = "Bookmarks from old PC";

    public UnpackPlan Plan(FoundBackup backup, IReadOnlyList<FolderDestination> chosen, CancellationToken cancellationToken = default)
    {
        var items = new List<UnpackItem>();
        var problems = new List<FileProblem>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var destinations = chosen.Where(d => d.TargetPath is not null).ToDictionary(d => d.Folder.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var file in backup.Manifest.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!destinations.TryGetValue(file.Folder, out var destination))
            {
                continue;
            }

            var relative = file.Path.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            if (!IsInside(relative))
            {
                // The details file is only ever written by AM New PC, but a path that climbs out of its folder is never followed.
                log.Warning($"Skipped {file.Folder}\\{file.Path}: its path points outside its folder.");
                problems.Add(new FileProblem(file.Folder, file.Path, UnpackText.ProblemOddPath));
                continue;
            }

            var source = Path.Combine(backup.Folder, file.Folder, relative);
            if (!File.Exists(source))
            {
                problems.Add(new FileProblem(file.Folder, file.Path, UnpackText.ProblemMissingFromBackup));
                continue;
            }

            if (TargetFor(destination, relative) is not { } target)
            {
                problems.Add(new FileProblem(file.Folder, file.Path, UnpackText.ProblemNoFolderHere));
                continue;
            }

            var action = UnpackAction.Copy;
            if (File.Exists(target) || Directory.Exists(target) || taken.Contains(target))
            {
                if (IsSameFile(target, file, cancellationToken))
                {
                    action = UnpackAction.AlreadyThere;
                }
                else
                {
                    target = FreeName(target, taken);
                    action = UnpackAction.CopyRenamed;
                }
            }

            taken.Add(target);
            items.Add(new UnpackItem(file, source, target, action));
        }

        var plan = new UnpackPlan(backup, items, problems);
        log.Info($"Unpack plan for {backup.Folder}: {plan.ToCopy.Count()} files to copy ({plan.BytesToCopy} bytes), {plan.Renamed} renamed, " +
                 $"{plan.AlreadyThere} already here, {problems.Count} problems.");
        return plan;
    }

    /// <summary>Where a file goes. For a folder in parts, the first folder in its path says which part.</summary>
    private static string? TargetFor(FolderDestination destination, string relative)
    {
        if (destination.PartTargets is not { } parts)
        {
            return Path.Combine(destination.TargetPath!, relative);
        }

        var split = relative.IndexOf(Path.DirectorySeparatorChar);
        if (split > 0 && parts.TryGetValue(relative[..split], out var partFolder))
        {
            return Path.Combine(partFolder, relative[(split + 1)..]);
        }

        // Its part has nowhere to go on this PC.
        return null;
    }

    /// <summary>"letter.docx" becomes "letter (from old PC).docx", then "letter (from old PC 2).docx" and so on.</summary>
    internal static string FreeName(string target, ISet<string> taken)
    {
        var folder = Path.GetDirectoryName(target)!;
        var name = Path.GetFileNameWithoutExtension(target);
        var extension = Path.GetExtension(target);
        for (var n = 1; ; n++)
        {
            var suffix = n == 1 ? RenameSuffix : $"{RenameSuffix} {n}";
            var candidate = Path.Combine(folder, $"{name} ({suffix}){extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate) && !taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private static bool IsSameFile(string target, ManifestFile file, CancellationToken cancellationToken)
    {
        try
        {
            var info = new FileInfo(target);
            return info.Exists && info.Length == file.Size && SafeCopy.Hash(target, cancellationToken) == file.Sha256;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsInside(string relative) =>
        !Path.IsPathRooted(relative)
        && !relative.Split(Path.DirectorySeparatorChar).Any(part => part is ".." or "")
        && !relative.Contains(':');
}

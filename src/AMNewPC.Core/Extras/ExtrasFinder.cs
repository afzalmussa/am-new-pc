using AMNewPC.Core.Backup;
using AMNewPC.Core.Logging;

namespace AMNewPC.Core.Extras;

/// <summary>Gathers the extras to back up: Outlook email files, the wallpaper, game saves and bookmarks.</summary>
public interface IExtrasFinder
{
    /// <param name="personal">The personal folders found on this PC, used to find Documents.</param>
    IReadOnlyList<FolderScan> Find(IReadOnlyList<SourceFolder> personal, CancellationToken cancellationToken = default);
}

/// <summary>
/// Finds the extras and lists them like folders, so they're backed up, checked and unpacked the same way.
/// Only reads, apart from saving the bookmarks as files in a folder of AM New PC's own.
/// </summary>
public sealed class ExtrasFinder(IExtraLocations locations, IFolderScanner scanner, IAppLog log, string bookmarksFolder) : IExtrasFinder
{
    public const string EmailName = "Outlook email";
    public const string WallpaperName = "Wallpaper";
    public const string GameSavesName = "Game saves";
    public const string BookmarksName = "Bookmarks";

    /// <summary>The two parts of Game saves, as folders inside it.</summary>
    public const string SavedGamesPart = "Saved Games";
    public const string MyGamesPart = "My Games";

    public static readonly IReadOnlySet<FolderKind> Kinds = new HashSet<FolderKind> { FolderKind.Email, FolderKind.Wallpaper, FolderKind.GameSaves, FolderKind.Bookmarks };

    public IReadOnlyList<FolderScan> Find(IReadOnlyList<SourceFolder> personal, CancellationToken cancellationToken = default)
    {
        var where = locations.Get();
        var documents = personal.FirstOrDefault(f => f.Kind == FolderKind.Documents)?.Path;
        var found = new List<FolderScan?>
        {
            Run("email", () => Email(where, documents, cancellationToken)),
            Run("wallpaper", () => Wallpaper(where)),
            Run("game saves", () => GameSaves(where, documents, cancellationToken)),
            Run("bookmarks", () => Bookmarks(where, cancellationToken)),
        };

        return found.Where(s => s is { FileCount: > 0 }).Select(s => s!).ToList();
    }

    private FolderScan? Run(string what, Func<FolderScan?> find)
    {
        try
        {
            return find();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error($"Couldn't look for {what}.", ex);
            return null;
        }
    }

    private FolderScan? Email(ExtraLocations where, string? documents, CancellationToken cancellationToken)
    {
        // Outlook keeps .pst files in one of these two places. Its .ost files are only a copy of what's
        // online and are made again when the account is added, so they're left out.
        var places = new[]
        {
            documents is null ? null : Path.Combine(documents, "Outlook Files"),
            where.LocalAppData is null ? null : Path.Combine(where.LocalAppData, "Microsoft", "Outlook"),
        }.Where(p => p is not null && Directory.Exists(p)).Select(p => p!).ToList();

        if (places.Count == 0)
        {
            return null;
        }

        var files = new List<ScannedFile>();
        var skipped = new List<SkippedItem>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var place in places)
        {
            var scan = scanner.Scan(new SourceFolder(FolderKind.Email, EmailName, place, false), cancellationToken);
            skipped.AddRange(scan.Skipped);
            foreach (var file in scan.Files.Where(f => string.Equals(Path.GetExtension(f.FullPath), ".pst", StringComparison.OrdinalIgnoreCase)))
            {
                files.Add(file with { RelativePath = UniqueName(Path.GetFileName(file.FullPath), names) });
            }
        }

        return new FolderScan(new SourceFolder(FolderKind.Email, EmailName, places[0], false), files, skipped);
    }

    private FolderScan? Wallpaper(ExtraLocations where)
    {
        var setting = where.WallpaperSetting?.Trim();
        if (string.IsNullOrEmpty(setting))
        {
            log.Info("No wallpaper picture is set (a plain colour or a slideshow), so there's no wallpaper to copy.");
            return null;
        }

        if (where.WindowsFolder is { Length: > 0 } windows
            && Path.GetFullPath(setting).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(windows)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            log.Info($"The wallpaper ({setting}) came with Windows, so it isn't copied.");
            return null;
        }

        ScannedFile? file = null;
        if (File.Exists(setting))
        {
            var info = new FileInfo(setting);
            file = new ScannedFile(info.FullName, info.Name, info.Length, info.LastWriteTimeUtc);
        }
        else if (where.RoamingAppData is { } roaming && new FileInfo(Path.Combine(roaming, "Microsoft", "Windows", "Themes", "TranscodedWallpaper")) is { Exists: true } copy)
        {
            // The picture was moved or deleted, but Windows keeps its own copy of the wallpaper with no file type on the name.
            var named = Path.GetFileName(setting);
            var name = string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(named)) ? "Wallpaper" : Path.GetFileNameWithoutExtension(named);
            file = new ScannedFile(copy.FullName, name + PictureExtension(copy.FullName), copy.Length, copy.LastWriteTimeUtc);
        }

        if (file is null)
        {
            log.Info($"The wallpaper file ({setting}) isn't on this PC any more.");
            return null;
        }

        return new FolderScan(new SourceFolder(FolderKind.Wallpaper, WallpaperName, Path.GetDirectoryName(file.FullPath)!, false), [file], []);
    }

    private FolderScan? GameSaves(ExtraLocations where, string? documents, CancellationToken cancellationToken)
    {
        var parts = new[]
        {
            (Part: SavedGamesPart, Path: where.SavedGames),
            (Part: MyGamesPart, Path: documents is null ? null : Path.Combine(documents, MyGamesPart)),
        }.Where(p => p.Path is not null && Directory.Exists(p.Path)).ToList();

        if (parts.Count == 0)
        {
            return null;
        }

        var files = new List<ScannedFile>();
        var skipped = new List<SkippedItem>();
        foreach (var (part, path) in parts)
        {
            var scan = scanner.Scan(new SourceFolder(FolderKind.GameSaves, GameSavesName, path!, false), cancellationToken);
            files.AddRange(scan.Files.Select(f => f with { RelativePath = Path.Combine(part, f.RelativePath) }));
            skipped.AddRange(scan.Skipped);
        }

        return new FolderScan(new SourceFolder(FolderKind.GameSaves, GameSavesName, parts[0].Path!, false), files, skipped);
    }

    private FolderScan? Bookmarks(ExtraLocations where, CancellationToken cancellationToken)
    {
        // The folder is AM New PC's own, so last time's files are cleared out before saving new ones.
        if (Directory.Exists(bookmarksFolder))
        {
            Directory.Delete(bookmarksFolder, recursive: true);
        }

        Directory.CreateDirectory(bookmarksFolder);
        var saved = new BookmarksExporter(log).Export(where.LocalAppData, where.RoamingAppData, bookmarksFolder);
        return saved.Count == 0 ? null : scanner.Scan(new SourceFolder(FolderKind.Bookmarks, BookmarksName, bookmarksFolder, false), cancellationToken);
    }

    private static string UniqueName(string name, HashSet<string> taken)
    {
        var candidate = name;
        for (var n = 2; !taken.Add(candidate); n++)
        {
            candidate = $"{Path.GetFileNameWithoutExtension(name)} ({n}){Path.GetExtension(name)}";
        }

        return candidate;
    }

    /// <summary>Works out a picture's file type from its first few bytes.</summary>
    internal static string PictureExtension(string path)
    {
        Span<byte> head = stackalloc byte[4];
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var read = stream.Read(head);
        return read switch
        {
            >= 3 when head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF => ".jpg",
            >= 4 when head[0] == 0x89 && head[1] == (byte)'P' && head[2] == (byte)'N' && head[3] == (byte)'G' => ".png",
            >= 2 when head[0] == (byte)'B' && head[1] == (byte)'M' => ".bmp",
            _ => ".jpg",
        };
    }
}

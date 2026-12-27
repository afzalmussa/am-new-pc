using AMNewPC.Core.Logging;

namespace AMNewPC.Core.Backup;

/// <summary>
/// Lists the files in a folder and everything under it. Only reads: nothing on the PC is changed.
/// Linked folders aren't followed, so nothing is counted twice and a link that points back up can't loop.
/// </summary>
public sealed class FolderScanner(IAppLog log) : IFolderScanner
{
    // Windows marks a file this way when it's only stored online, for example in OneDrive.
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
    private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;

    private static readonly HashSet<string> SystemFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "desktop.ini",
        "thumbs.db",
        "ehthumbs.db",
        ".ds_store",
    };

    public FolderScan Scan(SourceFolder folder, CancellationToken cancellationToken = default)
    {
        var files = new List<ScannedFile>();
        var skipped = new List<SkippedItem>();
        var pending = new Stack<DirectoryInfo>();
        var root = new DirectoryInfo(folder.Path);

        if (!root.Exists)
        {
            log.Warning($"The {folder.Name} folder ({folder.Path}) doesn't exist, so there's nothing to back up from it.");
            return new FolderScan(folder, files, skipped);
        }

        pending.Push(root);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = false,
            AttributesToSkip = 0,
            ReturnSpecialDirectories = false,
        };

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();

            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = directory.EnumerateFileSystemInfos("*", options).ToList();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                log.Warning($"Couldn't look inside {directory.FullName}: {ex.Message}");
                skipped.Add(new SkippedItem(directory.FullName, SkipReason.CantRead));
                continue;
            }

            foreach (var entry in entries)
            {
                var attributes = SafeAttributes(entry);
                if (entry is DirectoryInfo subdirectory)
                {
                    if (IsOnlineOnly(attributes))
                    {
                        skipped.Add(new SkippedItem(subdirectory.FullName, SkipReason.OnlineOnly));
                    }
                    else if (attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        skipped.Add(new SkippedItem(subdirectory.FullName, SkipReason.LinkedFolder));
                    }
                    else
                    {
                        pending.Push(subdirectory);
                    }

                    continue;
                }

                if (entry is not FileInfo file)
                {
                    continue;
                }

                var reason = SkipFor(file, attributes);
                if (reason is { } r)
                {
                    skipped.Add(new SkippedItem(file.FullName, r));
                    continue;
                }

                try
                {
                    files.Add(new ScannedFile(file.FullName, Path.GetRelativePath(root.FullName, file.FullName), file.Length, file.LastWriteTimeUtc));
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    skipped.Add(new SkippedItem(file.FullName, SkipReason.CantRead));
                }
            }
        }

        files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.RelativePath, b.RelativePath));
        var scan = new FolderScan(folder, files, skipped);
        log.Info($"Looked through {folder.Name} ({folder.Path}): {scan.FileCount} files, {scan.TotalBytes} bytes. " +
                 $"Left out: {string.Join(", ", skipped.GroupBy(s => s.Reason).Select(g => $"{g.Count()} {g.Key}"))}{(skipped.Count == 0 ? "nothing" : "")}.");
        return scan;
    }

    internal static SkipReason? SkipFor(FileInfo file, FileAttributes attributes)
    {
        if (IsOnlineOnly(attributes))
        {
            return SkipReason.OnlineOnly;
        }

        var name = file.Name;
        if (SystemFileNames.Contains(name) || name.StartsWith("~$", StringComparison.Ordinal))
        {
            // "~$" files are Office's lock files for documents that are open. The document itself is copied.
            return SkipReason.SystemFile;
        }

        if (string.Equals(file.Extension, ".lnk", StringComparison.OrdinalIgnoreCase))
        {
            return SkipReason.Shortcut;
        }

        return null;
    }

    private static bool IsOnlineOnly(FileAttributes attributes) =>
        (attributes & (RecallOnDataAccess | RecallOnOpen | FileAttributes.Offline)) != 0;

    private static FileAttributes SafeAttributes(FileSystemInfo entry)
    {
        try
        {
            return entry.Attributes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}

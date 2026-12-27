using AMNewPC.Core.Backup;
using AMNewPC.Core.Logging;

namespace AMNewPC.Core.Unpack;

/// <summary>Finds AM New PC backups on drives.</summary>
public interface IBackupFinder
{
    BackupSearch Find(IEnumerable<string> driveRoots);
}

/// <summary>Finds AM New PC backups on the drives that are plugged in. Only reads.</summary>
public sealed class BackupFinder(IAppLog log) : IBackupFinder
{
    /// <summary>The newest details file layout this version understands.</summary>
    internal const int NewestFormat = 1;

    public BackupSearch Find(IEnumerable<string> driveRoots)
    {
        var found = new List<FoundBackup>();
        var unusable = new List<UnusableBackup>();

        foreach (var root in driveRoots)
        {
            var parent = Path.Combine(root, BackupWriter.BackupsFolderName);
            IEnumerable<string> folders;
            try
            {
                if (!Directory.Exists(parent))
                {
                    continue;
                }

                folders = Directory.EnumerateDirectories(parent).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.Warning($"Couldn't look in {parent}: {ex.Message}");
                continue;
            }

            foreach (var folder in folders)
            {
                var (backup, reason) = Read(folder);
                if (backup is not null)
                {
                    found.Add(backup);
                }
                else
                {
                    unusable.Add(new UnusableBackup(folder, reason));
                }
            }
        }

        found.Sort((a, b) => b.Manifest.Created.CompareTo(a.Manifest.Created));
        log.Info($"Found {found.Count} backups{(found.Count == 0 ? "" : ": " + string.Join("; ", found.Select(b => b.Folder)))}. " +
                 $"{unusable.Count} couldn't be used{(unusable.Count == 0 ? "" : ": " + string.Join("; ", unusable.Select(u => $"{u.Folder} ({u.Reason})")))}.");
        return new BackupSearch(found, unusable);
    }

    internal (FoundBackup? Backup, UnusableReason Reason) Read(string folder)
    {
        var details = Path.Combine(folder, BackupManifest.FileName);
        if (File.Exists(Path.Combine(folder, BackupWriter.NotFinishedFileName)))
        {
            return (null, UnusableReason.NotFinished);
        }

        try
        {
            var manifest = BackupManifest.FromJson(File.ReadAllText(details));
            if (manifest is null)
            {
                return (null, UnusableReason.NoDetails);
            }

            if (manifest.FormatVersion > NewestFormat)
            {
                return (null, UnusableReason.TooNew);
            }

            return manifest.Complete ? (new FoundBackup(folder, manifest), default) : (null, UnusableReason.NotFinished);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or NotSupportedException)
        {
            log.Warning($"Couldn't read the details of the backup in {folder}: {ex.Message}");
            return (null, UnusableReason.NoDetails);
        }
    }
}

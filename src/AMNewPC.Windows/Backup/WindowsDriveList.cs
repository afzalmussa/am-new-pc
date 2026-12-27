using AMNewPC.Core.Backup;
using AMNewPC.Core.Logging;

namespace AMNewPC.Windows.Backup;

/// <summary>
/// USB drives, external hard drives and any other drive that isn't the one Windows is on.
/// Network drives and CD or DVD drives aren't offered.
/// </summary>
public sealed class WindowsDriveList(IAppLog log) : IDriveList
{
    public IReadOnlyList<BackupDrive> GetDrives()
    {
        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        var drives = new List<BackupDrive>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady
                    || drive.DriveType is not (DriveType.Removable or DriveType.Fixed)
                    || string.Equals(drive.RootDirectory.FullName, systemRoot, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var removable = drive.DriveType == DriveType.Removable;
                var label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                    ? removable ? "USB drive" : "Drive"
                    : drive.VolumeLabel.Trim();
                drives.Add(new BackupDrive(drive.RootDirectory.FullName, label, drive.AvailableFreeSpace, drive.TotalSize, drive.DriveFormat, removable));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.Warning($"Couldn't read drive {drive.Name}: {ex.Message}");
            }
        }

        log.Info(drives.Count == 0
            ? "No drives found to save a backup to."
            : $"Drives found: {string.Join("; ", drives.Select(d => $"{d.Root} {d.Label} {d.Format} {(d.IsRemovable ? "removable" : "fixed")}, {d.FreeBytes} free"))}.");
        return drives;
    }
}

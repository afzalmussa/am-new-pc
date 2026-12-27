using System.Text.Json;
using System.Text.Json.Serialization;
using AMNewPC.Core.Devices;
using AMNewPC.Core.Programs;

namespace AMNewPC.Core.Backup;

/// <summary>
/// The backup's details file. It lists every file with its size and fingerprint (SHA-256), so the
/// backup can be checked now and again when it's unpacked on the new PC, plus the programs list.
/// </summary>
public sealed record BackupManifest
{
    public const string FileName = "backup-details.json";

    /// <summary>Changes if the layout of this file ever changes, so older and newer versions can tell.</summary>
    public int FormatVersion { get; init; } = 1;

    public required string AppVersion { get; init; }

    public required DateTimeOffset Created { get; init; }

    public required string PcName { get; init; }

    public required string UserName { get; init; }

    /// <summary>False if the backup was stopped before it finished.</summary>
    public required bool Complete { get; init; }

    public required IReadOnlyList<ManifestFolder> Folders { get; init; }

    public required IReadOnlyList<ManifestFile> Files { get; init; }

    public required IReadOnlyList<InstalledProgram> Programs { get; init; }

    /// <summary>The old PC's printers, so the new PC can be set up the same. Missing in backups before version 0.5.</summary>
    public IReadOnlyList<SavedPrinter>? Printers { get; init; }

    /// <summary>The names of Bluetooth devices paired with the old PC. Missing in backups before version 0.5.</summary>
    public IReadOnlyList<string>? BluetoothDevices { get; init; }

    /// <summary>
    /// The exact winget ids of the old PC's programs, as winget itself matched them, so they can be
    /// reinstalled without guessing from names. Missing in backups before version 0.7, and when the old PC
    /// hasn't got winget.
    /// </summary>
    public IReadOnlyList<string>? WingetPackages { get; init; }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static BackupManifest? FromJson(string json) => JsonSerializer.Deserialize<BackupManifest>(json, JsonOptions);
}

/// <param name="Name">The folder's name inside the backup, such as "Desktop".</param>
/// <param name="OriginalPath">Where it was on the old PC.</param>
public sealed record ManifestFolder(FolderKind Kind, string Name, string OriginalPath);

/// <param name="Folder">The <see cref="ManifestFolder.Name"/> it belongs to.</param>
/// <param name="Path">Its path inside that folder.</param>
/// <param name="Sha256">The file's fingerprint, as lowercase hex.</param>
public sealed record ManifestFile(string Folder, string Path, long Size, string Sha256, DateTime LastWriteUtc);

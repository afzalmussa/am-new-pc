using AMNewPC.Core.Backup;
using AMNewPC.Core.Extras;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Platform;
using AMNewPC.Core.Programs;
using AMNewPC.Services;
using AMNewPC.ViewModels;

namespace AMNewPC.UI.Tests;

internal sealed class MemoryLog : IAppLog
{
    public List<string> Lines { get; } = [];

    public string LogDirectory => "logs";

    public string CurrentLogFile => Path.Combine(LogDirectory, "newpc-2026-12-27.log");

    public void Write(LogLevel level, string message, Exception? exception = null) => Lines.Add(message);
}

internal sealed class FakeDialogs : IDialogService
{
    public bool Answer { get; set; } = true;

    public List<string> Asked { get; } = [];

    public List<string> Messages { get; } = [];

    public void ShowMessage(string title, string message) => Messages.Add(message);

    public bool Confirm(string heading, string body, string yesText, string noText)
    {
        Asked.Add(body);
        return Answer;
    }
}

internal sealed class FakeShell : IShell
{
    public List<string> Opened { get; } = [];

    public void OpenFolder(string path) => Opened.Add(path);

    public void OpenFile(string path) => Opened.Add(path);

    public void OpenWebsite(string address) => Opened.Add(address);
}

internal sealed class FakeFolders(params SourceFolder[] folders) : IFolderSource
{
    public IReadOnlyList<SourceFolder> GetFolders() => folders;
}

/// <summary>Pretends each folder holds the files given for it.</summary>
internal sealed class FakeScanner(Dictionary<string, long[]> sizes) : IFolderScanner
{
    public FolderScan Scan(SourceFolder folder, CancellationToken cancellationToken = default) =>
        new(folder,
            sizes.GetValueOrDefault(folder.Name, []).Select((size, i) => new ScannedFile($@"{folder.Path}\f{i}", $"f{i}", size, DateTime.UtcNow)).ToList(),
            folder.Name == "Desktop" ? [new SkippedItem(@"C:\Users\Jo\Desktop\Word.lnk", SkipReason.Shortcut)] : []);
}

internal sealed class FakeDrives : IDriveList
{
    public List<BackupDrive> Drives { get; } = [];

    public IReadOnlyList<BackupDrive> GetDrives() => Drives.ToList();
}

internal sealed class FakePrograms : IInstalledPrograms
{
    public IReadOnlyList<InstalledProgram> Read() =>
    [
        new("Mozilla Firefox", "Mozilla", "146.0", ProgramKind.App),
        new("Spotify", "Spotify AB", "1.2", ProgramKind.App),
        new("Microsoft Visual C++ 2015-2022 Redistributable", "Microsoft", "14.4", ProgramKind.BehindTheScenes),
    ];
}

internal sealed class FakeWriter : IBackupWriter
{
    public BackupRequest? Request { get; private set; }

    public BackupOutcome Outcome { get; set; } = BackupOutcome.Done;

    public TaskCompletionSource? Gate { get; set; }

    public async Task<BackupResult> RunAsync(BackupRequest request, IProgress<BackupProgress>? progress, CancellationToken cancellationToken)
    {
        Request = request;
        progress?.Report(new BackupProgress(BackupStage.Copying, 0, 2, 0, 100, "f0"));
        if (Gate is not null)
        {
            await Gate.Task;
        }

        var outcome = cancellationToken.IsCancellationRequested ? BackupOutcome.Stopped : Outcome;
        IReadOnlyList<FileProblem> problems = outcome == BackupOutcome.DoneWithProblems
            ? [new FileProblem("Documents", "accounts.pst", BackupText.ProblemInUse)]
            : [];
        return new BackupResult(outcome, Path.GetTempPath(), 2, 2, 100, problems, false);
    }
}

internal sealed class FakeExtras(params FolderScan[] scans) : IExtrasFinder
{
    public IReadOnlyList<FolderScan> Find(IReadOnlyList<SourceFolder> personal, CancellationToken cancellationToken = default) => scans;
}

internal sealed class FakeExtraLocations(ExtraLocations? locations = null) : IExtraLocations
{
    public ExtraLocations Get() => locations ?? new ExtraLocations(null, null, null, null, null);
}

internal static class Samples
{
    public const long GB = 1024L * 1024 * 1024;

    public static readonly SourceFolder Desktop = new(FolderKind.Desktop, "Desktop", @"C:\Users\Jo\Desktop", false);
    public static readonly SourceFolder Documents = new(FolderKind.Documents, "Documents", @"C:\Users\Jo\OneDrive\Documents", true);
    public static readonly SourceFolder Pictures = new(FolderKind.Pictures, "Pictures", @"C:\Users\Jo\Pictures", false);

    public static BackupDrive Usb(long free = 32 * GB, string format = "exFAT", string root = @"E:\") => new(root, "SANDISK", free, 64 * GB, format, true);

    public static (BackupViewModel Model, FakeDrives Drives, FakeWriter Writer, FakeDialogs Dialogs, FakeShell Shell) Backup(bool dryRun = false, FakeExtras? extras = null)
    {
        var drives = new FakeDrives();
        var writer = new FakeWriter();
        var dialogs = new FakeDialogs();
        var shell = new FakeShell();
        var model = new BackupViewModel(
            new BackupServices(
                new FakeFolders(Desktop, Documents, Pictures),
                new FakeScanner(new() { ["Desktop"] = [1000, 2000], ["Documents"] = [5000], ["Pictures"] = [3 * GB] }),
                drives,
                new FakePrograms(),
                writer,
                extras ?? new FakeExtras()),
            new BackupEnvironment("KITCHEN-PC", "jo", null, TimeProvider.System),
            dialogs,
            shell,
            new MemoryLog(),
            dryRun);
        return (model, drives, writer, dialogs, shell);
    }
}

internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "amnewpc-ui-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

internal sealed class FixedFreeSpace(long? free) : AMNewPC.Core.Unpack.IFreeSpace
{
    public long? FreeBytes(string path) => free;
}

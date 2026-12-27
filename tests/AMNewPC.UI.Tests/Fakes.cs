using AMNewPC.Core.Apps;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Devices;
using AMNewPC.Core.Extras;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Platform;
using AMNewPC.Core.Programs;
using AMNewPC.Core.Unpack;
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

    public int LicenceShown { get; private set; }

    public void ShowLicence() => LicenceShown++;

    public List<object> Shown { get; } = [];

    public void ShowSend(SendViewModel send) => Shown.Add(send);

    public void ShowReceive(ReceiveViewModel receive) => Shown.Add(receive);
}

internal sealed class FakeShell : IShell
{
    public List<string> Opened { get; } = [];

    public void OpenFolder(string path) => Opened.Add(path);

    public void OpenFile(string path) => Opened.Add(path);

    public void OpenWebsite(string address) => Opened.Add(address);

    public void OpenSettings(SettingsPage page) => Opened.Add(SettingsPages.Address(page));

    public int Awake { get; private set; }

    public IDisposable StayAwake()
    {
        Awake++;
        return new Released(() => Awake--);
    }

    private sealed class Released(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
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

internal sealed class FakeInstaller : IAppInstaller
{
    public bool Ready { get; set; } = true;

    public List<string> Installed { get; } = [];

    public Dictionary<string, InstallOutcome> Outcomes { get; } = [];

    /// <summary>Called as each app is installed, so a test can press Stop part way.</summary>
    public Action<CatalogueApp>? OnInstall { get; set; }

    public Task<bool> IsReadyAsync(CancellationToken cancellationToken = default) => Task.FromResult(Ready);

    public Task<InstallResult> InstallAsync(CatalogueApp app, CancellationToken cancellationToken = default)
    {
        Installed.Add(app.Id);
        OnInstall?.Invoke(app);
        return Task.FromResult(new InstallResult(app, Outcomes.GetValueOrDefault(app.Id, InstallOutcome.Installed)));
    }
}

internal sealed class FakeProgramsHere(params string[] names) : IInstalledPrograms
{
    public IReadOnlyList<InstalledProgram> Read() => names.Select(n => new InstalledProgram(n, null, null, ProgramKind.App)).ToList();
}

internal sealed class FakeWinget(params string[] ids) : IWingetPackages
{
    public int Asked { get; private set; }

    public Task<IReadOnlyList<string>?> InstalledAsync(CancellationToken cancellationToken = default)
    {
        Asked++;
        return Task.FromResult<IReadOnlyList<string>?>(ids);
    }
}

internal sealed class FakeFinder(params FoundBackup[] backups) : IBackupFinder
{
    public BackupSearch Find(IEnumerable<string> driveRoots) => new(backups, []);
}

internal sealed class FakeDevices : IDeviceReader
{
    public List<SavedPrinter> PrinterList { get; } = [];

    public List<string> BluetoothList { get; } = [];

    public PcMaker? PcMaker { get; set; }

    public IReadOnlyList<SavedPrinter> Printers() => PrinterList;

    public IReadOnlyList<string> BluetoothDevices() => BluetoothList;

    public PcMaker? Maker() => PcMaker;
}

internal sealed class FakeProblems(params DeviceProblem[] problems) : IDeviceProblems
{
    public IReadOnlyList<DeviceProblem> Find() => problems;
}

internal static class Samples
{
    public const long GB = 1024L * 1024 * 1024;

    public static readonly SourceFolder Desktop = new(FolderKind.Desktop, "Desktop", @"C:\Users\Jo\Desktop", false);
    public static readonly SourceFolder Documents = new(FolderKind.Documents, "Documents", @"C:\Users\Jo\OneDrive\Documents", true);
    public static readonly SourceFolder Pictures = new(FolderKind.Pictures, "Pictures", @"C:\Users\Jo\Pictures", false);

    public static FoundBackup OldPcBackup(string pcName, params string[] programs) => new(@"E:\AM New PC backups\x", new BackupManifest
    {
        AppVersion = "0.3.0",
        Created = DateTimeOffset.Now,
        PcName = pcName,
        UserName = "jo",
        Complete = true,
        Folders = [],
        Files = [],
        Programs = programs.Select(n => new InstalledProgram(n, null, null, ProgramKind.App)).ToList(),
    });

    public static AppCatalogue Catalogue => AppCatalogue.Parse("""
        { "categories": [
          { "name": "Web browsers", "apps": [
            { "id": "Google.Chrome", "name": "Google Chrome", "description": "Google's web browser.", "matches": ["^Google Chrome$"] },
            { "id": "Mozilla.Firefox", "name": "Firefox", "description": "Mozilla's web browser.", "matches": ["^Mozilla Firefox"] } ] },
          { "name": "Music and video", "apps": [
            { "id": "VideoLAN.VLC", "name": "VLC media player", "description": "Plays almost any video.", "matches": ["^VLC media player"] } ] } ] }
        """);

    public static (AppsViewModel Model, FakeInstaller Installer, FakeDialogs Dialogs, FakeShell Shell) Apps(
        FakeFinder? finder = null, FakeProgramsHere? here = null, bool dryRun = false, FakeWinget? winget = null, AMNewPC.Core.Licensing.LicenceManager? licence = null)
    {
        var installer = new FakeInstaller();
        var dialogs = new FakeDialogs();
        var shell = new FakeShell();
        var drives = new FakeDrives();
        drives.Drives.Add(Usb());
        var model = new AppsViewModel(
            new AppsServices(drives, finder ?? new FakeFinder(), here ?? new FakeProgramsHere(), installer, Catalogue, winget),
            dialogs, shell, new MemoryLog(), "NEW-PC", dryRun, licence);
        return (model, installer, dialogs, shell);
    }

    public static (SetupViewModel Model, FakeShell Shell) Setup(FakeFinder? finder = null, FakeDevices? here = null, FakeProblems? problems = null)
    {
        var shell = new FakeShell();
        var drives = new FakeDrives();
        drives.Drives.Add(Usb());
        var model = new SetupViewModel(
            new SetupServices(drives, finder ?? new FakeFinder(), here ?? new FakeDevices(), problems ?? new FakeProblems()),
            shell, new MemoryLog(), "NEW-PC");
        return (model, shell);
    }

    public static UnpackViewModel Unpack() => new(
        new UnpackServices(new FakeDrives(), new BackupFinder(new MemoryLog()), new FakeFolders(Desktop), new UnpackPlanner(new MemoryLog()),
            new UnpackWriter(new MemoryLog(), false), new FixedFreeSpace(null), new FakeExtraLocations()),
        new FakeDialogs(), new FakeShell(), new MemoryLog(), false);

    public static BackupDrive Usb(long free = 32 * GB, string format = "exFAT", string root = @"E:\") => new(root, "SANDISK", free, 64 * GB, format, true);

    public static (BackupViewModel Model, FakeDrives Drives, FakeWriter Writer, FakeDialogs Dialogs, FakeShell Shell) Backup(bool dryRun = false, FakeExtras? extras = null, FakeDevices? devices = null, FakeWinget? winget = null)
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
                extras ?? new FakeExtras(),
                devices ?? new FakeDevices(),
                winget),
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

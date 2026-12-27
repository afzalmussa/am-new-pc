using System.IO;
using System.Collections.ObjectModel;
using AMNewPC.Core.Apps;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Devices;
using AMNewPC.Core.Extras;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Platform;
using AMNewPC.Core.Programs;
using AMNewPC.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMNewPC.ViewModels;

/// <summary>Details of this PC that go into the backup.</summary>
/// <param name="AppPath">This app's .exe, copied to the drive so it's there on the new PC.</param>
public sealed record BackupEnvironment(string PcName, string UserName, string? AppPath, TimeProvider Clock);

/// <summary>The services the Back up screen uses. Real ones in the app, fakes in the tests.</summary>
public sealed record BackupServices(
    IFolderSource Folders,
    IFolderScanner Scanner,
    IDriveList Drives,
    IInstalledPrograms Programs,
    IBackupWriter Writer,
    IExtrasFinder Extras,
    IDeviceReader Devices,
    IWingetPackages? Winget = null);

public enum BackupScreen
{
    Choosing,
    Running,
    Finished,
}

/// <summary>The Back up tab: choose folders, choose a drive, confirm, copy and check, then show what happened.</summary>
public sealed partial class BackupViewModel : ObservableObject
{
    private readonly BackupServices _services;
    private readonly BackupEnvironment _environment;
    private readonly IDialogService _dialogs;
    private readonly IShell _shell;
    private readonly IAppLog _log;
    private CancellationTokenSource? _stop;
    private IReadOnlyList<InstalledProgram>? _programs;
    private IReadOnlyList<SavedPrinter>? _printers;
    private IReadOnlyList<string>? _bluetooth;
    private IReadOnlyList<string>? _wingetPackages;

    private readonly Func<BackupRequest, SendViewModel>? _sendOverNetwork;

    public BackupViewModel(BackupServices services, BackupEnvironment environment, IDialogService dialogs, IShell shell, IAppLog log, bool dryRun,
        Func<BackupRequest, SendViewModel>? sendOverNetwork = null)
    {
        _sendOverNetwork = sendOverNetwork;
        _services = services;
        _environment = environment;
        _dialogs = dialogs;
        _shell = shell;
        _log = log;
        IsDryRun = dryRun;
    }

    public bool IsDryRun { get; }

    public ObservableCollection<FolderChoiceViewModel> Folders { get; } = [];

    public ObservableCollection<DriveChoiceViewModel> Drives { get; } = [];

    public ObservableCollection<FileProblem> Problems { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChoosing), nameof(IsRunning), nameof(IsFinished))]
    private BackupScreen _screen = BackupScreen.Choosing;

    public bool IsChoosing => Screen == BackupScreen.Choosing;

    public bool IsRunning => Screen == BackupScreen.Running;

    public bool IsFinished => Screen == BackupScreen.Finished;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLooking))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(SendToNewPcCommand))]
    private int _foldersStillLooking;

    public bool IsLooking => FoldersStillLooking > 0;

    [ObservableProperty]
    private string _programsText = "Looking for your programs...";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoDrives))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private DriveChoiceViewModel? _selectedDrive;

    public bool HasNoDrives => Drives.Count == 0;

    [ObservableProperty]
    private string _planText = "";

    [ObservableProperty]
    private string _spaceText = "";

    [ObservableProperty]
    private bool _spaceIsAProblem;

    [ObservableProperty]
    private string _progressText = "";

    [ObservableProperty]
    private string _currentFile = "";

    [ObservableProperty]
    private double _progressPercent;

    [ObservableProperty]
    private string _resultHeading = "";

    [ObservableProperty]
    private string _resultBody = "";

    [ObservableProperty]
    private bool _resultIsGood;

    [ObservableProperty]
    private string? _backupFolder;

    public bool HasProblems => Problems.Count > 0;

    /// <summary>Lists the folders and drives, then looks through each folder in the background.</summary>
    public async Task LoadAsync()
    {
        Folders.Clear();
        foreach (var folder in _services.Folders.GetFolders())
        {
            Folders.Add(new FolderChoiceViewModel(folder, UpdatePlan));
        }

        RefreshDrives();
        var personal = Folders.Select(f => f.Folder).ToList();

        // One more for the extras, which are looked for once the folders are done.
        FoldersStillLooking = Folders.Count + 1;

        var programs = Task.Run(() => _services.Programs.Read());
        var winget = _services.Winget is null ? Task.FromResult<IReadOnlyList<string>?>(null) : Task.Run(() => _services.Winget.InstalledAsync());
        foreach (var folder in Folders)
        {
            try
            {
                folder.Scan = await Task.Run(() => _services.Scanner.Scan(folder.Folder));
            }
            catch (Exception ex)
            {
                _log.Error($"Couldn't look through {folder.Folder.Path}.", ex);
                folder.Scan = new FolderScan(folder.Folder, [], [new SkippedItem(folder.Folder.Path, SkipReason.CantRead)]);
            }

            FoldersStillLooking--;
            UpdatePlan();
        }

        try
        {
            foreach (var extra in await Task.Run(() => _services.Extras.Find(personal)))
            {
                Folders.Add(new FolderChoiceViewModel(extra.Folder, UpdatePlan) { Scan = extra });
            }
        }
        catch (Exception ex)
        {
            _log.Error("Couldn't look for email, wallpaper, game saves and bookmarks.", ex);
        }

        FoldersStillLooking--;
        UpdatePlan();

        try
        {
            _programs = await programs;
        }
        catch (Exception ex)
        {
            _log.Error("Couldn't read the list of installed programs.", ex);
            _programs = [];
        }

        try
        {
            (_printers, _bluetooth) = await Task.Run(() => (_services.Devices.Printers(), _services.Devices.BluetoothDevices()));
        }
        catch (Exception ex)
        {
            _log.Error("Couldn't read the printers and Bluetooth devices.", ex);
        }

        try
        {
            _wingetPackages = await winget;
        }
        catch (Exception ex)
        {
            _log.Error("Couldn't get the list of programs from Windows' installer.", ex);
            _wingetPackages = null;
        }

        var apps = _programs.Count(p => p.Kind == ProgramKind.App);
        ProgramsText = $"{BackupText.Count(apps, "program")} found. {BackupText.ProgramsNote}{BackupText.DevicesNote(_printers?.Count ?? 0, _bluetooth?.Count ?? 0)}";
    }

    [RelayCommand]
    private void RefreshDrives()
    {
        var previous = SelectedDrive?.Drive.Root;
        SelectedDrive = null;
        Drives.Clear();
        foreach (var drive in _services.Drives.GetDrives())
        {
            Drives.Add(new DriveChoiceViewModel(drive, OnDriveSelected));
        }

        // Keep the same drive chosen, or choose the only one there is.
        var keep = Drives.FirstOrDefault(d => string.Equals(d.Drive.Root, previous, StringComparison.OrdinalIgnoreCase))
                   ?? (Drives.Count == 1 ? Drives[0] : null);
        if (keep is not null)
        {
            keep.IsSelected = true;
        }

        OnPropertyChanged(nameof(HasNoDrives));
        UpdatePlan();
    }

    private void OnDriveSelected(DriveChoiceViewModel drive)
    {
        foreach (var other in Drives.Where(d => d != drive))
        {
            other.IsSelected = false;
        }

        SelectedDrive = drive;
        UpdatePlan();
    }

    /// <summary>
    /// The ticked folders. Files in an extra that sit inside a ticked folder, such as Documents\My Games
    /// when Documents is ticked, are left out of the extra so they're only copied once.
    /// </summary>
    private IEnumerable<FolderScan> ChosenScans()
    {
        var chosen = Folders.Where(f => f.IsChecked && f.Scan is not null).Select(f => f.Scan!).ToList();
        var personalPaths = chosen.Where(s => !ExtrasFinder.Kinds.Contains(s.Folder.Kind)).Select(s => s.Folder.Path).ToList();
        return chosen
            .Select(s => ExtrasFinder.Kinds.Contains(s.Folder.Kind) && s.Folder.Kind != FolderKind.Bookmarks ? ScanOverlap.Without(s, personalPaths) : s)
            .Where(s => s.FileCount > 0)
            .ToList();
    }

    private SpaceCheckResult? _space;

    private void UpdatePlan()
    {
        var scans = ChosenScans().ToList();
        var files = scans.SelectMany(s => s.Files).ToList();
        if (SelectedDrive is null || scans.Count == 0)
        {
            _space = null;
            PlanText = scans.Count == 0 ? "Tick at least one folder to copy." : "Choose a drive to save the backup to.";
            SpaceText = "";
            SpaceIsAProblem = false;
        }
        else
        {
            _space = SpaceCheck.Check(SelectedDrive.Drive, files);
            PlanText = BackupText.Plan(files.Count - _space.TooBigFiles.Count, files.Sum(f => f.Size) - _space.TooBigFiles.Sum(f => f.Size), SelectedDrive.Drive);
            SpaceText = BackupText.Space(_space);
            SpaceIsAProblem = _space.Verdict != SpaceVerdict.Fits;
        }

        StartCommand.NotifyCanExecuteChanged();
        SendToNewPcCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Sending straight to the new PC over the home network is offered.</summary>
    public bool CanSendOverNetwork => _sendOverNetwork is not null;

    private bool CanSend() => _sendOverNetwork is not null && Screen == BackupScreen.Choosing && !IsLooking && ChosenScans().Any();

    /// <summary>Sends the ticked folders to the new PC instead of a drive. The new PC needs Pro; this PC doesn't.</summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    private void SendToNewPc()
    {
        var scans = ChosenScans().ToList();
        _log.Info($"The person opened Send to my new PC with {string.Join(", ", scans.Select(s => s.Folder.Name))}.");
        var request = new BackupRequest(new BackupDrive("", "Your new PC", 0, 0, "", false), scans, _programs ?? [], _environment.PcName, _environment.UserName,
            _environment.Clock.GetLocalNow(), null, _printers, _bluetooth, _wingetPackages);
        _dialogs.ShowSend(_sendOverNetwork!(request));
    }

    private bool CanStart() =>
        Screen == BackupScreen.Choosing && !IsLooking && SelectedDrive is not null && _space is { CanStart: true } && ChosenScans().Any();

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        var drive = SelectedDrive!.Drive;
        var scans = ChosenScans().ToList();
        var space = SpaceCheck.Check(drive, scans.SelectMany(s => s.Files));
        var files = scans.Sum(s => s.FileCount) - space.TooBigFiles.Count;
        var bytes = scans.Sum(s => s.TotalBytes) - space.TooBigFiles.Sum(f => f.Size);

        if (!_dialogs.Confirm(BackupText.ConfirmHeading, BackupText.ConfirmBody(files, bytes, drive), BackupText.ConfirmYes, BackupText.ConfirmNo))
        {
            _log.Info("The person chose not to start the backup.");
            return;
        }

        _log.Info($"The person started a backup of {string.Join(", ", scans.Select(s => s.Folder.Name))} to {drive.Root}.");
        Screen = BackupScreen.Running;
        ProgressPercent = 0;
        ProgressText = "Getting ready";
        CurrentFile = "";
        _stop = new CancellationTokenSource();
        StopCommand.NotifyCanExecuteChanged();

        var progress = new Progress<BackupProgress>(p =>
        {
            ProgressText = BackupText.Progress(p);
            CurrentFile = p.CurrentFile;
            // Copying is most of the work, so it fills the bar to 80% and checking fills the rest.
            ProgressPercent = p.Stage switch
            {
                BackupStage.Copying => p.BytesTotal == 0 ? 0 : 80.0 * p.BytesDone / p.BytesTotal,
                BackupStage.Checking => p.FilesTotal == 0 ? 80 : 80 + (20.0 * p.FilesDone / p.FilesTotal),
                _ => 100,
            };
        });

        var request = new BackupRequest(drive, scans, _programs ?? [], _environment.PcName, _environment.UserName,
            _environment.Clock.GetLocalNow(), _environment.AppPath, _printers, _bluetooth, _wingetPackages);

        BackupResult result;
        try
        {
            result = await _services.Writer.RunAsync(request, progress, _stop.Token);
        }
        catch (Exception ex)
        {
            _log.Error("The backup failed unexpectedly.", ex);
            result = new BackupResult(BackupOutcome.DriveProblem, "", 0, 0, 0, [], IsDryRun);
        }
        finally
        {
            _stop.Dispose();
            _stop = null;
            StopCommand.NotifyCanExecuteChanged();
        }

        ShowResult(result);
    }

    private void ShowResult(BackupResult result)
    {
        Problems.Clear();
        foreach (var problem in result.Problems)
        {
            Problems.Add(problem);
        }

        OnPropertyChanged(nameof(HasProblems));
        ResultHeading = BackupText.ResultHeading(result.Outcome);
        ResultBody = result.DryRun ? BackupText.DryRunResult : BackupText.ResultBody(result);
        ResultIsGood = result.Outcome == BackupOutcome.Done;
        BackupFolder = !result.DryRun && Directory.Exists(result.BackupFolder) ? result.BackupFolder : null;
        OpenBackupCommand.NotifyCanExecuteChanged();
        OpenProgramsCommand.NotifyCanExecuteChanged();
        Screen = BackupScreen.Finished;
    }

    private bool CanStop() => _stop is not null;

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        _log.Info("The person asked to stop the backup.");
        ProgressText = "Stopping after this file";
        _stop?.Cancel();
    }

    private bool HasBackupFolder() => BackupFolder is not null;

    [RelayCommand(CanExecute = nameof(HasBackupFolder))]
    private void OpenBackup() => _shell.OpenFolder(BackupFolder!);

    [RelayCommand(CanExecute = nameof(HasBackupFolder))]
    private void OpenPrograms() => _shell.OpenFile(Path.Combine(BackupFolder!, ProgramListPage.FileName));

    [RelayCommand]
    private void BackUpAgain()
    {
        Screen = BackupScreen.Choosing;
        RefreshDrives();
    }
}

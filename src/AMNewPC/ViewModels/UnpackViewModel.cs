using System.Collections.ObjectModel;
using System.IO;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Extras;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Network;
using AMNewPC.Core.Platform;
using AMNewPC.Core.Programs;
using AMNewPC.Core.Unpack;
using AMNewPC.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMNewPC.ViewModels;

/// <summary>The services the Unpack screen uses. Real ones in the app, fakes in the tests.</summary>
public sealed record UnpackServices(
    IDriveList Drives,
    IBackupFinder Finder,
    IFolderSource FoldersHere,
    IUnpackPlanner Planner,
    IUnpackWriter Writer,
    IFreeSpace FreeSpace,
    IExtraLocations ExtrasHere);

public enum UnpackScreen
{
    Looking,
    Choosing,
    Running,
    Finished,
}

/// <summary>The Unpack tab: find a backup, choose folders, see what will happen, copy and check, then show the result.</summary>
public sealed partial class UnpackViewModel : ObservableObject
{
    private readonly UnpackServices _services;
    private readonly IDialogService _dialogs;
    private readonly IShell _shell;
    private readonly IAppLog _log;
    private IReadOnlyList<SourceFolder> _foldersHere = [];
    private ExtraLocations? _extrasHere;
    private CancellationTokenSource? _stop;
    private int _planVersion;

    public UnpackViewModel(UnpackServices services, IDialogService dialogs, IShell shell, IAppLog log, bool dryRun,
        Func<ReceiveViewModel>? receiveOverNetwork = null, string? receivedRoot = null)
    {
        _services = services;
        _dialogs = dialogs;
        _shell = shell;
        _log = log;
        IsDryRun = dryRun;
        _receiveOverNetwork = receiveOverNetwork;
        _receivedRoot = receivedRoot is null ? null : Path.GetFullPath(receivedRoot);
    }

    private readonly Func<ReceiveViewModel>? _receiveOverNetwork;
    private readonly string? _receivedRoot;

    public bool IsDryRun { get; }

    /// <summary>Receiving from the old PC over the home network is offered (it's part of Pro, checked in its window).</summary>
    public bool CanReceiveOverNetwork => _receiveOverNetwork is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReceivedCopy))]
    private string _receivedCopyText = "";

    /// <summary>The backup just unpacked came over the network and is still kept by the app.</summary>
    public bool HasReceivedCopy => ReceivedCopyText.Length > 0;

    private bool CanReceive() => _receiveOverNetwork is not null && Screen is UnpackScreen.Choosing or UnpackScreen.Finished;

    [RelayCommand(CanExecute = nameof(CanReceive))]
    private async Task ReceiveFromOldPcAsync()
    {
        _log.Info("The person opened Receive from my old PC.");
        var receive = _receiveOverNetwork!();
        _dialogs.ShowReceive(receive);
        var received = receive.ReceivedFolder;
        await LoadAsync();
        if (receive.UnpackNow && received is not null
            && Backups.FirstOrDefault(b => string.Equals(b.Backup.Folder, received, StringComparison.OrdinalIgnoreCase)) is { } choice)
        {
            choice.IsSelected = true;
            await PlanTask;
        }
    }

    /// <summary>True for a backup that came over the network, kept in the app's own folder rather than on a drive.</summary>
    internal bool IsReceivedCopy(string folder) =>
        _receivedRoot is not null && Path.GetFullPath(folder).StartsWith(_receivedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    [RelayCommand]
    private async Task RemoveReceivedCopyAsync()
    {
        var folder = SelectedBackup?.Backup.Folder;
        if (folder is null || !IsReceivedCopy(folder))
        {
            return;
        }

        if (!_dialogs.Confirm(NetworkText.RemoveCopyHeading, NetworkText.RemoveCopyBody, "Remove", "Keep it"))
        {
            _log.Info("The person kept the received copy.");
            return;
        }

        try
        {
            // Only ever the received copy, inside the app's own folder. Checked again just above.
            await Task.Run(() => Directory.Delete(folder, recursive: true));
            _log.Info($"Removed the received copy at {folder}.");
            ReceivedCopyText = "";
            _dialogs.ShowMessage("Received copy removed", NetworkText.RemovedCopy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error($"Couldn't remove the received copy at {folder}.", ex);
            _dialogs.ShowMessage("Received copy not removed", "Some of it couldn't be removed, perhaps because a file is open. Close any open files and try again.");
        }
    }

    public ObservableCollection<BackupChoiceViewModel> Backups { get; } = [];

    public ObservableCollection<UnpackFolderViewModel> Folders { get; } = [];

    public ObservableCollection<FileProblem> Problems { get; } = [];

    public ObservableCollection<string> Renamed { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLooking), nameof(IsChoosing), nameof(IsRunning), nameof(IsFinished), nameof(HasNoBackups))]
    [NotifyCanExecuteChangedFor(nameof(ReceiveFromOldPcCommand))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(LookAgainCommand))]
    private UnpackScreen _screen = UnpackScreen.Looking;

    public bool IsLooking => Screen == UnpackScreen.Looking;

    public bool IsChoosing => Screen == UnpackScreen.Choosing;

    public bool IsRunning => Screen == UnpackScreen.Running;

    public bool IsFinished => Screen == UnpackScreen.Finished;

    public bool HasNoBackups => IsChoosing && Backups.Count == 0;

    public bool HasBackups => Backups.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnusableText))]
    private string _unusableText = "";

    public bool HasUnusableText => UnusableText.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedBackup))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(OpenProgramsCommand))]
    private BackupChoiceViewModel? _selectedBackup;

    public bool HasSelectedBackup => SelectedBackup is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private UnpackPlan? _plan;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private bool _isPlanning;

    [ObservableProperty]
    private string _planText = "";

    [ObservableProperty]
    private string _spaceText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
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

    public bool HasProblems => Problems.Count > 0;

    public bool HasRenamed => Renamed.Count > 0;

    [ObservableProperty]
    private string _nextSteps = UnpackText.NextSteps;

    /// <summary>Looks for backups on every drive that's plugged in.</summary>
    public async Task LoadAsync()
    {
        Screen = UnpackScreen.Looking;
        var previous = SelectedBackup?.Backup.Folder;
        SelectedBackup = null;
        Plan = null;
        Folders.Clear();
        Backups.Clear();

        BackupSearch search;
        try
        {
            (search, _foldersHere) = await Task.Run(() =>
            {
                var roots = _services.Drives.GetDrives().Select(d => d.Root).ToList();
                return (_services.Finder.Find(roots), _services.FoldersHere.GetFolders());
            });
            _extrasHere = await Task.Run(_services.ExtrasHere.Get);
        }
        catch (Exception ex)
        {
            _log.Error("Couldn't look for backups.", ex);
            search = new BackupSearch([], []);
        }

        foreach (var backup in search.Backups)
        {
            Backups.Add(new BackupChoiceViewModel(backup, OnBackupSelected));
        }

        UnusableText = UnpackText.Unusable(search.Unusable);
        OnPropertyChanged(nameof(HasBackups));
        Screen = UnpackScreen.Choosing;

        // Keep the same backup chosen, or choose the only one there is.
        var keep = Backups.FirstOrDefault(b => string.Equals(b.Backup.Folder, previous, StringComparison.OrdinalIgnoreCase))
                   ?? (Backups.Count == 1 ? Backups[0] : null);
        if (keep is not null)
        {
            keep.IsSelected = true;
            await PlanTask;
        }
    }

    private bool CanLookAgain() => Screen is UnpackScreen.Choosing or UnpackScreen.Finished;

    [RelayCommand(CanExecute = nameof(CanLookAgain))]
    private Task LookAgainAsync() => LoadAsync();

    /// <summary>The plan being worked out, so tests can wait for it.</summary>
    internal Task PlanTask { get; private set; } = Task.CompletedTask;

    private void OnBackupSelected(BackupChoiceViewModel choice)
    {
        foreach (var other in Backups.Where(b => b != choice))
        {
            other.IsSelected = false;
        }

        SelectedBackup = choice;
        Folders.Clear();
        foreach (var destination in UnpackPlanner.Destinations(choice.Backup, _foldersHere, _extrasHere))
        {
            var files = choice.Backup.Manifest.Files.Where(f => string.Equals(f.Folder, destination.Folder.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            Folders.Add(new UnpackFolderViewModel(destination, files.Sum(f => f.Size), files.Count, Replan));
        }

        Replan();
    }

    private void Replan() => PlanTask = ReplanAsync();

    private async Task ReplanAsync()
    {
        var version = ++_planVersion;
        var backup = SelectedBackup?.Backup;
        var chosen = Folders.Where(f => f.IsChecked && f.CanUnpack).Select(f => f.Destination).ToList();
        if (backup is null || chosen.Count == 0)
        {
            Plan = null;
            PlanText = backup is null ? "" : "Tick at least one folder to copy.";
            SpaceText = "";
            SpaceIsAProblem = false;
            return;
        }

        IsPlanning = true;
        PlanText = "Checking what's already on this PC...";
        SpaceText = "";
        try
        {
            var (plan, free) = await Task.Run(() =>
            {
                var p = _services.Planner.Plan(backup, chosen);
                return (p, _services.FreeSpace.FreeBytes(chosen[0].TargetPath!));
            });
            if (version != _planVersion)
            {
                return;
            }

            Plan = plan;
            PlanText = UnpackText.Plan(plan);
            var needed = plan.BytesToCopy + (100L * 1024 * 1024);
            SpaceText = UnpackText.Space(needed, free);
            SpaceIsAProblem = free is { } f && needed > f;
        }
        catch (Exception ex)
        {
            _log.Error("Couldn't work out what to copy.", ex);
            if (version == _planVersion)
            {
                Plan = null;
                PlanText = "Something went wrong while checking this PC's folders. The details are in the log.";
            }
        }
        finally
        {
            if (version == _planVersion)
            {
                IsPlanning = false;
            }
        }
    }

    private bool CanStart() =>
        Screen == UnpackScreen.Choosing && !IsPlanning && !SpaceIsAProblem && Plan is { } plan && plan.ToCopy.Any();

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        var plan = Plan!;
        if (!_dialogs.Confirm(UnpackText.ConfirmHeading, UnpackText.ConfirmBody(plan), UnpackText.ConfirmYes, UnpackText.ConfirmNo))
        {
            _log.Info("The person chose not to unpack the backup.");
            return;
        }

        _log.Info($"The person started unpacking {plan.Backup.Folder}.");
        Screen = UnpackScreen.Running;
        ProgressPercent = 0;
        ProgressText = "Getting ready";
        CurrentFile = "";
        _stop = new CancellationTokenSource();
        StopCommand.NotifyCanExecuteChanged();

        var progress = new Progress<UnpackProgress>(p =>
        {
            ProgressText = UnpackText.Progress(p);
            CurrentFile = p.CurrentFile;
            ProgressPercent = p.Stage == BackupStage.Copying && p.BytesTotal > 0 ? 100.0 * p.BytesDone / p.BytesTotal : 100;
        });

        UnpackResult result;
        try
        {
            result = await _services.Writer.RunAsync(plan, progress, _stop.Token);
        }
        catch (Exception ex)
        {
            _log.Error("Unpacking failed unexpectedly.", ex);
            result = new UnpackResult(UnpackOutcome.DriveProblem, 0, 0, 0, [], [], IsDryRun);
        }
        finally
        {
            _stop.Dispose();
            _stop = null;
            StopCommand.NotifyCanExecuteChanged();
        }

        Problems.Clear();
        foreach (var problem in result.Problems)
        {
            Problems.Add(problem);
        }

        Renamed.Clear();
        foreach (var path in result.Renamed)
        {
            Renamed.Add(path);
        }

        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(HasRenamed));
        ResultHeading = UnpackText.ResultHeading(result.Outcome);
        ResultBody = result.DryRun ? UnpackText.DryRunResult : UnpackText.ResultBody(result);
        ResultIsGood = result.Outcome == UnpackOutcome.Done;
        NextSteps = UnpackText.NextStepsFor(plan.Items.Select(i => i.File.Folder).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => plan.Backup.Manifest.Folders.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))?.Kind)
            .OfType<FolderKind>());
        ReceivedCopyText = IsReceivedCopy(plan.Backup.Folder) && !result.DryRun
            ? NetworkText.ReceivedCopy(plan.Backup.Manifest.Files.Sum(f => f.Size))
            : "";
        Screen = UnpackScreen.Finished;
        OpenFolderCommand.NotifyCanExecuteChanged();
    }

    private bool CanStop() => _stop is not null;

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        _log.Info("The person asked to stop unpacking.");
        ProgressText = "Stopping after this file";
        _stop?.Cancel();
    }

    private string? FirstFolderHere() => Folders.FirstOrDefault(f => f.IsChecked && f.CanUnpack)?.Destination.TargetPath;

    private bool CanOpenFolder() => IsFinished && FirstFolderHere() is not null;

    [RelayCommand(CanExecute = nameof(CanOpenFolder))]
    private void OpenFolder() => _shell.OpenFolder(FirstFolderHere()!);

    private bool CanOpenPrograms() => SelectedBackup is not null;

    [RelayCommand(CanExecute = nameof(CanOpenPrograms))]
    private void OpenPrograms() => _shell.OpenFile(Path.Combine(SelectedBackup!.Backup.Folder, ProgramListPage.FileName));

    [RelayCommand]
    private void UnpackAgain()
    {
        Screen = UnpackScreen.Choosing;
        Replan();
    }
}

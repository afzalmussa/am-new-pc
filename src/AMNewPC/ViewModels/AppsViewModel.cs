using System.Collections.ObjectModel;
using AMNewPC.Core.Apps;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Licensing;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Platform;
using AMNewPC.Core.Programs;
using AMNewPC.Core.Unpack;
using AMNewPC.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMNewPC.ViewModels;

/// <summary>The services the Pick your apps screen uses. Real ones in the app, fakes in the tests.</summary>
public sealed record AppsServices(
    IDriveList Drives,
    IBackupFinder Finder,
    IInstalledPrograms ProgramsHere,
    IAppInstaller Installer,
    AppCatalogue Catalogue,
    IWingetPackages? Winget = null);

public enum AppsScreen
{
    Looking,
    NoInstaller,
    Choosing,
    Running,
    Finished,
}

/// <summary>The Pick your apps tab: tick apps, see what will happen, install them one by one, then show how each went.</summary>
public sealed partial class AppsViewModel : ObservableObject
{
    private readonly AppsServices _services;
    private readonly IDialogService _dialogs;
    private readonly IShell _shell;
    private readonly IAppLog _log;
    private readonly string _thisPcName;
    private readonly LicenceManager? _licence;
    private CancellationTokenSource? _stop;
    private string? _oldPcName;

    public AppsViewModel(AppsServices services, IDialogService dialogs, IShell shell, IAppLog log, string thisPcName, bool dryRun, LicenceManager? licence = null)
    {
        _services = services;
        _dialogs = dialogs;
        _shell = shell;
        _log = log;
        _thisPcName = thisPcName;
        IsDryRun = dryRun;
        _licence = licence;
        if (licence is not null)
        {
            // The licence can change from a background check, and the screen can only be updated on its own thread.
            licence.Changed += () =>
            {
                var dispatcher = System.Windows.Application.Current?.Dispatcher;
                if (dispatcher is null || dispatcher.CheckAccess())
                {
                    LicenceChanged();
                }
                else
                {
                    dispatcher.Invoke(LicenceChanged);
                }
            };
        }
    }

    /// <summary>Reinstalling the old PC's programs in one go is part of Pro.</summary>
    public bool IsPro => _licence?.Current.IsPro ?? false;

    /// <summary>The old PC's programs that Windows' installer recognised exactly, and that aren't on the list above.</summary>
    public ObservableCollection<ReinstallChoiceViewModel> OldPcPrograms { get; } = [];

    public bool HasOldPcPrograms => OldPcPrograms.Count > 0;

    public bool ShowGetPro => HasOldPcPrograms && !IsPro;

    [ObservableProperty]
    private string _reinstallText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLeftOffText))]
    private string _leftOffText = "";

    public bool HasLeftOffText => LeftOffText.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoReinstallList))]
    private string _noReinstallListText = "";

    public bool HasNoReinstallList => NoReinstallListText.Length > 0;

    private void LicenceChanged()
    {
        OnPropertyChanged(nameof(IsPro));
        OnPropertyChanged(nameof(ShowGetPro));
        foreach (var program in OldPcPrograms)
        {
            program.Refresh();
        }

        if (_oldPcName is not null && HasOldPcPrograms)
        {
            ReinstallText = AppsText.ReinstallIntro(_oldPcName, IsPro);
        }

        UpdatePlan();
    }

    [RelayCommand]
    private void GetPro()
    {
        _log.Info("The person opened the licence window from Pick your apps.");
        _dialogs.ShowLicence();
    }

    public bool IsDryRun { get; }

    public string Terms => AppsText.Terms;

    public string OtherProgramsNote => AppsText.OtherProgramsNote;

    public ObservableCollection<AppCategoryViewModel> Categories { get; } = [];

    /// <summary>Apps the old PC had that aren't on the list, so the person knows to get them another way.</summary>
    public ObservableCollection<string> OtherPrograms { get; } = [];

    public ObservableCollection<AppResultViewModel> Results { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLooking), nameof(IsNoInstaller), nameof(IsChoosing), nameof(IsRunning), nameof(IsFinished))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand), nameof(LookAgainCommand))]
    private AppsScreen _screen = AppsScreen.Looking;

    public bool IsLooking => Screen == AppsScreen.Looking;

    public bool IsNoInstaller => Screen == AppsScreen.NoInstaller;

    public bool IsChoosing => Screen == AppsScreen.Choosing;

    public bool IsRunning => Screen == AppsScreen.Running;

    public bool IsFinished => Screen == AppsScreen.Finished;

    public bool HasOtherPrograms => OtherPrograms.Count > 0;

    [ObservableProperty]
    private string _oldPcText = "";

    [ObservableProperty]
    private string _planText = "";

    [ObservableProperty]
    private string _progressText = "";

    [ObservableProperty]
    private double _progressPercent;

    [ObservableProperty]
    private string _resultHeading = "";

    [ObservableProperty]
    private string _resultBody = "";

    [ObservableProperty]
    private bool _resultIsGood;

    public IEnumerable<AppChoiceViewModel> Ticked => Categories.SelectMany(c => c.Apps).Where(a => a.IsChecked && a.CanInstall);

    /// <summary>Everything that will be installed: the ticked apps, then, with Pro, the ticked programs from the old PC.</summary>
    public IReadOnlyList<CatalogueApp> ToInstall =>
        Ticked.Select(a => a.App)
            .Concat(IsPro ? OldPcPrograms.Where(p => p.IsChecked && p.CanInstall).Select(p => p.App) : [])
            .ToList();

    /// <summary>Checks Windows' installer is here, then lists the apps, ticking the ones from the old PC.</summary>
    public async Task LoadAsync()
    {
        Screen = AppsScreen.Looking;
        Categories.Clear();
        OtherPrograms.Clear();
        OldPcPrograms.Clear();
        ReinstallText = "";
        LeftOffText = "";
        NoReinstallListText = "";
        _oldPcName = null;

        if (!await _services.Installer.IsReadyAsync())
        {
            _log.Warning("winget isn't working on this PC, so Pick your apps can't install anything.");
            Screen = AppsScreen.NoInstaller;
            return;
        }

        IReadOnlyList<InstalledProgram> here = [];
        FoundBackup? oldPc = null;
        try
        {
            (here, oldPc) = await Task.Run(() =>
            {
                var roots = _services.Drives.GetDrives().Select(d => d.Root).ToList();
                var backup = _services.Finder.Find(roots).Backups
                    .FirstOrDefault(b => !string.Equals(b.Manifest.PcName, _thisPcName, StringComparison.OrdinalIgnoreCase));
                return (_services.ProgramsHere.Read(), backup);
            });
        }
        catch (Exception ex)
        {
            _log.Error("Couldn't read the programs on this PC or find a backup.", ex);
        }

        var paired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (oldPc?.Manifest.WingetPackages is { } oldIds)
        {
            IReadOnlyList<string>? idsHere = null;
            if (oldIds.Count > 0 && _services.Winget is not null)
            {
                try
                {
                    idsHere = await Task.Run(() => _services.Winget.InstalledAsync());
                }
                catch (Exception ex)
                {
                    _log.Error("Couldn't get the list of programs on this PC from Windows' installer.", ex);
                }
            }

            var plan = ReinstallPlanner.Plan(oldIds, oldPc.Manifest.Programs, _services.Catalogue, idsHere);
            paired = new HashSet<string>(plan.PairedOldNames, StringComparer.OrdinalIgnoreCase);
            foreach (var item in plan.Items)
            {
                OldPcPrograms.Add(new ReinstallChoiceViewModel(item, () => IsPro, UpdatePlan));
            }

            _oldPcName = oldPc.Manifest.PcName;
            ReinstallText = OldPcPrograms.Count > 0 ? AppsText.ReinstallIntro(_oldPcName, IsPro) : "";
            LeftOffText = AppsText.LeftOff(plan.LeftOff);
            _log.Info($"Reinstall: {plan.Items.Count} programs from {_oldPcName} recognised ({plan.Items.Count(i => i.IsHere)} already here), " +
                      $"{plan.LeftOff.Count} left off: {string.Join(", ", plan.LeftOff.Select(l => $"{l.Id} {l.Reason}"))}.");
        }
        else if (oldPc is not null)
        {
            NoReinstallListText = AppsText.NoReinstallList;
        }

        OnPropertyChanged(nameof(HasOldPcPrograms));
        OnPropertyChanged(nameof(ShowGetPro));

        var oldPrograms = oldPc?.Manifest.Programs ?? [];
        foreach (var group in _services.Catalogue.Apps.GroupBy(a => a.Category))
        {
            var apps = group.Select(app => new AppChoiceViewModel(app, app.IsIn(here), app.IsIn(oldPrograms), UpdatePlan)).ToList();
            Categories.Add(new AppCategoryViewModel(group.Key, apps));
        }

        foreach (var program in oldPrograms
                     .Where(p => p.Kind == ProgramKind.App && !_services.Catalogue.Apps.Any(a => a.IsIn([p])) && !paired.Contains(p.Name))
                     .Select(p => p.Name)
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .Order(StringComparer.OrdinalIgnoreCase))
        {
            OtherPrograms.Add(program);
        }

        OnPropertyChanged(nameof(HasOtherPrograms));
        OldPcText = AppsText.OldPcText(oldPc?.Manifest.PcName);
        _log.Info($"Pick your apps: {Ticked.Count()} ticked from {oldPc?.Manifest.PcName ?? "no backup"}, " +
                  $"{Categories.SelectMany(c => c.Apps).Count(a => a.IsInstalledHere)} already here, {OtherPrograms.Count} not on the list.");
        Screen = AppsScreen.Choosing;
        UpdatePlan();
    }

    private void UpdatePlan()
    {
        PlanText = AppsText.Plan(ToInstall.Count);
        InstallCommand.NotifyCanExecuteChanged();
    }

    private bool CanLookAgain() => Screen is AppsScreen.Choosing or AppsScreen.NoInstaller or AppsScreen.Finished;

    [RelayCommand(CanExecute = nameof(CanLookAgain))]
    private Task LookAgainAsync() => LoadAsync();

    [RelayCommand]
    private void GetAppInstaller()
    {
        _log.Info("The person opened App Installer in the Microsoft Store.");
        _shell.OpenWebsite(AppsText.AppInstallerAddress);
    }

    private bool CanInstall() => Screen == AppsScreen.Choosing && ToInstall.Count > 0;

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private async Task InstallAsync()
    {
        // Checked again here, so a licence that ended while the screen was open can't install the old PC's programs.
        var apps = ToInstall;
        if (!_dialogs.Confirm(AppsText.ConfirmHeading, AppsText.ConfirmBody(apps), AppsText.ConfirmYes, AppsText.ConfirmNo))
        {
            _log.Info("The person chose not to install the apps.");
            return;
        }

        _log.Info($"The person started installing: {string.Join(", ", apps.Select(a => a.Id))}.");
        Screen = AppsScreen.Running;
        _stop = new CancellationTokenSource();
        StopCommand.NotifyCanExecuteChanged();
        var results = new List<InstallResult>();
        for (var i = 0; i < apps.Count; i++)
        {
            var app = apps[i];
            if (_stop.IsCancellationRequested)
            {
                results.Add(new InstallResult(app, InstallOutcome.Skipped));
                continue;
            }

            ProgressText = AppsText.Progress(app, i + 1, apps.Count);
            ProgressPercent = 100.0 * i / apps.Count;
            if (IsDryRun)
            {
                results.Add(new InstallResult(app, InstallOutcome.Skipped));
                continue;
            }

            try
            {
                results.Add(await _services.Installer.InstallAsync(app, _stop.Token));
            }
            catch (Exception ex)
            {
                _log.Error($"Installing {app.Name} went wrong.", ex);
                results.Add(new InstallResult(app, InstallOutcome.Failed));
            }
        }

        var stopped = _stop.IsCancellationRequested;
        _stop.Dispose();
        _stop = null;
        StopCommand.NotifyCanExecuteChanged();

        Results.Clear();
        foreach (var result in results)
        {
            Results.Add(new AppResultViewModel(result.App.Name, IsDryRun ? "Would be installed." : AppsText.Outcome(result.Outcome), result.IsGood || IsDryRun));
        }

        ProgressPercent = 100;
        ResultHeading = IsDryRun ? "Test mode: nothing was installed" : AppsText.ResultHeading(results, stopped);
        ResultBody = IsDryRun ? AppsText.DryRunResult : AppsText.ResultBody(results);
        ResultIsGood = IsDryRun || (!stopped && results.All(r => r.IsGood));
        _log.Info($"Installing finished: {string.Join("; ", results.Select(r => $"{r.App.Id} {r.Outcome}"))}.");
        Screen = AppsScreen.Finished;
    }

    private bool CanStop() => _stop is not null;

    /// <summary>Finishes the app being installed, then stops. Stopping an installer half way could leave the app broken.</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        _log.Info("The person stopped installing apps.");
        _stop?.Cancel();
        ProgressText = "Stopping once this app has finished installing...";
    }

}

public sealed class AppCategoryViewModel(string name, IReadOnlyList<AppChoiceViewModel> apps)
{
    public string Name { get; } = name;

    public IReadOnlyList<AppChoiceViewModel> Apps { get; } = apps;
}

/// <summary>One app on the list.</summary>
public sealed partial class AppChoiceViewModel : ObservableObject
{
    private readonly Action _changed;

    public AppChoiceViewModel(CatalogueApp app, bool isInstalledHere, bool wasOnOldPc, Action changed)
    {
        App = app;
        IsInstalledHere = isInstalledHere;
        WasOnOldPc = wasOnOldPc;
        _changed = changed;
        _isChecked = wasOnOldPc && !isInstalledHere;
    }

    public CatalogueApp App { get; }

    public string Name => App.Name;

    public bool IsInstalledHere { get; }

    public bool WasOnOldPc { get; }

    public bool CanInstall => !IsInstalledHere;

    public string Description => IsInstalledHere ? $"{App.Description} {AppsText.InstalledHereNote}"
        : WasOnOldPc ? $"{App.Description} {AppsText.OnOldPcNote}"
        : App.Description;

    [ObservableProperty]
    private bool _isChecked;

    partial void OnIsCheckedChanged(bool value) => _changed();
}

public sealed record AppResultViewModel(string Name, string Outcome, bool IsGood);

/// <summary>One program from the old PC that Windows' installer recognised. Only installed with Pro.</summary>
public sealed partial class ReinstallChoiceViewModel : ObservableObject
{
    private readonly Func<bool> _isPro;
    private readonly Action _changed;

    public ReinstallChoiceViewModel(ReinstallItem item, Func<bool> isPro, Action changed)
    {
        Item = item;
        _isPro = isPro;
        _changed = changed;
        _isChecked = !item.IsHere;
        App = new CatalogueApp(item.Id, item.Name, "", "", []);
    }

    public ReinstallItem Item { get; }

    /// <summary>What the installer is given: the exact id winget reported on the old PC.</summary>
    public CatalogueApp App { get; }

    public string Name => Item.Name;

    public string Detail => AppsText.ReinstallDetail(Item);

    public bool CanInstall => !Item.IsHere;

    /// <summary>Only Pro can tick and untick these. On the free version they're shown so the person can see what Pro would do.</summary>
    public bool CanTick => CanInstall && _isPro();

    [ObservableProperty]
    private bool _isChecked;

    partial void OnIsCheckedChanged(bool value) => _changed();

    public void Refresh() => OnPropertyChanged(nameof(CanTick));
}

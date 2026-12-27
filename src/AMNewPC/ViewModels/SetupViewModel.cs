using System.Collections.ObjectModel;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Devices;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Platform;
using AMNewPC.Core.Unpack;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMNewPC.ViewModels;

/// <summary>The services the Set up my PC screen uses. Real ones in the app, fakes in the tests.</summary>
public sealed record SetupServices(IDriveList Drives, IBackupFinder Finder, IDeviceReader DevicesHere, IDeviceProblems Problems);

/// <summary>
/// The Set up my PC tab: the old PC's printers and Bluetooth devices with how to add each one, parts of
/// this PC that need drivers, and a checklist. It only reads, and opens Windows Settings for the person.
/// </summary>
public sealed partial class SetupViewModel(SetupServices services, IShell shell, IAppLog log, string thisPcName) : ObservableObject
{
    public ObservableCollection<SetupItemViewModel> Printers { get; } = [];

    public ObservableCollection<SetupItemViewModel> Bluetooth { get; } = [];

    public ObservableCollection<SetupItemViewModel> DriverProblems { get; } = [];

    public IReadOnlyList<ChecklistItemViewModel> Checklist { get; } = SetupText.Checklist.Select(t => new ChecklistItemViewModel(t)).ToList();

    public string BluetoothHelp => SetupText.BluetoothHelp;

    public string DriverSteps => SetupText.DriverSteps;

    public string DriverWarning => SetupText.DriverWarning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyCanExecuteChangedFor(nameof(LookAgainCommand))]
    private bool _isLooking = true;

    public bool IsReady => !IsLooking;

    [ObservableProperty]
    private string _oldPcText = "";

    [ObservableProperty]
    private string _printersEmptyText = "";

    [ObservableProperty]
    private string _bluetoothEmptyText = "";

    [ObservableProperty]
    private string _driversText = "";

    [ObservableProperty]
    private string _makerText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMakerSite))]
    [NotifyCanExecuteChangedFor(nameof(OpenMakerSiteCommand))]
    private MakerSupport? _maker;

    public bool HasMakerSite => Maker is not null;

    public bool HasPrintersEmptyText => PrintersEmptyText.Length > 0;

    public bool HasBluetoothEmptyText => BluetoothEmptyText.Length > 0;

    public bool HasDriverProblems => DriverProblems.Count > 0;

    public async Task LoadAsync()
    {
        IsLooking = true;
        Printers.Clear();
        Bluetooth.Clear();
        DriverProblems.Clear();

        FoundBackup? oldPc = null;
        IReadOnlyList<SavedPrinter> printersHere = [];
        IReadOnlyList<DeviceProblem> problems = [];
        PcMaker? maker = null;
        try
        {
            (oldPc, printersHere, problems, maker) = await Task.Run(() =>
            {
                var roots = services.Drives.GetDrives().Select(d => d.Root).ToList();
                var backup = services.Finder.Find(roots).Backups
                    .FirstOrDefault(b => !string.Equals(b.Manifest.PcName, thisPcName, StringComparison.OrdinalIgnoreCase));
                return (backup, services.DevicesHere.Printers(), services.Problems.Find(), services.DevicesHere.Maker());
            });
        }
        catch (Exception ex)
        {
            log.Error("Couldn't get the Set up my PC screen ready.", ex);
        }

        OldPcText = SetupText.OldPcText(oldPc?.Manifest.PcName);

        // Backups made before version 0.5 didn't note printers or Bluetooth devices, so say nothing rather than "none".
        var oldPrinters = oldPc?.Manifest.Printers;
        foreach (var printer in oldPrinters ?? [])
        {
            var here = printersHere.Any(p => string.Equals(p.Name, printer.Name, StringComparison.OrdinalIgnoreCase)
                                             || (printer.Driver is not null && string.Equals(p.Driver, printer.Driver, StringComparison.OrdinalIgnoreCase)));
            Printers.Add(new SetupItemViewModel(printer.Name, here ? SetupText.AlreadyHere : SetupText.PrinterHelp(printer), here));
        }

        foreach (var device in oldPc?.Manifest.BluetoothDevices ?? [])
        {
            Bluetooth.Add(new SetupItemViewModel(device, "", false));
        }

        PrintersEmptyText = oldPrinters is { Count: 0 } ? SetupText.NoPrinters : "";
        BluetoothEmptyText = oldPc?.Manifest.BluetoothDevices is { Count: 0 } ? SetupText.NoBluetooth : "";

        foreach (var problem in problems)
        {
            DriverProblems.Add(new SetupItemViewModel(problem.Name, SetupText.Problem(problem), false));
        }

        DriversText = problems.Count == 0 ? SetupText.NoDriverProblems : "Windows says these parts of this PC need attention:";
        Maker = MakerHelp.ForPc(maker);
        MakerText = SetupText.MakerText(maker, Maker);

        OnPropertyChanged(nameof(HasPrintersEmptyText));
        OnPropertyChanged(nameof(HasBluetoothEmptyText));
        OnPropertyChanged(nameof(HasDriverProblems));
        IsLooking = false;
    }

    private bool CanLookAgain() => !IsLooking;

    [RelayCommand(CanExecute = nameof(CanLookAgain))]
    private Task LookAgainAsync() => LoadAsync();

    [RelayCommand]
    private void OpenPrinters() => Open(SettingsPage.Printers);

    [RelayCommand]
    private void OpenBluetooth() => Open(SettingsPage.Bluetooth);

    [RelayCommand]
    private void OpenWindowsUpdate() => Open(SettingsPage.WindowsUpdate);

    [RelayCommand]
    private void OpenOptionalUpdates() => Open(SettingsPage.OptionalUpdates);

    [RelayCommand(CanExecute = nameof(HasMakerSite))]
    private void OpenMakerSite()
    {
        var address = Maker?.Address ?? "";
        log.Info($"The person opened {address}.");
        shell.OpenWebsite(address);
    }

    private void Open(SettingsPage page)
    {
        log.Info($"The person opened {SettingsPages.Address(page)}.");
        shell.OpenSettings(page);
    }
}

/// <param name="IsDone">True for a printer that's already set up here, so it can be shown as done.</param>
public sealed record SetupItemViewModel(string Name, string Detail, bool IsDone)
{
    public bool HasDetail => Detail.Length > 0;
}

/// <summary>One line of the checklist. Ticks are just for the person and aren't saved.</summary>
public sealed partial class ChecklistItemViewModel(string text) : ObservableObject
{
    public string Text { get; } = text;

    [ObservableProperty]
    private bool _isDone;
}

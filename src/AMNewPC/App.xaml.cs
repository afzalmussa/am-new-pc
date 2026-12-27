using System.Windows;
using System.Windows.Threading;
using AMNewPC.Core.Apps;
using AMNewPC.Core.Backup;
using System.IO;
using AMNewPC.Core.Configuration;
using AMNewPC.Core.Devices;
using AMNewPC.Core.Extras;
using AMNewPC.Core.Licensing;
using AMNewPC.Core.Network;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Programs;
using AMNewPC.Core.Unpack;
using AMNewPC.Services;
using AMNewPC.ViewModels;
using AMNewPC.Views;
using AMNewPC.Windows.Apps;
using AMNewPC.Windows.Backup;
using AMNewPC.Windows.Devices;
using AMNewPC.Windows.Extras;
using AMNewPC.Windows.Licensing;
using AMNewPC.Windows.Platform;

namespace AMNewPC;

public partial class App : Application
{
    // Two copies backing up to the same drive at once would get in each other's way, so only one is allowed.
    // "Local" keeps it per signed-in account.
    private const string SingleInstanceName = @"Local\AMSoftware.NewPC.SingleInstance";

    private Mutex? _singleInstance;
    private IAppLog? _log;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var options = AppOptions.Parse(e.Args);
        _log = new FileAppLog(FileAppLog.DefaultDirectory, options.DryRun);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        _singleInstance = new Mutex(initiallyOwned: true, SingleInstanceName, out var isFirstInstance);
        if (!isFirstInstance)
        {
            _log.Info("A second copy was started while AM New PC was already open. Closing the second copy.");
            MessageWindow.Show(
                null,
                "AM New PC is already open",
                "AM New PC is already running. Look for it on the taskbar at the bottom of your screen.");
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }

        _log.Info($"{AppInfo.ProductName} {AppInfo.Version} started on {Environment.OSVersion.VersionString} as {Environment.UserName} " +
                  $"from {Environment.ProcessPath}. Dry run: {(options.DryRun ? "yes, nothing will be written" : "no")}.");
        if (options.UnknownArguments.Count > 0)
        {
            _log.Warning($"Ignored unrecognised command-line arguments: {string.Join(' ', options.UnknownArguments)}");
        }

        var shell = new WindowsShell(_log);
        var dialogs = new DialogService();

        // Checking a licence sends only the key, AM Software's Polar organisation id and a random
        // id for this PC's activation. Nothing about the PC or its files.
        var settings = AppSettings.LoadEmbedded();
        var polar = settings.Polar ?? new PolarSettings();
        var licence = new LicenceManager(
            new PolarLicenceService(PolarLicenceService.CreateHttpClient(polar), polar),
            new DpapiLicenceStore(AppPaths.Licence),
            _log,
            DeveloperMode.IsOn());
        _log.Info($"Licence: {licence.Current.State}.");
        dialogs.Licence = new LicenceViewModel(licence, dialogs, shell, settings);

        // winget, Windows' own installer. It lists which installed programs it recognises (reading only) and,
        // on Pick your apps, installs what the person ticked once they've confirmed.
        var winget = new WingetInstaller(_log, AppPaths.DataRoot);

        // Sending and receiving over the home network (Pro on the receiving PC). Only ever between two PCs running
        // AM New PC on the same network, after the person has checked both show the same code.
        var network = new HomeNetworkLink(_log);
        var withReceived = new WithReceivedBackups(new WindowsDriveList(_log), AppPaths.Received);

        // Everything here only reads from this PC. The backup writer only writes to the chosen drive.
        var extras = new WindowsExtraLocations(new WindowsRegistryReader(), _log);
        var devices = new DeviceReader(new WindowsRegistryReader(), _log);
        var backup = new BackupViewModel(
            new BackupServices(
                new WindowsFolderSource(_log),
                new FolderScanner(_log),
                new WindowsDriveList(_log),
                new InstalledProgramReader(new WindowsRegistryReader(), _log),
                new BackupWriter(_log, options.DryRun),
                new ExtrasFinder(extras, new FolderScanner(_log), _log, Path.Combine(AppPaths.DataRoot, "Bookmarks to copy")),
                devices,
                winget),
            new BackupEnvironment(Environment.MachineName, Environment.UserName, Environment.ProcessPath, TimeProvider.System),
            dialogs,
            shell,
            _log,
            options.DryRun,
            request => new SendViewModel(request, network, shell, dialogs, _log));

        // Unpacking only reads from the drive and only adds files to this PC's folders. It never replaces or deletes anything.
        var folders = new WindowsFolderSource(_log);
        var unpack = new UnpackViewModel(
            new UnpackServices(
                withReceived,
                new BackupFinder(_log),
                folders,
                new UnpackPlanner(_log),
                new UnpackWriter(_log, options.DryRun),
                new DriveFreeSpace(),
                extras),
            dialogs,
            shell,
            _log,
            options.DryRun,
            () => new ReceiveViewModel(network, shell, dialogs, _log, Environment.MachineName, AppPaths.Received, new DriveFreeSpace(), licence),
            AppPaths.Received);

        // Installing apps runs winget, Windows' own installer, only when the person clicks Install and confirms.
        var apps = new AppsViewModel(
            new AppsServices(
                withReceived,
                new BackupFinder(_log),
                new InstalledProgramReader(new WindowsRegistryReader(), _log),
                winget,
                AppCatalogue.BuiltIn(),
                winget),
            dialogs,
            shell,
            _log,
            Environment.MachineName,
            options.DryRun,
            licence);

        // Set up my PC only reads, and opens Windows Settings pages when the person clicks.
        var setup = new SetupViewModel(
            new SetupServices(withReceived, new BackupFinder(_log), devices, new WindowsDeviceProblems(_log)),
            shell,
            _log,
            Environment.MachineName);

        var viewModel = new MainViewModel(_log, shell, options, backup, unpack, apps, setup, licence, dialogs, settings);
        viewModel.FollowLicence();
        var window = new MainWindow { DataContext = viewModel };
        MainWindow = window;
        window.Closing += (_, args) =>
        {
            if (unpack.IsRunning && !dialogs.Confirm(
                    "Stop copying and close?",
                    "Your files haven't all been copied yet. If you close AM New PC now, the rest won't be copied. You can start again later and files already copied are left as they are.",
                    "Stop and close",
                    "Keep going"))
            {
                args.Cancel = true;
                return;
            }

            if (unpack.IsRunning)
            {
                unpack.StopCommand.Execute(null);
            }

            if (backup.IsRunning && !dialogs.Confirm(
                    "Stop the backup and close?",
                    "The backup hasn't finished. If you close AM New PC now, the backup on the drive will be incomplete. Nothing on this PC will be changed.",
                    "Stop and close",
                    "Keep going"))
            {
                args.Cancel = true;
                return;
            }

            if (backup.IsRunning)
            {
                backup.StopCommand.Execute(null);
            }

            if (apps.IsRunning && !dialogs.Confirm(
                    "Stop installing apps and close?",
                    "Not all your apps are installed yet. If you close AM New PC now, the app being installed will finish, but the rest won't be installed. You can install them later.",
                    "Stop and close",
                    "Keep going"))
            {
                args.Cancel = true;
                return;
            }

            if (apps.IsRunning)
            {
                apps.StopCommand.Execute(null);
            }
        };
        window.ContentRendered += async (_, _) =>
        {
            _ = viewModel.CheckLicenceInBackground();

            try
            {
                await unpack.LoadAsync();
                viewModel.ChooseStartingTab(Environment.MachineName);
            }
            catch (Exception ex)
            {
                _log.Error("Couldn't get the Unpack screen ready.", ex);
            }

            try
            {
                await backup.LoadAsync();
            }
            catch (Exception ex)
            {
                _log.Error("Couldn't get the Back up screen ready.", ex);
            }

            try
            {
                await apps.LoadAsync();
            }
            catch (Exception ex)
            {
                _log.Error("Couldn't get the Pick your apps screen ready.", ex);
            }

            try
            {
                await setup.LoadAsync();
            }
            catch (Exception ex)
            {
                _log.Error("Couldn't get the Set up my PC screen ready.", ex);
            }
        };
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _log?.Info($"{AppInfo.ProductName} closed.");
        if (_singleInstance is not null)
        {
            _singleInstance.ReleaseMutex();
            _singleInstance.Dispose();
        }

        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log?.Error("Something unexpected went wrong.", e.Exception);
        e.Handled = true;
        MessageWindow.Show(
            MainWindow is { IsVisible: true } ? MainWindow : null,
            "Something went wrong",
            "AM New PC ran into a problem it didn't expect. Nothing on this PC was changed. " +
            "The details have been saved in the log, which you can open with \"View log\" at the bottom of the window.");
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        _log?.Error("A serious error closed the app.", e.ExceptionObject as Exception);

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _log?.Error("A background task failed.", e.Exception);
        e.SetObserved();
    }
}

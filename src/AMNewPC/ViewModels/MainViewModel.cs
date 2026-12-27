using System.IO;
using AMNewPC.Core.Configuration;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMNewPC.ViewModels;

public sealed partial class MainViewModel(IAppLog log, IShell shell, AppOptions options, BackupViewModel backup, UnpackViewModel unpack, AppsViewModel apps, SetupViewModel setup) : ObservableObject
{
    public const int BackUpTab = 0;
    public const int UnpackTab = 1;
    public const int AppsTab = 2;
    public const int SetupTab = 3;

    public const string WebsiteAddress = "https://www.amsoftware.uk";

    public string ProductName => AppInfo.ProductName;

    public string VersionText => $"Version {AppInfo.Version}";

    public bool IsDryRun { get; } = options.DryRun;

    /// <summary>The Back up tab.</summary>
    public BackupViewModel Backup { get; } = backup;

    /// <summary>The Unpack tab.</summary>
    public UnpackViewModel Unpack { get; } = unpack;

    /// <summary>The Pick your apps tab.</summary>
    public AppsViewModel Apps { get; } = apps;

    /// <summary>The Set up my PC tab.</summary>
    public SetupViewModel Setup { get; } = setup;

    [ObservableProperty]
    private int _selectedTab;

    /// <summary>
    /// Opens on the Unpack tab when a backup from another PC is plugged in, because then this is
    /// almost certainly the new PC.
    /// </summary>
    public void ChooseStartingTab(string thisPcName)
    {
        if (Unpack.Backups.Any(b => !string.Equals(b.Backup.Manifest.PcName, thisPcName, StringComparison.OrdinalIgnoreCase)))
        {
            log.Info("A backup from another PC is plugged in, so AM New PC opened on the Unpack tab.");
            SelectedTab = UnpackTab;
        }
    }

    [RelayCommand]
    private void OpenWebsite() => shell.OpenWebsite(WebsiteAddress);

    [RelayCommand]
    private void ViewLog()
    {
        log.Info("The person opened the log.");
        if (File.Exists(log.CurrentLogFile))
        {
            shell.OpenFile(log.CurrentLogFile);
        }
        else
        {
            shell.OpenFolder(log.LogDirectory);
        }
    }
}

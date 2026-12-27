using AMNewPC.Core.Unpack;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AMNewPC.ViewModels;

/// <summary>One backup in the "Choose a backup" list.</summary>
public sealed partial class BackupChoiceViewModel(FoundBackup backup, Action<BackupChoiceViewModel> selected) : ObservableObject
{
    public FoundBackup Backup { get; } = backup;

    public string Summary => UnpackText.BackupSummary(Backup);

    public string Detail => UnpackText.BackupDetail(Backup);

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value)
    {
        if (value)
        {
            selected(this);
        }
    }
}

/// <summary>One of the backup's folders, and where it goes on this PC.</summary>
public sealed partial class UnpackFolderViewModel : ObservableObject
{
    private readonly Action _changed;

    public UnpackFolderViewModel(FolderDestination destination, long bytes, int files, Action changed)
    {
        Destination = destination;
        _changed = changed;
        CanUnpack = destination.TargetPath is not null;
        _isChecked = CanUnpack;
        Summary = UnpackText.FolderGoesTo(destination, bytes, files);
    }

    public FolderDestination Destination { get; }

    public string Name => Destination.Folder.Name;

    public bool CanUnpack { get; }

    public string Summary { get; }

    [ObservableProperty]
    private bool _isChecked;

    partial void OnIsCheckedChanged(bool value) => _changed();
}

using AMNewPC.Core.Backup;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AMNewPC.ViewModels;

/// <summary>One drive in the "Choose where to save it" list.</summary>
public sealed partial class DriveChoiceViewModel(BackupDrive drive, Action<DriveChoiceViewModel> selected) : ObservableObject
{
    public BackupDrive Drive { get; } = drive;

    public string Summary => BackupText.DriveSummary(Drive);

    public string Kind => Drive.IsRemovable ? "USB drive" : "Hard drive";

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

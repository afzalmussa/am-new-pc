using AMNewPC.Core.Backup;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AMNewPC.ViewModels;

/// <summary>One folder in the "Choose what to copy" list.</summary>
public sealed partial class FolderChoiceViewModel : ObservableObject
{
    private readonly Action _changed;

    public FolderChoiceViewModel(SourceFolder folder, Action changed)
    {
        Folder = folder;
        _changed = changed;
        // Folders kept in OneDrive come back on the new PC by signing in, so they start unticked.
        _isChecked = !folder.InOneDrive;
    }

    public SourceFolder Folder { get; }

    public string Name => Folder.Name;

    /// <summary>Null until the folder has been looked through.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary), nameof(Note), nameof(HasNote), nameof(IsReady))]
    private FolderScan? _scan;

    [ObservableProperty]
    private bool _isChecked;

    public bool IsReady => Scan is not null;

    public string Summary => Scan is null ? "Looking..." : BackupText.FolderSummary(Scan);

    public string Note
    {
        get
        {
            var parts = new List<string>();
            if (BackupText.ExtraNote(Folder.Kind) is { Length: > 0 } extra)
            {
                parts.Add(extra);
            }

            if (Folder.InOneDrive)
            {
                parts.Add(BackupText.OneDriveNote);
            }

            if (Scan is not null && BackupText.LeftOutSummary(Scan) is { Length: > 0 } leftOut)
            {
                parts.Add(leftOut);
            }

            return string.Join(" ", parts);
        }
    }

    public bool HasNote => Note.Length > 0;

    partial void OnIsCheckedChanged(bool value) => _changed();
}

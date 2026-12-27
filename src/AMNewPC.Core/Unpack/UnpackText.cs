using System.Globalization;
using AMNewPC.Core.Backup;

namespace AMNewPC.Core.Unpack;

/// <summary>
/// The unpack wording that the app builds in code. Fixed text on screen is in the XAML. The wording
/// tests check both. Written for the person using the new PC on their own.
/// </summary>
public static class UnpackText
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");

    public const string Looking = "Looking for backups on your drives...";
    public const string NoBackups =
        "No backups were found. Plug in the drive you backed up your old PC to, wait a few seconds, then click Look again. " +
        "If you haven't made a backup yet, open AM New PC on your old PC first.";

    public const string ProblemMissingFromBackup = "It's in the backup's list but not on the drive. It may have been deleted from the drive.";
    public const string ProblemChangedOnDrive = "The file on the drive has changed since the backup was made, so it wasn't copied. The drive may be faulty.";
    public const string ProblemDidNotMatch = "The copy on this PC didn't match the backup, so it was removed. There may be a problem with this PC's drive.";
    public const string ProblemNotAllowed = "Windows didn't allow AM New PC to save it here.";
    public const string ProblemCouldNotCopy = "It couldn't be copied. The details are in the log.";
    public const string ProblemOddPath = "Its name in the backup's list wasn't a normal file name, so it was left out.";
    public const string ProblemNoFolderHere = "This PC hasn't got a folder to put it in.";

    public const string ConfirmHeading = "Copy your files to this PC?";
    public const string ConfirmYes = "Copy my files";
    public const string ConfirmNo = "Not now";

    public const string DryRunResult = "Test mode is on, so nothing was copied. The log shows what would have happened.";

    public static string BackupSummary(FoundBackup backup) =>
        $"{backup.Manifest.PcName}, backed up on {backup.Manifest.Created.ToLocalTime().ToString("d MMMM yyyy 'at' HH:mm", English)}";

    public static string BackupDetail(FoundBackup backup) =>
        $"{BackupText.Count(backup.FileCount, "file")}, {BackupText.Size(backup.TotalBytes)}, on {Path.GetPathRoot(backup.Folder)?.TrimEnd('\\', '/')}";

    public static string Unusable(IReadOnlyList<UnusableBackup> unusable)
    {
        if (unusable.Count == 0)
        {
            return "";
        }

        var notFinished = unusable.Count(u => u.Reason == UnusableReason.NotFinished);
        var other = unusable.Count - notFinished;
        var parts = new List<string>();
        if (notFinished > 0)
        {
            parts.Add($"{BackupText.Count(notFinished, "backup")} didn't finish, so {(notFinished == 1 ? "it isn't" : "they aren't")} listed. Make a new backup on the old PC to replace {(notFinished == 1 ? "it" : "them")}.");
        }

        if (other > 0)
        {
            parts.Add($"{BackupText.Count(other, "backup")} couldn't be read. {(other == 1 ? "It may have been made" : "They may have been made")} by a newer version of AM New PC, or {(other == 1 ? "its" : "their")} details file is missing.");
        }

        return string.Join(" ", parts);
    }

    public static string FolderGoesTo(FolderDestination destination, long bytes, int files)
    {
        var size = $"{BackupText.Count(files, "file")}, {BackupText.Size(bytes)}";
        if (destination.TargetPath is null)
        {
            return $"{size}. {ProblemNoFolderHere}";
        }

        var oneDrive = destination.InOneDrive ? " This folder is in OneDrive, so OneDrive will also save the files online." : "";
        var where = destination.PartTargets is { Count: > 1 } parts
            ? string.Join(" and ", parts.Values)
            : destination.TargetPath;
        return $"{size}. Goes into {where}.{oneDrive}";
    }

    public static string Plan(UnpackPlan plan)
    {
        var copy = plan.ToCopy.Count();
        if (copy == 0 && plan.AlreadyThere > 0)
        {
            return plan.AlreadyThere == 1
                ? "That file is already on this PC, so there's nothing to copy."
                : $"All {BackupText.Count(plan.AlreadyThere, "file")} are already on this PC, so there's nothing to copy.";
        }

        var text = $"{BackupText.Count(copy, "file")} ({BackupText.Size(plan.BytesToCopy)}) will be copied to this PC.";
        if (plan.AlreadyThere > 0)
        {
            text += $" {BackupText.Count(plan.AlreadyThere, "file")} {(plan.AlreadyThere == 1 ? "is" : "are")} already here, so {(plan.AlreadyThere == 1 ? "it's" : "they're")} left as {(plan.AlreadyThere == 1 ? "it is" : "they are")}.";
        }

        if (plan.Renamed > 0)
        {
            text += $" {BackupText.Count(plan.Renamed, "file")} {(plan.Renamed == 1 ? "has" : "have")} the same name as a different file already here, so \"({UnpackPlanner.RenameSuffix})\" will be added to {(plan.Renamed == 1 ? "its name" : "their names")}. Nothing here is replaced.";
        }

        return text;
    }

    public static string Space(long needed, long? free) =>
        free is null ? ""
        : needed > free ? $"This PC hasn't got enough room. It needs about {BackupText.Size(needed)} and has {BackupText.Size(free.Value)} free. Untick some folders, or make some room first."
        : $"It fits, with {BackupText.Size(free.Value - needed)} to spare.";

    public static string ConfirmBody(UnpackPlan plan) =>
        $"AM New PC will copy {BackupText.Count(plan.ToCopy.Count(), "file")} ({BackupText.Size(plan.BytesToCopy)}) from {plan.Backup.Manifest.PcName}'s backup into your folders on this PC. " +
        "Each copy is checked against the backup.\n\n" +
        "Nothing already on this PC is replaced or deleted. If a different file has the same name, the copy gets \"(from old PC)\" added to its name. The backup on the drive isn't changed.\n\n" +
        "Leave the drive plugged in until it says it's finished.";

    public static string Progress(UnpackProgress progress) => progress.Stage switch
    {
        BackupStage.Copying => $"Copying file {progress.FilesDone + 1:N0} of {progress.FilesTotal:N0} ({BackupText.Size(progress.BytesDone)} of {BackupText.Size(progress.BytesTotal)})",
        _ => "Finishing off",
    };

    public static string ResultHeading(UnpackOutcome outcome) => outcome switch
    {
        UnpackOutcome.Done => "Your files are on this PC",
        UnpackOutcome.DoneWithProblems => "Your files are on this PC, but some couldn't be copied",
        UnpackOutcome.Stopped => "Copying was stopped",
        _ => "Copying couldn't finish",
    };

    public static string ResultBody(UnpackResult result)
    {
        var text = result.Outcome switch
        {
            UnpackOutcome.Done => $"{BackupText.Count(result.FilesCopied, "file")} ({BackupText.Size(result.BytesCopied)}) were copied, and every copy matches the backup.",
            UnpackOutcome.DoneWithProblems => $"{BackupText.Count(result.FilesCopied, "file")} were copied and checked. {BackupText.Count(result.Problems.Count, "file")} couldn't be. They're listed below with the reason.",
            UnpackOutcome.Stopped => $"{BackupText.Count(result.FilesCopied, "file")} were copied before it stopped. Nothing else on this PC was changed. Start again when you're ready: files already copied are left as they are.",
            _ => $"The drive was unplugged or this PC ran out of room. {BackupText.Count(result.FilesCopied, "file")} were copied first. Check the drive, then start again: files already copied are left as they are.",
        };

        if (result.AlreadyThere > 0)
        {
            text += $" {BackupText.Count(result.AlreadyThere, "file")} {(result.AlreadyThere == 1 ? "was" : "were")} already here.";
        }

        if (result.Renamed.Count > 0)
        {
            text += $" {BackupText.Count(result.Renamed.Count, "file")} {(result.Renamed.Count == 1 ? "has" : "have")} \"({UnpackPlanner.RenameSuffix})\" in {(result.Renamed.Count == 1 ? "its name" : "their names")}, because a different file here already had the name.";
        }

        return text;
    }

    /// <summary>What to do next, with a line for each extra that was unpacked.</summary>
    public static string NextStepsFor(IEnumerable<FolderKind> unpacked)
    {
        var kinds = unpacked.ToHashSet();
        var lines = new List<string> { NextSteps };
        if (kinds.Contains(FolderKind.Email))
        {
            lines.Add(EmailNextStep);
        }

        if (kinds.Contains(FolderKind.Bookmarks))
        {
            lines.Add(BookmarksNextStep);
        }

        if (kinds.Contains(FolderKind.Wallpaper))
        {
            lines.Add(WallpaperNextStep);
        }

        if (kinds.Contains(FolderKind.GameSaves))
        {
            lines.Add(GameSavesNextStep);
        }

        return string.Join("\n\n", lines);
    }

    public const string EmailNextStep =
        "Your old email files are in Documents, in Outlook Files. To see them, open Outlook, choose File, then Open & Export, " +
        "then Open Outlook Data File, and pick the file. Email accounts such as Outlook.com and Gmail come back when you add the account, so they don't need this.";

    public const string BookmarksNextStep =
        "Your bookmarks are in Documents, in Bookmarks from old PC. If they didn't come back when you signed in to your web browser, " +
        "the guide in that folder shows how to bring them in.";

    public const string WallpaperNextStep =
        "Your old wallpaper is in Pictures, in Wallpaper from old PC. To use it, right-click the picture and choose Set as desktop background.";

    public const string GameSavesNextStep =
        "Game saves are back where games look for them. Install the games, and they should find your saves. " +
        "Some games keep saves online instead, so sign in to the game or its launcher too.";

    public const string NextSteps =
        "Next, open the old PC's programs list to see which programs to install again. " +
        "Then sign in to your web browser and Microsoft account on this PC, so your saved passwords and bookmarks come back, and sign in to OneDrive if you use it.";
}

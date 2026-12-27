using System.Globalization;

namespace AMNewPC.Core.Backup;

/// <summary>
/// The backup wording that the app builds in code. Fixed text on screen is in the XAML. The wording tests check both.
/// Written for the person whose PC it is, using it on their own.
/// </summary>
public static class BackupText
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");

    public const string OneDriveNote = "This folder is kept in OneDrive. Your files will come back on your new PC when you sign in to OneDrive there, so you don't need to copy it.";

    public const string ProgramsNote =
        "Programs can't be copied like files, so a list of them is saved with the backup. You can open it and print it on any PC.";

    public const string NotFinishedNote =
        "This backup was stopped before it finished, so some files may be missing from it. " +
        "To make a complete backup, open AM New PC on the old PC and start a new backup.";

    // Reasons a file couldn't be backed up.
    public const string ProblemInUse = "It was open in another program. Close that program, then back up again.";
    public const string ProblemNotAllowed = "Windows didn't allow AM New PC to read it.";
    public const string ProblemGone = "It was moved or deleted while the backup was running.";
    public const string ProblemNameTooLong = "Its name, together with the folders it's in, is too long for the drive.";
    public const string ProblemCouldNotCopy = "It couldn't be copied. The details are in the log.";
    public const string ProblemDidNotMatch = "The copy on the drive didn't match the original. The drive may be faulty, so try a different one.";
    public const string ProblemTooBigForDrive = "It's 4 GB or bigger, and this drive can't hold files that big. A drive set up as exFAT or NTFS can.";
    public const string ProblemDetailsFile = "The backup's details file couldn't be saved, so the backup can't be checked on the new PC.";

    /// <summary>A line under each extra in the list, saying what it is.</summary>
    public static string ExtraNote(FolderKind kind) => kind switch
    {
        FolderKind.Email =>
            "Email that Outlook keeps on this PC, such as old email or archives. Close Outlook before you start, or these files can't be copied. " +
            "Email accounts such as Outlook.com and Gmail come back when you add the account on the new PC.",
        FolderKind.Wallpaper => "The picture on your desktop, so you can use it on the new PC too.",
        FolderKind.GameSaves =>
            "Progress that PC games keep in Saved Games and in Documents, in My Games. Some games keep saves online instead. " +
            "If Documents is ticked too, these files are only copied once.",
        FolderKind.Bookmarks =>
            "Your saved websites from Edge, Chrome and Firefox, kept as files you can bring into any web browser. " +
            "Signing in to your browser on the new PC may bring them back too.",
        _ => "",
    };

    /// <summary>Says the printers and Bluetooth devices are noted in the backup, if there are any.</summary>
    public static string DevicesNote(int printers, int bluetooth)
    {
        var parts = new List<string>();
        if (printers > 0)
        {
            parts.Add(Count(printers, "printer"));
        }

        if (bluetooth > 0)
        {
            parts.Add(Count(bluetooth, "Bluetooth device"));
        }

        return parts.Count == 0 ? "" : $" The names of your {string.Join(" and ", parts)} are noted too, so Set up my PC can help you add them on the new PC.";
    }

    public static string FolderSummary(FolderScan scan) =>
        scan.FileCount == 0 ? "Empty" : $"{Count(scan.FileCount, "file")}, {Size(scan.TotalBytes)}";

    public static string LeftOutSummary(FolderScan scan)
    {
        var parts = new List<string>();
        var shortcuts = scan.Skipped.Count(s => s.Reason == SkipReason.Shortcut);
        var online = scan.Skipped.Count(s => s.Reason == SkipReason.OnlineOnly);
        var unreadable = scan.Skipped.Count(s => s.Reason == SkipReason.CantRead);
        if (shortcuts > 0)
        {
            parts.Add($"{Count(shortcuts, "program shortcut")} left out, because shortcuts don't work on another PC. The programs are on your programs list");
        }

        if (online > 0)
        {
            parts.Add($"{Count(online, "file")} only stored online, which will come back when you sign in on your new PC");
        }

        if (unreadable > 0)
        {
            parts.Add($"{Count(unreadable, "item")} Windows didn't let AM New PC open");
        }

        return parts.Count == 0 ? "" : string.Join(". ", parts) + ".";
    }

    public static string DriveSummary(BackupDrive drive) =>
        $"{drive.Label} ({drive.Root.TrimEnd('\\')}), {Size(drive.FreeBytes)} free of {Size(drive.TotalBytes)}";

    public static string Plan(int files, long bytes, BackupDrive drive) =>
        $"{Count(files, "file")} ({Size(bytes)}) will be copied to {drive.Label} ({drive.Root.TrimEnd('\\')}), then each copy is checked against the original.";

    public static string Space(SpaceCheckResult result) => result.Verdict switch
    {
        SpaceVerdict.NotEnoughSpace =>
            $"This drive hasn't got enough room. It needs about {Size(result.NeededBytes)} and has {Size(result.FreeBytes)} free. " +
            "Choose a bigger drive, or untick some folders.",
        SpaceVerdict.FitsWithoutLargeFiles =>
            $"{Count(result.TooBigFiles.Count, "file")} 4 GB or bigger can't go on this drive, because of how it's set up, so they'll be left out. " +
            "Everything else fits. A drive set up as exFAT or NTFS can hold them.",
        _ => $"It fits, with {Size(result.FreeBytes - result.NeededBytes)} to spare.",
    };

    public const string ConfirmHeading = "Start the backup?";

    public static string ConfirmBody(int files, long bytes, BackupDrive drive) =>
        $"AM New PC will copy {Count(files, "file")} ({Size(bytes)}) and a list of your programs to {drive.Label} ({drive.Root.TrimEnd('\\')}). " +
        "Each copy is checked once it's on the drive.\n\n" +
        "Nothing on this PC is changed or deleted, and nothing already on the drive is replaced. The backup goes in a new folder of its own.\n\n" +
        "You can keep using your PC, but leave the drive plugged in until it says it's finished.";

    public const string ConfirmYes = "Start backup";
    public const string ConfirmNo = "Not now";

    public static string Progress(BackupProgress progress) => progress.Stage switch
    {
        BackupStage.Copying => $"Copying file {progress.FilesDone + 1:N0} of {progress.FilesTotal:N0} ({Size(progress.BytesDone)} of {Size(progress.BytesTotal)})",
        BackupStage.Checking => $"Checking copy {progress.FilesDone + 1:N0} of {progress.FilesTotal:N0}",
        _ => "Saving the list of programs and finishing off",
    };

    public static string ResultHeading(BackupOutcome outcome) => outcome switch
    {
        BackupOutcome.Done => "Your backup is finished",
        BackupOutcome.DoneWithProblems => "Your backup is finished, but some files aren't in it",
        BackupOutcome.Stopped => "The backup was stopped",
        _ => "The backup couldn't finish",
    };

    public static string ResultBody(BackupResult result) => result.Outcome switch
    {
        BackupOutcome.Done =>
            $"All {Count(result.FilesChecked, "file")} ({Size(result.BytesCopied)}) were copied, and every copy matches the original. " +
            "Your list of programs is saved with them. You can now unplug the drive.",
        BackupOutcome.DoneWithProblems =>
            $"{Count(result.FilesChecked, "file")} were copied and checked. {Count(result.Problems.Count, "file")} couldn't be. They're listed below with the reason. " +
            "Everything else is in the backup, and nothing on this PC was changed.",
        BackupOutcome.Stopped =>
            "Nothing on this PC was changed. The files copied so far are on the drive, in a folder marked as not finished. Start a new backup when you're ready.",
        _ =>
            "The drive filled up or was unplugged. Nothing on this PC was changed. Check the drive is plugged in and has room, then start a new backup.",
    };

    public const string DryRunResult = "Test mode is on, so nothing was copied. The log shows what would have happened.";

    public static string ReadMe(string pcName, DateTimeOffset when) =>
        $"This is a backup of {pcName}, made by AM New PC on {when.ToString("d MMMM yyyy 'at' HH:mm", English)}.\r\n\r\n" +
        "Your files are in the folders next to this note, just as they were on your PC. You can open them on any PC.\r\n\r\n" +
        $"\"{Programs.ProgramListPage.FileName}\" lists the programs that were installed, to help you install them again.\r\n\r\n" +
        $"\"{BackupManifest.FileName}\" lets AM New PC check that every file is still exactly as it was. Please leave it where it is.\r\n\r\n" +
        "AM Software, amsoftware.uk\r\n";

    /// <summary>A size the way File Explorer shows it, such as "1.4 GB".</summary>
    public static string Size(long bytes)
    {
        const double k = 1024;
        if (bytes < k)
        {
            return bytes == 1 ? "1 byte" : $"{bytes} bytes";
        }

        string[] units = ["KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = -1;
        while (value >= k && unit < units.Length - 1)
        {
            value /= k;
            unit++;
        }

        var format = value >= 100 ? "0" : value >= 10 ? "0.#" : "0.##";
        return value.ToString(format, English) + " " + units[unit];
    }

    public static string Count(long n, string singular) =>
        n == 1 ? $"1 {singular}" : $"{n.ToString("N0", English)} {Plural(singular)}";

    public static string Count(long n, string singular, string plural) =>
        n == 1 ? $"1 {singular}" : $"{n.ToString("N0", English)} {plural}";

    private static string Plural(string word) => word.EndsWith('y') && !word.EndsWith("ey") ? word[..^1] + "ies" : word + "s";
}

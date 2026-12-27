using AMNewPC.Core.Backup;

namespace AMNewPC.Core.Apps;

/// <summary>
/// The Pick your apps wording that the app builds in code. Fixed text on screen is in the XAML. The
/// wording tests check both. Written for the person setting up their new PC on their own.
/// </summary>
public static class AppsText
{
    public const string AppInstallerAddress = "https://apps.microsoft.com/detail/9NBLGGH4NNS1";

    public const string InstalledHereNote = "Already on this PC.";
    public const string OnOldPcNote = "Was on your old PC.";

    public const string ConfirmHeading = "Install these apps?";
    public const string ConfirmYes = "Install";
    public const string ConfirmNo = "Not now";

    public const string Terms =
        "Each app comes straight from its maker through Windows' own installer. Installing an app means you agree to that app's own terms. " +
        "Windows may ask for permission for some apps: click Yes to let it carry on.";

    public static string OldPcText(string? oldPcName) => oldPcName is null
        ? "Tick the apps you want. To have the ones from your old PC ticked for you, plug in the drive with its backup and click Look again."
        : $"Apps that were on {oldPcName} are ticked for you. Tick or untick any you like.";

    public static string Plan(int ticked) => ticked switch
    {
        0 => "Tick at least one app to install.",
        1 => "1 app will be installed. Keep the PC connected to the internet.",
        _ => $"{ticked} apps will be installed, one after the other. Keep the PC connected to the internet.",
    };

    public static string ConfirmBody(IReadOnlyList<CatalogueApp> apps) =>
        $"{string.Join(", ", apps.Select(a => a.Name))}.\n\n{Terms}";

    public static string Progress(CatalogueApp app, int number, int total) => $"Installing {app.Name} ({number} of {total})...";

    public static string Outcome(InstallOutcome outcome) => outcome switch
    {
        InstallOutcome.Installed => "Installed.",
        InstallOutcome.InstalledNeedsRestart => "Installed. Restart the PC to finish.",
        InstallOutcome.AlreadyInstalled => "Already on this PC, so it was left as it is.",
        InstallOutcome.Cancelled => "Not installed, because Windows was told not to allow it. Try again and click Yes when Windows asks.",
        InstallOutcome.InUse => "Not installed, because it's open. Close it and try again.",
        InstallOutcome.NoInternet => "Not installed, because the PC couldn't reach the internet.",
        InstallOutcome.NotEnoughSpace => "Not installed, because the PC is short of space.",
        InstallOutcome.NotAllowed => "Not installed, because this PC's settings don't allow it. Workplace and school PCs are often set up this way.",
        InstallOutcome.NotAvailable => "Not installed, because Windows' installer couldn't offer it for this PC. Get it from the maker's website instead.",
        InstallOutcome.Skipped => "Not installed, because installing was stopped first.",
        _ => "Not installed. The details are in the log. You can try again, or get it from the maker's website.",
    };

    public static string ResultHeading(IReadOnlyList<InstallResult> results, bool stopped) =>
        stopped ? "Installing was stopped"
        : results.All(r => r.IsGood) ? "Your apps are installed"
        : results.Any(r => r.IsGood) ? "Most of your apps are installed"
        : "Your apps weren't installed";

    public static string ResultBody(IReadOnlyList<InstallResult> results)
    {
        var good = results.Count(r => r.IsGood);
        var text = $"{good} of {BackupText.Count(results.Count, "app")} ready to use. You'll find them in the Start menu.";
        if (results.Any(r => r.Outcome == InstallOutcome.InstalledNeedsRestart))
        {
            text += " Restart the PC when you're ready, to finish installing.";
        }

        return text;
    }

    public const string DryRunResult = "Test mode is on, so nothing was installed. These are the apps that would have been installed.";

    public const string OtherProgramsNote =
        "These were on your old PC too, but aren't in the list above. Get them from the maker's website or the Microsoft Store. " +
        "Programs you paid for may need the licence key or account you used before.";
}

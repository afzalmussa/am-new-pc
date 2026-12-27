namespace AMNewPC.Core.Apps;

/// <summary>How installing one app went.</summary>
public enum InstallOutcome
{
    Installed,

    /// <summary>Installed, but Windows needs restarting to finish.</summary>
    InstalledNeedsRestart,

    /// <summary>It was already on this PC, so nothing was changed.</summary>
    AlreadyInstalled,

    /// <summary>The person said no when Windows asked for permission.</summary>
    Cancelled,

    /// <summary>The app is open, so it couldn't be installed over.</summary>
    InUse,

    NoInternet,

    NotEnoughSpace,

    /// <summary>Settings on this PC, usually from a workplace or school, don't allow it.</summary>
    NotAllowed,

    /// <summary>Windows' installer couldn't find it, or it doesn't suit this PC.</summary>
    NotAvailable,

    /// <summary>Stopped before it started.</summary>
    Skipped,

    Failed,
}

public sealed record InstallResult(CatalogueApp App, InstallOutcome Outcome, int? ExitCode = null)
{
    public bool IsGood => Outcome is InstallOutcome.Installed or InstallOutcome.InstalledNeedsRestart or InstallOutcome.AlreadyInstalled;
}

/// <summary>Installs apps with winget, Windows' own installer. Behind an interface so screens can be tested without installing anything.</summary>
public interface IAppInstaller
{
    /// <summary>True if winget is on this PC and works.</summary>
    Task<bool> IsReadyAsync(CancellationToken cancellationToken = default);

    Task<InstallResult> InstallAsync(CatalogueApp app, CancellationToken cancellationToken = default);
}

/// <summary>The winget command line and what its answers mean. Kept here so it can be tested on any PC.</summary>
public static class Winget
{
    public const string FileName = "winget.exe";

    /// <summary>
    /// Installs one app quietly from the winget catalogue, by its exact id. Agreements are accepted on the
    /// person's behalf because the screen tells them that installing means agreeing to each app's terms.
    /// </summary>
    public static IReadOnlyList<string> InstallArguments(string id) =>
    [
        "install", "--id", id, "--exact", "--source", "winget",
        "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
    ];

    public static IReadOnlyList<string> VersionArguments => ["--version"];

    /// <summary>What a winget exit code means. Codes from winget's published list of return codes.</summary>
    public static InstallOutcome Meaning(int exitCode) => unchecked((uint)exitCode) switch
    {
        0 => InstallOutcome.Installed,
        0x8A150109 or 0x8A15010B => InstallOutcome.InstalledNeedsRestart,
        0x8A150061 or 0x8A15010D or 0x8A15010E or 0x8A15002B => InstallOutcome.AlreadyInstalled,
        0x8A15010C or 0x8A150077 => InstallOutcome.Cancelled,
        0x8A150101 or 0x8A150103 or 0x8A150111 => InstallOutcome.InUse,
        0x8A150107 => InstallOutcome.NoInternet,
        0x8A150105 => InstallOutcome.NotEnoughSpace,
        0x8A15003A or 0x8A15010F => InstallOutcome.NotAllowed,
        0x8A150014 or 0x8A150010 or 0x8A150113 => InstallOutcome.NotAvailable,
        _ => InstallOutcome.Failed,
    };
}

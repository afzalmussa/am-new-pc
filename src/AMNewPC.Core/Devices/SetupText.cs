namespace AMNewPC.Core.Devices;

/// <summary>
/// The Set up my PC wording that the app builds in code. Fixed text on screen is in the XAML. The
/// wording tests check both. Written for the person setting up their new PC on their own.
/// </summary>
public static class SetupText
{
    public static string OldPcText(string? oldPcName) => oldPcName is null
        ? "To see the printers and Bluetooth devices from your old PC here, plug in the drive with its backup and click Look again."
        : $"These were set up on {oldPcName}. Each one needs adding to this PC again.";

    public const string NoPrinters = "Your old PC had no printers set up, apart from the ones that come with Windows.";
    public const string NoBluetooth = "Your old PC had no Bluetooth devices paired.";
    public const string AlreadyHere = "Already set up on this PC.";

    public static string PrinterHelp(SavedPrinter printer)
    {
        if (printer.IsNetwork)
        {
            var server = printer.Name.TrimStart('\\').Split('\\')[0];
            return $"This printer is shared from another computer called {server}. Make sure that computer is on, then click Add printers.";
        }

        var text = "Turn it on and connect it the same way as before, on the same Wi-Fi or with its USB cable. Then click Add printers and choose Add device.";
        if (MakerHelp.ForPrinter(printer) is { } maker)
        {
            text += $" If Windows doesn't find it, get the {maker.App} app from the Microsoft Store, or its driver from {maker.Name}'s own website.";
        }

        return text;
    }

    public const string BluetoothHelp =
        "To pair a device again, put it in pairing mode (often by holding its Bluetooth or power button until a light flashes), then click Add Bluetooth device. " +
        "Some devices only connect to one PC at a time, so if it won't show up, remove it from the old PC's Bluetooth settings first.";

    public const string NoDriverProblems = "Windows says every part of this PC has what it needs. It's still worth running Windows Update, which also brings driver updates.";

    public const string DriverSteps =
        "1. Click Windows Update and then Check for updates. Restart if it asks, and repeat until it says you're up to date.\n" +
        "2. Click Optional updates and look under Driver updates. Tick any there and click Download and install.\n" +
        "3. If something still isn't working, get the driver from the PC maker's own website or app.";

    public const string DriverWarning =
        "Only get drivers from Windows Update or the maker of the PC or part. Driver download websites and driver updater programs often bring unwanted extras.";

    public static string Problem(DeviceProblem problem) => problem.Code switch
    {
        28 => "Needs a driver.",
        1 => "Not set up properly. A driver from Windows Update usually sorts this.",
        10 => "Can't start. A newer driver usually sorts this.",
        _ => "Not working properly. A driver from Windows Update or the maker usually sorts this.",
    };

    public static string MakerText(PcMaker? maker, MakerSupport? support)
    {
        var what = maker switch
        {
            { Manufacturer: { } m, Model: { } model } => $"This PC is a {m} {model}. ",
            { Manufacturer: { } m } => $"This PC was made by {m}. ",
            { BoardManufacturer: { } b, BoardModel: { } board } => $"This PC is built on a {b} {board} motherboard. ",
            { BoardManufacturer: { } b } => $"This PC is built on a {b} motherboard. ",
            _ => "",
        };

        return support switch
        {
            { App: { } app } => $"{what}{support.Name} keeps drivers for it on its own website, and its {app} app can check for them too.",
            not null => $"{what}{support.Name} keeps drivers for it on its own website.",
            null => $"{what}The maker's own website has drivers for it, under Support.",
        };
    }

    public static readonly IReadOnlyList<string> Checklist =
    [
        "Run Windows Update until it says you're up to date.",
        "Sign in to your Microsoft account and OneDrive, if you use them.",
        "Sign in to your web browser, so your passwords and bookmarks come back.",
        "Unpack your files and check they open.",
        "Install your apps from Pick your apps, and any others from the old PC's programs list.",
        "Add your printers and pair your Bluetooth devices.",
        "Sign in to your email, and to apps such as Spotify, Steam or Zoom.",
        "Keep the backup drive somewhere safe for a few weeks, in case anything was missed.",
        "Before you give away or sell the old PC, reset it so your files are removed.",
    ];
}

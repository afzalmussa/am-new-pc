namespace AMNewPC.Core.Platform;

/// <summary>Opens things for the person. Behind an interface so screens can be tested without opening windows.</summary>
public interface IShell
{
    void OpenFolder(string path);

    void OpenFile(string path);

    /// <summary>Only https addresses are opened.</summary>
    void OpenWebsite(string address);

    /// <summary>Opens a page of Windows Settings.</summary>
    void OpenSettings(SettingsPage page);

    /// <summary>Stops the PC going to sleep until the result is disposed. Call and dispose on the same thread.</summary>
    IDisposable StayAwake();
}

/// <summary>The pages of Windows Settings the app can open. A fixed list, so nothing else can be opened this way.</summary>
public enum SettingsPage
{
    Printers,
    Bluetooth,
    WindowsUpdate,
    OptionalUpdates,
}

public static class SettingsPages
{
    public static string Address(SettingsPage page) => page switch
    {
        SettingsPage.Printers => "ms-settings:printers",
        SettingsPage.Bluetooth => "ms-settings:bluetooth",
        SettingsPage.WindowsUpdate => "ms-settings:windowsupdate",
        SettingsPage.OptionalUpdates => "ms-settings:windowsupdate-optionalupdates",
        _ => throw new ArgumentOutOfRangeException(nameof(page)),
    };
}

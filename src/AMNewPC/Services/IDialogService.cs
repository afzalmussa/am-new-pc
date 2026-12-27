namespace AMNewPC.Services;

/// <summary>Shows windows and messages. Behind an interface so view models can be tested without a screen.</summary>
public interface IDialogService
{
    void ShowMessage(string title, string message);

    /// <summary>A yes/no question. "No" is the default button, so pressing Enter is the safe choice.</summary>
    bool Confirm(string heading, string body, string yesText, string noText);

    /// <summary>The licence window: enter a key, check it, remove this PC.</summary>
    void ShowLicence();

    /// <summary>The old PC's window for sending over the home network. Waits until it's closed.</summary>
    void ShowSend(AMNewPC.ViewModels.SendViewModel send);

    /// <summary>The new PC's window for receiving over the home network. Waits until it's closed.</summary>
    void ShowReceive(AMNewPC.ViewModels.ReceiveViewModel receive);
}

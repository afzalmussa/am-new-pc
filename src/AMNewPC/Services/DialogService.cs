using System.Windows;
using AMNewPC.Views;

namespace AMNewPC.Services;

public sealed class DialogService : IDialogService
{
    /// <summary>Set once the licence is ready, so the licence window can be shown.</summary>
    public AMNewPC.ViewModels.LicenceViewModel? Licence { get; set; }

    public void ShowLicence()
    {
        if (Licence is null)
        {
            return;
        }

        var window = new LicenceWindow { DataContext = Licence, Owner = ActiveWindow() };
        window.ShowDialog();
    }

    public void ShowSend(AMNewPC.ViewModels.SendViewModel send)
    {
        var window = new SendWindow { DataContext = send, Owner = ActiveWindow() };
        window.Loaded += async (_, _) => await send.StartAsync();
        window.ShowDialog();
        send.Dispose();
    }

    public void ShowReceive(AMNewPC.ViewModels.ReceiveViewModel receive)
    {
        var window = new ReceiveWindow { DataContext = receive, Owner = ActiveWindow() };
        window.Loaded += async (_, _) => await receive.StartAsync();
        window.ShowDialog();
        receive.Dispose();
    }

    public void ShowMessage(string title, string message) => MessageWindow.Show(ActiveWindow(), title, message);

    public bool Confirm(string heading, string body, string yesText, string noText) =>
        // The main (default) button is the safe "no", so pressing Enter never starts anything.
        ChoiceWindow.Show(ActiveWindow(), new Choice(heading, body, PrimaryText: noText, SecondaryText: yesText)) == ChoiceResult.Secondary;

    private static Window? ActiveWindow() =>
        Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;
}

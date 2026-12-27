using System.ComponentModel;
using System.Windows;
using AMNewPC.ViewModels;

namespace AMNewPC.Views;

public partial class ReceiveWindow : Window
{
    public ReceiveWindow()
    {
        InitializeComponent();
        MaxHeight = Math.Min(MaxHeight, SystemParameters.WorkArea.Height - 16);
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ReceiveViewModel receive)
            {
                receive.CloseRequested += Close;
            }
        };
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (DataContext is ReceiveViewModel model && !model.CanClose())
        {
            e.Cancel = true;
            return;
        }

        base.OnClosing(e);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

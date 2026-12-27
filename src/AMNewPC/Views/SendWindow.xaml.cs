using System.ComponentModel;
using System.Windows;
using AMNewPC.ViewModels;

namespace AMNewPC.Views;

public partial class SendWindow : Window
{
    public SendWindow()
    {
        InitializeComponent();
        MaxHeight = Math.Min(MaxHeight, SystemParameters.WorkArea.Height - 16);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (DataContext is SendViewModel model && !model.CanClose())
        {
            e.Cancel = true;
            return;
        }

        base.OnClosing(e);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

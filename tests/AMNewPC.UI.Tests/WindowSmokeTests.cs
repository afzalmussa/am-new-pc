using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AMNewPC.Core.Configuration;
using AMNewPC.ViewModels;
using AMNewPC.Views;

namespace AMNewPC.UI.Tests;

/// <summary>
/// Loads each window the way the app does. A missing style, broken binding source or bad
/// image path in the XAML throws here instead of on a customer's PC.
/// </summary>
public class WindowSmokeTests
{
    [Fact]
    public void Theme_resources_are_available()
    {
        WpfHost.Run(() =>
        {
            foreach (var key in new[] { "DarkBrush", "MintBrush", "LightBrush", "TextBrush", "HeadingFont", "BodyFont",
                                         "PrimaryButton", "SecondaryButton", "LinkButton", "Card", "ChoiceCheckBox", "ChoiceRadio",
                                         "AppProgressBar", "AppWindowStyle", "MainTabControl", "MainTabItem", "BoolToVisibility" })
            {
                Assert.NotNull(Application.Current.TryFindResource(key));
            }
        });
    }

    [Fact]
    public async Task Main_window_loads_with_the_Back_up_tab()
    {
        var (backup, drives, _, _, _) = Samples.Backup();
        drives.Drives.Add(Samples.Usb());

        await WpfHost.RunAsync(async () =>
        {
            await backup.LoadAsync();
            var window = new MainWindow { DataContext = new MainViewModel(new MemoryLog(), new FakeShell(), AppOptions.Default, backup) };
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(1040, 760));
            content.Arrange(new Rect(0, 0, 1040, 760));
            content.UpdateLayout();

            // A window that isn't on screen has no template of its own, so search from its content.
            Assert.Equal(["Back up this PC"], FindAll<TabItem>(content).Select(t => t.Header?.ToString()));
            Assert.Contains(FindAll<CheckBox>(content), c => c.IsChecked == true);
            Assert.Contains(FindAll<RadioButton>(content), r => r.IsChecked == true);
        });
    }

    [Fact]
    public void Message_and_choice_windows_load()
    {
        WpfHost.Run(() =>
        {
            _ = new MessageWindow("Heading", "Message");
            _ = new ChoiceWindow(new Choice("Heading", "Body", "No", "Yes"));
        });
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in FindAll<T>(child))
            {
                yield return nested;
            }
        }
    }
}

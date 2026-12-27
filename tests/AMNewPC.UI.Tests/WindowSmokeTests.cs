using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AMNewPC.Core.Configuration;
using AMNewPC.Core.Devices;
using AMNewPC.Core.Unpack;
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
            var unpack = new UnpackViewModel(
                new UnpackServices(drives, new BackupFinder(new MemoryLog()), new FakeFolders(Samples.Desktop), new UnpackPlanner(new MemoryLog()),
                    new UnpackWriter(new MemoryLog(), false), new FixedFreeSpace(null), new FakeExtraLocations()),
                new FakeDialogs(), new FakeShell(), new MemoryLog(), false);
            await unpack.LoadAsync();
            var (apps, _, _, _) = Samples.Apps();
            await apps.LoadAsync();
            var window = new MainWindow { DataContext = new MainViewModel(new MemoryLog(), new FakeShell(), AppOptions.Default, backup, unpack, apps, Samples.Setup().Model) };
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(1040, 760));
            content.Arrange(new Rect(0, 0, 1040, 760));
            content.UpdateLayout();

            // A window that isn't on screen has no template of its own, so search from its content.
            Assert.Equal(["Back up this PC", "Unpack on this PC", "Pick your apps", "Set up my PC"], FindAll<TabItem>(content).Select(t => t.Header?.ToString()));
            Assert.Contains(FindAll<CheckBox>(content), c => c.IsChecked == true);
            Assert.Contains(FindAll<RadioButton>(content), r => r.IsChecked == true);
        });
    }

    [Fact]
    public async Task Unpack_screen_loads_in_every_state()
    {
        await WpfHost.RunAsync(async () =>
        {
            var unpack = new UnpackViewModel(
                new UnpackServices(new FakeDrives(), new BackupFinder(new MemoryLog()), new FakeFolders(Samples.Desktop), new UnpackPlanner(new MemoryLog()),
                    new UnpackWriter(new MemoryLog(), false), new FixedFreeSpace(null), new FakeExtraLocations()),
                new FakeDialogs(), new FakeShell(), new MemoryLog(), false);
            var view = new UnpackView { DataContext = unpack };
            foreach (var screen in new Func<Task>[] { () => Task.CompletedTask, unpack.LoadAsync })
            {
                await screen();
                view.Measure(new Size(1040, 760));
                view.Arrange(new Rect(0, 0, 1040, 760));
                view.UpdateLayout();
            }

            Assert.True(unpack.HasNoBackups);
            Assert.Contains(FindAll<Button>(view), b => (b.Content as string) == "Look again");
        });
    }

    [Fact]
    public async Task Apps_screen_loads_in_every_state()
    {
        await WpfHost.RunAsync(async () =>
        {
            var (apps, installer, _, _) = Samples.Apps(new FakeFinder(Samples.OldPcBackup("OLD-PC", "VLC media player 3.0.21", "Sage 50")));
            var view = new AppsView { DataContext = apps };
            void Layout()
            {
                view.Measure(new Size(1040, 760));
                view.Arrange(new Rect(0, 0, 1040, 760));
                view.UpdateLayout();
            }

            Layout();
            await apps.LoadAsync();
            Layout();
            Assert.Contains(FindAll<CheckBox>(view), c => c.IsChecked == true);
            Assert.Contains(FindAll<TextBlock>(view), t => t.Text == "Sage 50");

            await apps.InstallCommand.ExecuteAsync(null);
            Layout();
            Assert.Contains(FindAll<TextBlock>(view), t => t.Text == "Installed.");

            installer.Ready = false;
            await apps.LoadAsync();
            Layout();
            Assert.Contains(FindAll<Button>(view), b => (b.Content as string) == "Get App Installer");
        });
    }

    [Fact]
    public async Task Setup_screen_loads()
    {
        await WpfHost.RunAsync(async () =>
        {
            var backup = Samples.OldPcBackup("OLD-PC");
            var manifest = backup.Manifest with { Printers = [new SavedPrinter("HP OfficeJet Pro 9010", "HP OfficeJet Pro 9010 series PCL-3", false)], BluetoothDevices = ["Jo's earbuds"] };
            var devices = new FakeDevices { PcMaker = new PcMaker("Dell Inc.", "Inspiron 16", null, null) };
            var (setup, _) = Samples.Setup(new FakeFinder(backup with { Manifest = manifest }), devices, new FakeProblems(new DeviceProblem("Fingerprint reader", 28)));
            var view = new SetupView { DataContext = setup };
            await setup.LoadAsync();
            view.Measure(new Size(1040, 760));
            view.Arrange(new Rect(0, 0, 1040, 760));
            view.UpdateLayout();

            Assert.Contains(FindAll<TextBlock>(view), t => t.Text == "Jo's earbuds");
            Assert.Contains(FindAll<TextBlock>(view), t => t.Text == "Fingerprint reader");
            Assert.Contains(FindAll<Button>(view), b => (b.Content as string) == "Maker's support website" && b.Visibility == Visibility.Visible);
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

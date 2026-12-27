using AMNewPC.Core.Devices;
using AMNewPC.ViewModels;

namespace AMNewPC.UI.Tests;

public class SetupViewModelTests
{
    private static FakeFinder OldPc(IReadOnlyList<SavedPrinter>? printers, IReadOnlyList<string>? bluetooth)
    {
        var backup = Samples.OldPcBackup("OLD-PC");
        return new FakeFinder(backup with { Manifest = backup.Manifest with { Printers = printers, BluetoothDevices = bluetooth } });
    }

    [Fact]
    public async Task Lists_the_old_PCs_printers_with_help_and_marks_ones_already_here()
    {
        var here = new FakeDevices();
        here.PrinterList.Add(new SavedPrinter("Brother HL-L2350DW", "Brother HL-L2350DW series", false));
        var (model, _) = Samples.Setup(OldPc(
            [
                new SavedPrinter("Canon PIXMA TS5150", "Canon TS5100 series", false),
                new SavedPrinter("Brother HL-L2350DW", "Brother HL-L2350DW series", false),
                new SavedPrinter(@"\\OFFICE-PC\Laser", null, true),
            ],
            ["Jo's earbuds", "MX Master 3"]), here);

        await model.LoadAsync();

        Assert.False(model.IsLooking);
        Assert.Contains("OLD-PC", model.OldPcText, StringComparison.Ordinal);
        Assert.Contains("Canon PRINT", model.Printers[0].Detail, StringComparison.Ordinal);
        Assert.True(model.Printers[1].IsDone);
        Assert.Contains("OFFICE-PC", model.Printers[2].Detail, StringComparison.Ordinal);
        Assert.Equal(["Jo's earbuds", "MX Master 3"], model.Bluetooth.Select(b => b.Name));
        Assert.False(model.HasPrintersEmptyText);
    }

    [Fact]
    public async Task Says_when_the_old_PC_had_none_but_stays_quiet_for_older_backups()
    {
        var (none, _) = Samples.Setup(OldPc([], []));
        await none.LoadAsync();
        Assert.Equal(SetupText.NoPrinters, none.PrintersEmptyText);
        Assert.Equal(SetupText.NoBluetooth, none.BluetoothEmptyText);

        var (older, _) = Samples.Setup(OldPc(null, null));
        await older.LoadAsync();
        Assert.False(older.HasPrintersEmptyText);
        Assert.False(older.HasBluetoothEmptyText);
        Assert.Empty(older.Printers);
    }

    [Fact]
    public async Task Lists_parts_needing_drivers_and_the_makers_site()
    {
        var here = new FakeDevices { PcMaker = new PcMaker("LENOVO", "21K5", null, null) };
        var (model, shell) = Samples.Setup(here: here, problems: new FakeProblems(new DeviceProblem("PCI Data Acquisition and Signal Processing Controller", 28)));

        await model.LoadAsync();

        Assert.True(model.HasDriverProblems);
        Assert.Equal("Needs a driver.", Assert.Single(model.DriverProblems).Detail);
        Assert.Contains("Lenovo Vantage", model.MakerText, StringComparison.Ordinal);
        model.OpenMakerSiteCommand.Execute(null);
        Assert.Equal(["https://pcsupport.lenovo.com"], shell.Opened);
    }

    [Fact]
    public async Task Opens_the_right_Windows_Settings_pages()
    {
        var (model, shell) = Samples.Setup();
        await model.LoadAsync();

        model.OpenPrintersCommand.Execute(null);
        model.OpenBluetoothCommand.Execute(null);
        model.OpenWindowsUpdateCommand.Execute(null);
        model.OpenOptionalUpdatesCommand.Execute(null);

        Assert.Equal(["ms-settings:printers", "ms-settings:bluetooth", "ms-settings:windowsupdate", "ms-settings:windowsupdate-optionalupdates"], shell.Opened);
        Assert.False(model.HasMakerSite);
        Assert.Equal(SetupText.NoDriverProblems, model.DriversText);
    }
}

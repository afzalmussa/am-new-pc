using System.Text;
using AMNewPC.Core.Devices;
using AMNewPC.Core.Platform;
using AMNewPC.Core.Wording;
using AMNewPC.Tests.Support;

namespace AMNewPC.Tests.Devices;

public class DeviceReaderTests
{
    /// <summary>A pretend registry. Keys are full paths; sub-keys are only the ones directly underneath.</summary>
    private sealed class Registry : IRegistryReader
    {
        public Dictionary<(RegistryRoot, string), Dictionary<string, object>> Keys { get; } = [];

        public void Add(RegistryRoot root, string key, params (string Name, object Value)[] values) =>
            Keys[(root, key)] = values.ToDictionary(v => v.Name, v => v.Value);

        public object? GetValue(RegistryRoot root, string key, string name, bool use32BitView = false) =>
            Keys.TryGetValue((root, key), out var values) && values.TryGetValue(name, out var value) ? value : null;

        public IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string key, bool use32BitView = false) =>
            Keys.Keys.Where(k => k.Item1 == root && k.Item2.StartsWith(key + @"\", StringComparison.Ordinal) && !k.Item2[(key.Length + 1)..].Contains('\\'))
                .Select(k => k.Item2[(key.Length + 1)..]).ToList();

        public IReadOnlyList<string> GetValueNames(RegistryRoot root, string key, bool use32BitView = false) =>
            Keys.TryGetValue((root, key), out var values) ? values.Keys.ToList() : [];
    }

    private readonly Registry _registry = new();

    private DeviceReader Reader => new(_registry, new MemoryLog());

    [Fact]
    public void Lists_real_printers_and_shared_ones_but_not_the_ones_Windows_makes()
    {
        var key = DeviceReader.PrintersKey;
        _registry.Add(RegistryRoot.LocalMachine, $@"{key}\HP OfficeJet Pro 9010", ("Printer Driver", "HP OfficeJet Pro 9010 series PCL-3"));
        _registry.Add(RegistryRoot.LocalMachine, $@"{key}\Microsoft Print to PDF", ("Printer Driver", "Microsoft Print To PDF"));
        _registry.Add(RegistryRoot.LocalMachine, $@"{key}\Microsoft XPS Document Writer", ("Printer Driver", "Microsoft XPS Document Writer v4"));
        _registry.Add(RegistryRoot.LocalMachine, $@"{key}\OneNote (Desktop)", ("Printer Driver", "Send to Microsoft OneNote 16 Driver"));
        _registry.Add(RegistryRoot.LocalMachine, $@"{key}\Fax", ("Printer Driver", "Microsoft Shared Fax Driver"));
        _registry.Add(RegistryRoot.CurrentUser, $@"{DeviceReader.PrinterConnectionsKey}\,,OFFICE-PC,Laser");

        var printers = Reader.Printers();

        Assert.Equal(["HP OfficeJet Pro 9010", "\\\\OFFICE-PC\\Laser"], printers.Select(p => p.Name));
        Assert.Equal("HP OfficeJet Pro 9010 series PCL-3", printers[0].Driver);
        Assert.True(printers[1].IsNetwork);
    }

    [Fact]
    public void Reads_Bluetooth_device_names()
    {
        var key = DeviceReader.BluetoothKey;
        _registry.Add(RegistryRoot.LocalMachine, $@"{key}\a1b2c3d4e5f6", ("Name", Encoding.UTF8.GetBytes("Jo's earbuds\0")));
        _registry.Add(RegistryRoot.LocalMachine, $@"{key}\0a0b0c0d0e0f", ("Name", Encoding.UTF8.GetBytes("MX Master 3")));
        _registry.Add(RegistryRoot.LocalMachine, $@"{key}\ffffffffffff", ("Name", new byte[] { 0 }));
        _registry.Add(RegistryRoot.LocalMachine, $@"{key}\eeeeeeeeeeee", ("Name", Encoding.UTF8.GetBytes("MX Master 3\0")));

        Assert.Equal(["Jo's earbuds", "MX Master 3"], Reader.BluetoothDevices());
    }

    [Fact]
    public void Reads_the_maker_and_ignores_placeholders_on_built_PCs()
    {
        _registry.Add(RegistryRoot.LocalMachine, DeviceReader.BiosKey,
            ("SystemManufacturer", "To Be Filled By O.E.M."), ("SystemProductName", "To Be Filled By O.E.M."),
            ("BaseBoardManufacturer", "Micro-Star International Co., Ltd."), ("BaseBoardProduct", "MAG B650M MORTAR WIFI (MS-7D76)"));

        var maker = Reader.Maker();

        Assert.NotNull(maker);
        Assert.Null(maker.Manufacturer);
        Assert.Equal("MSI", MakerHelp.ForPc(maker)?.Name);
        Assert.StartsWith("This PC is built on a Micro-Star", SetupText.MakerText(maker, MakerHelp.ForPc(maker)), StringComparison.Ordinal);
    }

    [Fact]
    public void Has_no_maker_when_Windows_does_not_say() => Assert.Null(Reader.Maker());
}

public class MakerHelpTests
{
    [Theory]
    [InlineData("Dell Inc.", "Dell")]
    [InlineData("HP", "HP")]
    [InlineData("Hewlett-Packard", "HP")]
    [InlineData("LENOVO", "Lenovo")]
    [InlineData("ASUSTeK COMPUTER INC.", "ASUS")]
    [InlineData("Acer", "Acer")]
    [InlineData("Microsoft Corporation", "Microsoft")]
    public void Knows_the_big_PC_makers(string manufacturer, string expected) =>
        Assert.Equal(expected, MakerHelp.ForPc(new PcMaker(manufacturer, null, null, null))?.Name);

    [Fact]
    public void Doesnt_guess_an_unknown_maker() => Assert.Null(MakerHelp.ForPc(new PcMaker("Chillblast", "Fusion", null, null)));

    [Theory]
    [InlineData("Canon TS5100 series", "Canon")]
    [InlineData("EPSON ET-2810 Series", "Epson")]
    [InlineData("HP DeskJet 2700 series", "HP")]
    [InlineData("Brother MFC-L2710DW series", "Brother")]
    public void Knows_the_big_printer_makers(string driver, string expected) =>
        Assert.Equal(expected, MakerHelp.ForPrinter(new SavedPrinter("Printer", driver, false))?.Name);

    [Fact]
    public void Only_links_to_makers_own_secure_sites()
    {
        foreach (var manufacturer in new[] { "Dell", "HP", "Lenovo", "ASUS", "Acer", "MSI", "Gigabyte", "ASRock", "Microsoft" })
        {
            var support = MakerHelp.ForPc(new PcMaker(manufacturer, null, null, null));
            Assert.NotNull(support);
            Assert.StartsWith("https://", support.Address, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Setup_wording_reads_well()
    {
        var texts = new List<string>
        {
            SetupText.OldPcText(null), SetupText.OldPcText("OLD-PC"), SetupText.NoPrinters, SetupText.NoBluetooth, SetupText.AlreadyHere,
            SetupText.BluetoothHelp, SetupText.NoDriverProblems, SetupText.DriverSteps, SetupText.DriverWarning,
            SetupText.PrinterHelp(new SavedPrinter("Canon", "Canon TS5100 series", false)), SetupText.PrinterHelp(new SavedPrinter(@"\\PC\P", null, true)),
            SetupText.MakerText(null, null),
        };
        texts.AddRange(SetupText.Checklist);
        texts.AddRange(new[] { 1, 10, 28, 43 }.Select(code => SetupText.Problem(new DeviceProblem("x", code))));

        Assert.All(texts, t => Assert.True(WordingRules.Passes(t), t));
    }
}

public class ManifestDeviceTests
{
    [Fact]
    public void Printers_and_Bluetooth_devices_survive_the_details_file_and_older_files_still_load()
    {
        var manifest = new AMNewPC.Core.Backup.BackupManifest
        {
            AppVersion = "0.5.0", Created = DateTimeOffset.Now, PcName = "OLD-PC", UserName = "jo", Complete = true,
            Folders = [], Files = [], Programs = [],
            Printers = [new SavedPrinter("Canon", "Canon TS5100 series", false)],
            BluetoothDevices = ["Jo's earbuds"],
        };

        var back = AMNewPC.Core.Backup.BackupManifest.FromJson(manifest.ToJson())!;

        Assert.Equal(manifest.Printers, back.Printers);
        Assert.Equal(["Jo's earbuds"], back.BluetoothDevices);

        var older = AMNewPC.Core.Backup.BackupManifest.FromJson(
            """{"formatVersion":1,"appVersion":"0.4.0","created":"2026-12-27T00:00:00+00:00","pcName":"X","userName":"x","complete":true,"folders":[],"files":[],"programs":[]}""")!;
        Assert.Null(older.Printers);
        Assert.Null(older.BluetoothDevices);
    }
}

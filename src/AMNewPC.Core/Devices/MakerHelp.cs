using System.Text.RegularExpressions;

namespace AMNewPC.Core.Devices;

/// <summary>Where a maker keeps its drivers. Only makers' own sites, never driver download sites.</summary>
/// <param name="App">The maker's own app for drivers and updates, if it has one.</param>
public sealed record MakerSupport(string Name, string? App, string Address);

/// <summary>Matches a PC or printer to its maker's support site.</summary>
public static class MakerHelp
{
    private static readonly (string Pattern, MakerSupport Support)[] PcMakers =
    [
        (@"\bDell\b|Alienware", new("Dell", "SupportAssist", "https://www.dell.com/support")),
        (@"\bHP\b|Hewlett", new("HP", "HP Support Assistant", "https://support.hp.com")),
        (@"Lenovo", new("Lenovo", "Lenovo Vantage", "https://pcsupport.lenovo.com")),
        (@"\bASUS", new("ASUS", "MyASUS", "https://www.asus.com/support")),
        (@"\bAcer\b", new("Acer", "Acer Care Center", "https://www.acer.com/gb-en/support")),
        (@"\bMSI\b|Micro-Star", new("MSI", "MSI Center", "https://www.msi.com")),
        (@"Gigabyte", new("Gigabyte", null, "https://www.gigabyte.com/uk/Support")),
        (@"ASRock", new("ASRock", null, "https://www.asrock.com/support/")),
        (@"Microsoft", new("Microsoft", null, "https://support.microsoft.com")),
    ];

    private static readonly (string Pattern, MakerSupport Support)[] PrinterMakers =
    [
        (@"\bHP\b|Hewlett|OfficeJet|DeskJet|LaserJet|ENVY", new("HP", "HP Smart", "https://support.hp.com")),
        (@"Canon|PIXMA|i-SENSYS", new("Canon", "Canon PRINT", "https://www.canon.co.uk")),
        (@"Epson|EcoTank|WorkForce", new("Epson", "Epson Smart Panel", "https://www.epson.co.uk")),
        (@"Brother", new("Brother", "Brother Mobile Connect", "https://support.brother.com")),
    ];

    /// <summary>The PC's maker, or for a PC someone built, its motherboard's maker.</summary>
    public static MakerSupport? ForPc(PcMaker? maker) =>
        maker is null ? null : Find(PcMakers, maker.Manufacturer) ?? Find(PcMakers, maker.BoardManufacturer);

    public static MakerSupport? ForPrinter(SavedPrinter printer) => Find(PrinterMakers, printer.Driver) ?? Find(PrinterMakers, printer.Name);

    private static MakerSupport? Find((string Pattern, MakerSupport Support)[] makers, string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? null
            : makers.FirstOrDefault(m => Regex.IsMatch(text, m.Pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).Support;
}

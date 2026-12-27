using System.Text;
using System.Text.RegularExpressions;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Platform;

namespace AMNewPC.Core.Devices;

/// <summary>Reads printers, Bluetooth devices and the PC's maker from Windows' settings. Only reads.</summary>
public sealed partial class DeviceReader(IRegistryReader registry, IAppLog log) : IDeviceReader
{
    public const string PrintersKey = @"SYSTEM\CurrentControlSet\Control\Print\Printers";
    public const string PrinterConnectionsKey = @"Printers\Connections";
    public const string BluetoothKey = @"SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices";
    public const string BiosKey = @"HARDWARE\DESCRIPTION\System\BIOS";

    // Printers Windows makes for itself, which aren't real printers.
    [GeneratedRegex(@"PDF|XPS|OneNote|\bFax\b|Send to", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BuiltInPrinter();

    // What a PC someone built (rather than bought) says instead of its maker.
    [GeneratedRegex(@"^(System manufacturer|System Product Name|To be filled by O\.?E\.?M\.?|Default string|O\.?E\.?M\.?|Not Applicable|None)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    public IReadOnlyList<SavedPrinter> Printers()
    {
        var printers = new List<SavedPrinter>();
        foreach (var name in registry.GetSubKeyNames(RegistryRoot.LocalMachine, PrintersKey))
        {
            var driver = registry.GetString(RegistryRoot.LocalMachine, $@"{PrintersKey}\{name}", "Printer Driver");
            if (BuiltInPrinter().IsMatch(name) || (driver is not null && BuiltInPrinter().IsMatch(driver)))
            {
                continue;
            }

            printers.Add(new SavedPrinter(name, driver, false));
        }

        // Shared printers are kept per account, as ",,server,printer".
        foreach (var connection in registry.GetSubKeyNames(RegistryRoot.CurrentUser, PrinterConnectionsKey))
        {
            var parts = connection.Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2)
            {
                printers.Add(new SavedPrinter($@"\\{parts[0]}\{parts[1]}", null, true));
            }
        }

        log.Info($"Printers: {(printers.Count == 0 ? "none" : string.Join("; ", printers.Select(p => $"{p.Name} ({p.Driver ?? "shared"})")))}.");
        return printers.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public IReadOnlyList<string> BluetoothDevices()
    {
        var names = new List<string>();
        foreach (var address in registry.GetSubKeyNames(RegistryRoot.LocalMachine, BluetoothKey))
        {
            // Windows keeps the name as UTF-8 bytes, usually ending in a zero.
            if (registry.GetValue(RegistryRoot.LocalMachine, $@"{BluetoothKey}\{address}", "Name") is byte[] bytes
                && Encoding.UTF8.GetString(bytes).TrimEnd('\0').Trim() is { Length: > 0 } name)
            {
                names.Add(name);
            }
        }

        var distinct = names.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        log.Info($"Bluetooth devices: {(distinct.Count == 0 ? "none" : string.Join("; ", distinct))}.");
        return distinct;
    }

    public PcMaker? Maker()
    {
        string? Read(string name) =>
            registry.GetString(RegistryRoot.LocalMachine, BiosKey, name)?.Trim() is { Length: > 0 } value && !Placeholder().IsMatch(value) ? value : null;

        var maker = new PcMaker(Read("SystemManufacturer"), Read("SystemProductName"), Read("BaseBoardManufacturer"), Read("BaseBoardProduct"));
        log.Info($"This PC: {maker.Manufacturer} {maker.Model}, board {maker.BoardManufacturer} {maker.BoardModel}.");
        return maker is { Manufacturer: null, BoardManufacturer: null } ? null : maker;
    }
}

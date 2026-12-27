namespace AMNewPC.Core.Devices;

/// <summary>A printer set up on a PC.</summary>
/// <param name="Driver">The driver's name, such as "HP OfficeJet Pro 9010 series PCL-3". Often says the printer's maker and model.</param>
/// <param name="IsNetwork">Shared from another computer or a print server, rather than set up on this PC.</param>
public sealed record SavedPrinter(string Name, string? Driver, bool IsNetwork);

/// <summary>Who made the PC, and its model. A PC someone built has the motherboard's maker instead.</summary>
public sealed record PcMaker(string? Manufacturer, string? Model, string? BoardManufacturer, string? BoardModel);

/// <summary>A part of the PC that Windows says isn't working properly, usually because it needs a driver.</summary>
/// <param name="Code">Windows' own problem code for the device, such as 28 for "no driver installed".</param>
public sealed record DeviceProblem(string Name, int Code);

/// <summary>Reads the printers, Bluetooth devices and maker of this PC. Only reads.</summary>
public interface IDeviceReader
{
    IReadOnlyList<SavedPrinter> Printers();

    IReadOnlyList<string> BluetoothDevices();

    PcMaker? Maker();
}

/// <summary>Finds parts of this PC that need a driver. Only reads.</summary>
public interface IDeviceProblems
{
    IReadOnlyList<DeviceProblem> Find();
}

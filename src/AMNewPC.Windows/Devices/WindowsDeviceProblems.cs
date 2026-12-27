using System.Management;
using AMNewPC.Core.Devices;
using AMNewPC.Core.Logging;

namespace AMNewPC.Windows.Devices;

/// <summary>Lists the parts of this PC that Windows says aren't working, the same ones Device Manager marks. Only reads.</summary>
public sealed class WindowsDeviceProblems(IAppLog log) : IDeviceProblems
{
    // Turned off on purpose by the person or Windows, so not a missing driver.
    private const int Disabled = 22;

    public IReadOnlyList<DeviceProblem> Find()
    {
        var problems = new List<DeviceProblem>();
        try
        {
            using var search = new ManagementObjectSearcher("SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0");
            using var results = search.Get();
            foreach (var device in results.Cast<ManagementObject>())
            {
                using (device)
                {
                    var code = Convert.ToInt32(device["ConfigManagerErrorCode"] ?? 0, System.Globalization.CultureInfo.InvariantCulture);
                    var name = device["Name"] as string;
                    if (code != Disabled)
                    {
                        problems.Add(new DeviceProblem(string.IsNullOrWhiteSpace(name) ? "Unknown device" : name, code));
                    }
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            log.Warning($"Couldn't check the PC's parts for missing drivers: {ex.Message}");
        }

        log.Info($"Parts needing attention: {(problems.Count == 0 ? "none" : string.Join("; ", problems.Select(p => $"{p.Name} (code {p.Code})")))}.");
        return problems;
    }
}

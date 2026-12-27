using System.Diagnostics;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Platform;

namespace AMNewPC.Windows.Platform;

/// <summary>Opens folders in File Explorer and files in their usual program.</summary>
public sealed class WindowsShell(IAppLog log) : IShell
{
    public void OpenFolder(string path) => Start("explorer.exe", path);

    public void OpenFile(string path) => Start(path, null);

    public void OpenWebsite(string address)
    {
        if (address.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            Start(address, null);
        }
    }

    public void OpenSettings(SettingsPage page) => Start(SettingsPages.Address(page), null);

    private void Start(string target, string? argument)
    {
        try
        {
            var start = new ProcessStartInfo(target) { UseShellExecute = true };
            if (argument is not null)
            {
                start.ArgumentList.Add(argument);
            }

            using var _ = Process.Start(start);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            log.Warning($"Couldn't open {argument ?? target}.", ex);
        }
    }
}

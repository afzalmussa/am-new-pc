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

    public IDisposable StayAwake()
    {
        // The screen may still turn off. Only sleep is held off, and only while this thread asks.
        SetThreadExecutionState(EsContinuous | EsSystemRequired);
        log.Info("Asked Windows not to sleep while the transfer runs.");
        return new Awake();
    }

    private const uint EsContinuous = 0x80000000;
    private const uint EsSystemRequired = 0x00000001;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint SetThreadExecutionState(uint flags);

    private sealed class Awake : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (!_done)
            {
                _done = true;
                SetThreadExecutionState(EsContinuous);
            }
        }
    }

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

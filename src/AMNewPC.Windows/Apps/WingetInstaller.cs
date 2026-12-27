using System.Diagnostics;
using AMNewPC.Core.Apps;
using AMNewPC.Core.Logging;

namespace AMNewPC.Windows.Apps;

/// <summary>Runs winget, Windows' own installer, with no window of its own. Everything it says goes in the log.</summary>
/// <param name="workFolder">Where winget writes its list of installed programs for a moment. The app's own folder, never the person's.</param>
public sealed class WingetInstaller(IAppLog log, string workFolder) : IAppInstaller, IWingetPackages
{
    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var exitCode = await RunAsync(Winget.VersionArguments, timeout.Token);
            log.Info($"winget answered with exit code {exitCode}.");
            return exitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or OperationCanceledException)
        {
            log.Warning($"winget isn't available on this PC: {ex.Message}");
            return false;
        }
    }

    public async Task<InstallResult> InstallAsync(CatalogueApp app, CancellationToken cancellationToken = default)
    {
        log.Info($"Installing {app.Name} ({app.Id}) with winget.");
        try
        {
            // Not cancelled part way: stopping an installer half way through can leave an app broken.
            var exitCode = await RunAsync(Winget.InstallArguments(app.Id), CancellationToken.None);
            var outcome = Winget.Meaning(exitCode);
            log.Info($"{app.Name}: exit code 0x{unchecked((uint)exitCode):X8}, {outcome}.");
            return new InstallResult(app, outcome, exitCode);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            log.Error($"Couldn't run winget for {app.Name}.", ex);
            return new InstallResult(app, InstallOutcome.Failed);
        }
    }

    public async Task<IReadOnlyList<string>?> InstalledAsync(CancellationToken cancellationToken = default)
    {
        var file = Path.Combine(workFolder, $"winget-list-{Guid.NewGuid():N}.json");
        try
        {
            Directory.CreateDirectory(workFolder);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            // The first time winget runs it may fetch its catalogue, which can take a while on a slow connection.
            timeout.CancelAfter(TimeSpan.FromMinutes(3));
            var exitCode = await RunAsync(WingetExport.Arguments(file), timeout.Token, quiet: true);
            if (!File.Exists(file))
            {
                log.Warning($"winget didn't list the installed programs (exit code 0x{unchecked((uint)exitCode):X8}).");
                return null;
            }

            var ids = WingetExport.Parse(await File.ReadAllTextAsync(file, cancellationToken));
            log.Info($"winget matched {ids.Count} installed programs: {string.Join(", ", ids)}.");
            return ids;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or OperationCanceledException
                                       or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            log.Warning($"Couldn't get the list of installed programs from winget: {ex.Message}");
            return null;
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken, bool quiet = false)
    {
        var start = new ProcessStartInfo(Winget.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("winget didn't start.");
        // Listing programs prints a line for every program winget doesn't know, which isn't worth keeping.
        if (!quiet)
        {
            process.OutputDataReceived += (_, e) => Log(e.Data);
        }

        process.ErrorDataReceived += (_, e) => Log(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Only the version check and the programs list are ever cancelled, and neither changes anything.
            try
            {
                process.Kill();
            }
            catch (InvalidOperationException)
            {
            }

            throw;
        }

        return process.ExitCode;
    }

    private void Log(string? line)
    {
        // winget draws progress bars with lines of block characters. Those aren't worth keeping.
        if (!string.IsNullOrWhiteSpace(line) && line.Trim().Trim('-', '\\', '|', '/', '█', '▒', ' ').Length > 0)
        {
            log.Info($"winget: {line.Trim()}");
        }
    }
}

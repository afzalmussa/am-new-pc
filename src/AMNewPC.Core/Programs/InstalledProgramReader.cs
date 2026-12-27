using System.Text.RegularExpressions;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Platform;

namespace AMNewPC.Core.Programs;

/// <summary>
/// Reads the list Windows keeps for Settings > Apps > Installed apps: the "Uninstall" keys for 64-bit
/// and 32-bit programs, and for programs installed just for this account. Only reads.
/// </summary>
public sealed partial class InstalledProgramReader(IRegistryReader registry, IAppLog log) : IInstalledPrograms
{
    internal const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private static readonly string[] UpdateReleaseTypes = ["Update", "Hotfix", "Security Update", "Service Pack", "Update Rollup"];

    public IReadOnlyList<InstalledProgram> Read()
    {
        var found = new Dictionary<string, InstalledProgram>(StringComparer.OrdinalIgnoreCase);

        foreach (var (root, use32Bit) in new[] { (RegistryRoot.LocalMachine, false), (RegistryRoot.LocalMachine, true), (RegistryRoot.CurrentUser, false) })
        {
            foreach (var subKey in registry.GetSubKeyNames(root, UninstallKey, use32Bit))
            {
                var program = ReadOne(root, $@"{UninstallKey}\{subKey}", use32Bit);
                if (program is null)
                {
                    continue;
                }

                // The same program can be listed twice (for example 32-bit and 64-bit parts). Keep the one with a version.
                if (!found.TryGetValue(program.Name, out var existing) || (existing.Version is null && program.Version is not null))
                {
                    found[program.Name] = program;
                }
            }
        }

        var list = found.Values
            .OrderBy(p => p.Kind)
            .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        log.Info($"Found {list.Count} installed programs: {list.Count(p => p.Kind == ProgramKind.App)} apps, " +
                 $"{list.Count(p => p.Kind == ProgramKind.BehindTheScenes)} behind-the-scenes parts, {list.Count(p => p.Kind == ProgramKind.Driver)} drivers.");
        return list;
    }

    private InstalledProgram? ReadOne(RegistryRoot root, string key, bool use32Bit)
    {
        var name = Clean(registry.GetValue(root, key, "DisplayName", use32Bit) as string);
        if (name is null)
        {
            return null;
        }

        // Hidden parts of other programs, and Windows updates, aren't shown in Settings either.
        if (registry.GetValue(root, key, "SystemComponent", use32Bit) is int and 1
            || Clean(registry.GetValue(root, key, "ParentKeyName", use32Bit) as string) is not null
            || UpdateReleaseTypes.Contains(registry.GetValue(root, key, "ReleaseType", use32Bit) as string, StringComparer.OrdinalIgnoreCase)
            || WindowsUpdateName().IsMatch(name))
        {
            return null;
        }

        var publisher = Clean(registry.GetValue(root, key, "Publisher", use32Bit) as string);
        var version = Clean(registry.GetValue(root, key, "DisplayVersion", use32Bit) as string);
        return new InstalledProgram(name, publisher, version, KindOf(name, publisher))
        {
            JustThisAccount = root == RegistryRoot.CurrentUser,
        };
    }

    internal static ProgramKind KindOf(string name, string? publisher)
    {
        if (DriverName().IsMatch(name))
        {
            return ProgramKind.Driver;
        }

        if (BehindTheScenesName().IsMatch(name))
        {
            return ProgramKind.BehindTheScenes;
        }

        return ProgramKind.App;
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    [GeneratedRegex(@"\(KB\d{6,}\)|^(?:Security )?Update for |^Hotfix for ", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsUpdateName();

    [GeneratedRegex(@"\bdrivers?\b|^Intel\(R\) (?:Management Engine|Chipset|Serial IO|Rapid Storage|Wireless Bluetooth|PROSet)|^Realtek |^NVIDIA (?:Graphics Driver|HD Audio|PhysX|FrameView)|^AMD (?:Chipset|Software)|^Synaptics |^Elan |^Conexant |^Dolby |^Waves MaxxAudio", RegexOptions.IgnoreCase)]
    private static partial Regex DriverName();

    [GeneratedRegex(@"^Microsoft Visual C\+\+ |^Microsoft \.NET|^Microsoft ASP\.NET|^Microsoft Windows Desktop Runtime|^Microsoft Edge WebView2|^Microsoft Update Health Tools|^Update for Windows|^Windows Software Development Kit|^Windows SDK|^Microsoft GameInput|^Java(?:\(TM\))? \d+ Update|^Java Auto Updater|^Python \d.* (?:Core Interpreter|Standard Library|Executables|Development Libraries|Documentation|Test Suite|pip Bootstrap|Tcl/Tk Support|Utility Scripts|Add to Path)|^vs_|^Microsoft Windows SDK|^Windows PC Health Check|^Microsoft Intune", RegexOptions.IgnoreCase)]
    private static partial Regex BehindTheScenesName();
}

using System.Text.Json;
using System.Text.RegularExpressions;
using AMNewPC.Core.Programs;

namespace AMNewPC.Core.Apps;

/// <summary>
/// Asks winget, Windows' own installer, which of the installed programs it knows exactly. winget matches
/// them itself, so nothing is guessed from a program's name. Behind an interface so it can be faked in tests.
/// </summary>
public interface IWingetPackages
{
    /// <summary>The winget ids of the programs on this PC that winget can install, or null if winget isn't working.</summary>
    Task<IReadOnlyList<string>?> InstalledAsync(CancellationToken cancellationToken = default);
}

/// <summary>The "winget export" command and its file. Kept here so it can be tested on any PC.</summary>
public static class WingetExport
{
    /// <summary>Writes the list of installed programs that winget's own catalogue has, by exact id.</summary>
    public static IReadOnlyList<string> Arguments(string file) =>
    [
        "export", "--output", file, "--source", "winget", "--accept-source-agreements", "--disable-interactivity",
    ];

    /// <exception cref="JsonException">The file is damaged.</exception>
    public static IReadOnlyList<string> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var ids = new List<string>();
        if (!document.RootElement.TryGetProperty("Sources", out var sources) || sources.ValueKind != JsonValueKind.Array)
        {
            return ids;
        }

        foreach (var source in sources.EnumerateArray())
        {
            if (source.TryGetProperty("SourceDetails", out var details)
                && details.TryGetProperty("Name", out var name)
                && !string.Equals(name.GetString(), "winget", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!source.TryGetProperty("Packages", out var packages) || packages.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var package in packages.EnumerateArray())
            {
                if (package.TryGetProperty("PackageIdentifier", out var id) && id.GetString() is { Length: > 0 } text
                    && !ids.Contains(text, StringComparer.OrdinalIgnoreCase))
                {
                    ids.Add(text);
                }
            }
        }

        return ids;
    }
}

/// <summary>Why a program from the old PC isn't offered for reinstalling.</summary>
public enum LeftOffReason
{
    /// <summary>Parts other programs need, such as Visual C++ or .NET. Programs bring these back themselves.</summary>
    HelperPart,

    /// <summary>Comes with Windows, such as Edge or OneDrive.</summary>
    ComesWithWindows,

    /// <summary>Drivers and tools made for the old PC's own parts.</summary>
    OldPcParts,

    /// <summary>Lets someone else control the PC. Scammers often ask people to install these, so they're never installed for you.</summary>
    RemoteControl,
}

/// <summary>A program from the old PC that can be installed again.</summary>
/// <param name="Id">Its exact winget id, as winget reported it on the old PC.</param>
/// <param name="Name">What to call it on screen.</param>
/// <param name="OldName">Its name in the old PC's programs list, when it could be paired up. Shown so the person can check the match.</param>
/// <param name="IsHere">Already on this PC.</param>
public sealed record ReinstallItem(string Id, string Name, string? OldName, bool IsHere);

public sealed record LeftOffProgram(string Id, string Name, LeftOffReason Reason);

public sealed record ReinstallPlan(IReadOnlyList<ReinstallItem> Items, IReadOnlyList<LeftOffProgram> LeftOff, IReadOnlySet<string> PairedOldNames);

/// <summary>
/// Works out what can be reinstalled from the old PC's winget list. Programs that are on the Pick your apps
/// list are left to that list. Helper parts, Windows' own programs, drivers for the old PC's parts and
/// remote control programs are left off, with the reason.
/// </summary>
public static class ReinstallPlanner
{
    private static readonly string[] HelperPrefixes =
    [
        "Microsoft.VCRedist", "Microsoft.VCLibs", "Microsoft.DotNet", "Microsoft.WindowsAppRuntime", "Microsoft.UI.Xaml",
        "Microsoft.DirectX", "Microsoft.EdgeWebView2Runtime", "Microsoft.WindowsDesktopRuntime", "Microsoft.AspNetCore",
    ];

    private static readonly string[] WindowsPrefixes =
    [
        "Microsoft.Edge", "Microsoft.OneDrive", "Microsoft.AppInstaller", "Microsoft.WindowsTerminal",
    ];

    /// <summary>Makers whose programs are drivers or tools for a PC's own parts.</summary>
    private static readonly HashSet<string> PartsMakers = new(StringComparer.OrdinalIgnoreCase)
    {
        "Intel", "Realtek", "AMD", "Nvidia", "Dell", "HP", "Lenovo", "ASUS", "Acer", "MSI", "Gigabyte", "ASRock",
        "Synaptics", "ELAN", "Qualcomm", "Broadcom", "Killer", "RivetNetworks", "Conexant", "Waves",
    };

    /// <summary>Remote control programs, matched anywhere in the id.</summary>
    private static readonly string[] RemoteControlWords =
    [
        "teamviewer", "anydesk", "rustdesk", "splashtop", "logmein", "screenconnect", "connectwise", "ultraviewer",
        "supremo", "vnc", "aeroadmin", "dwservice", "zoho.assist", "remoteutilities", "ammyy", "getscreen", "iperius",
    ];

    public static ReinstallPlan Plan(
        IReadOnlyList<string> oldIds,
        IReadOnlyList<InstalledProgram> oldPrograms,
        AppCatalogue catalogue,
        IReadOnlyCollection<string>? idsHere)
    {
        var items = new List<ReinstallItem>();
        var leftOff = new List<LeftOffProgram>();
        var paired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var oldApps = oldPrograms.Where(p => p.Kind == ProgramKind.App).ToList();

        foreach (var id in oldIds.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (catalogue.Apps.Any(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var old = Pair(id, oldApps);
            if (old is not null)
            {
                paired.Add(old.Name);
            }

            var name = old?.Name ?? DisplayName(id);
            if (Reason(id) is { } reason)
            {
                leftOff.Add(new LeftOffProgram(id, name, reason));
                continue;
            }

            var here = idsHere?.Contains(id, StringComparer.OrdinalIgnoreCase) ?? false;
            items.Add(new ReinstallItem(id, name, old?.Name, here));
        }

        return new ReinstallPlan(
            items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            leftOff.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            paired);
    }

    public static LeftOffReason? Reason(string id)
    {
        var lower = id.ToLowerInvariant();
        if (RemoteControlWords.Any(lower.Contains))
        {
            return LeftOffReason.RemoteControl;
        }

        if (HelperPrefixes.Any(p => id.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            return LeftOffReason.HelperPart;
        }

        if (WindowsPrefixes.Any(p => id.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            return LeftOffReason.ComesWithWindows;
        }

        var maker = id.Split('.')[0];
        return PartsMakers.Contains(maker) ? LeftOffReason.OldPcParts : null;
    }

    /// <summary>
    /// Finds the old PC's program that a winget id most likely is, only to show the person its old name
    /// next to what will be installed. Installing always uses the exact id winget reported, never this.
    /// </summary>
    public static InstalledProgram? Pair(string id, IReadOnlyList<InstalledProgram> oldApps)
    {
        var parts = id.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return null;
        }

        var product = Squash(parts[1]);
        if (product.Length < 3)
        {
            return null;
        }

        var maker = Squash(parts[0]);
        var candidates = oldApps.Where(p => Squash(p.Name).Contains(product, StringComparison.Ordinal)).ToList();
        return candidates.FirstOrDefault(p => p.Publisher is not null && Squash(p.Publisher).Contains(maker, StringComparison.Ordinal))
               ?? candidates.MinBy(p => p.Name.Length);
    }

    /// <summary>A readable name made from a winget id, such as "Visual Studio Code" from "Microsoft.VisualStudioCode".</summary>
    public static string DisplayName(string id)
    {
        var parts = id.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return id;
        }

        var words = new List<string>();
        foreach (var part in parts.Skip(1))
        {
            if (Regex.IsMatch(part, "^[a-z]{2}(-[A-Za-z]{2})?$"))
            {
                // A language such as "en-GB".
                continue;
            }

            if (part.All(char.IsDigit) && words.Count > 0 && words[^1].Length > 0 && char.IsDigit(words[^1][^1]))
            {
                words[^1] += "." + part;
                continue;
            }

            words.Add(Regex.Replace(part, "(?<=[a-z])(?=[A-Z])", " "));
        }

        return words.Count == 0 ? id : string.Join(' ', words);
    }

    private static string Squash(string text) => new(text.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}

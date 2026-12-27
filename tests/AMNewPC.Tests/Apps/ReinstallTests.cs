using AMNewPC.Core.Apps;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Programs;
using AMNewPC.Core.Wording;

namespace AMNewPC.Tests.Apps;

public class ReinstallTests
{
    private static readonly AppCatalogue Catalogue = AppCatalogue.Parse("""
        { "categories": [ { "name": "Web browsers", "apps": [
            { "id": "Mozilla.Firefox", "name": "Firefox", "description": "Mozilla's web browser.", "matches": ["^Mozilla Firefox"] } ] } ] }
        """);

    private static InstalledProgram App(string name, string? publisher = null) => new(name, publisher, null, ProgramKind.App);

    [Fact]
    public void Reads_the_ids_from_a_winget_export_file()
    {
        const string json = """
            {
              "$schema": "https://aka.ms/winget-packages.schema.2.0.json",
              "CreationDate": "2026-12-27T17:00:00.000-00:00",
              "Sources": [
                { "Packages": [ { "PackageIdentifier": "Mozilla.Firefox" }, { "PackageIdentifier": "Microsoft.VisualStudioCode" },
                                { "PackageIdentifier": "mozilla.firefox" } ],
                  "SourceDetails": { "Argument": "https://cdn.winget.microsoft.com/cache", "Identifier": "Microsoft.Winget.Source_8wekyb3d8bbwe", "Name": "winget", "Type": "Microsoft.PreIndexed.Package" } },
                { "Packages": [ { "PackageIdentifier": "9WZDNCRFJ3TJ" } ],
                  "SourceDetails": { "Name": "msstore" } }
              ],
              "WinGetVersion": "1.9.25200"
            }
            """;

        Assert.Equal(["Mozilla.Firefox", "Microsoft.VisualStudioCode"], WingetExport.Parse(json));
    }

    [Fact]
    public void An_export_with_no_sources_has_no_ids() => Assert.Empty(WingetExport.Parse("{}"));

    [Fact]
    public void The_export_command_only_reads_from_winget_and_never_asks_questions()
    {
        var arguments = WingetExport.Arguments(@"C:\x\list.json");

        Assert.Equal("export", arguments[0]);
        Assert.Contains("--disable-interactivity", arguments);
        Assert.Equal("winget", arguments[arguments.ToList().IndexOf("--source") + 1]);
        Assert.Equal(@"C:\x\list.json", arguments[arguments.ToList().IndexOf("--output") + 1]);
    }

    [Theory]
    [InlineData("Microsoft.VCRedist.2015+.x64", LeftOffReason.HelperPart)]
    [InlineData("Microsoft.DotNet.DesktopRuntime.8", LeftOffReason.HelperPart)]
    [InlineData("Microsoft.EdgeWebView2Runtime", LeftOffReason.HelperPart)]
    [InlineData("Microsoft.Edge", LeftOffReason.ComesWithWindows)]
    [InlineData("Microsoft.OneDrive", LeftOffReason.ComesWithWindows)]
    [InlineData("Intel.IntelDriverAndSupportAssistant", LeftOffReason.OldPcParts)]
    [InlineData("Realtek.AudioConsole", LeftOffReason.OldPcParts)]
    [InlineData("TeamViewer.TeamViewer", LeftOffReason.RemoteControl)]
    [InlineData("AnyDesk.AnyDesk", LeftOffReason.RemoteControl)]
    [InlineData("RustDesk.RustDesk", LeftOffReason.RemoteControl)]
    [InlineData("GlavSoft.TightVNC", LeftOffReason.RemoteControl)]
    public void Leaves_off_helpers_Windows_own_programs_old_PC_drivers_and_remote_control(string id, LeftOffReason reason) =>
        Assert.Equal(reason, ReinstallPlanner.Reason(id));

    [Theory]
    [InlineData("Microsoft.VisualStudioCode")]
    [InlineData("Spotify.Spotify")]
    [InlineData("Microsoft.Teams")]
    [InlineData("Valve.Steam")]
    public void Offers_everyday_programs(string id) => Assert.Null(ReinstallPlanner.Reason(id));

    [Theory]
    [InlineData("Microsoft.VisualStudioCode", "Visual Studio Code")]
    [InlineData("Python.Python.3.12", "Python 3.12")]
    [InlineData("Mozilla.Thunderbird.en-GB", "Thunderbird")]
    [InlineData("Spotify.Spotify", "Spotify")]
    [InlineData("Odd", "Odd")]
    public void Makes_a_readable_name_from_an_id(string id, string name) => Assert.Equal(name, ReinstallPlanner.DisplayName(id));

    [Fact]
    public void Pairs_an_id_with_the_old_PC_program_preferring_the_same_maker()
    {
        var old = new[] { App("Steam Deck Tools"), App("Steam", "Valve Corporation"), App("7-Zip 24.08 (x64)", "Igor Pavlov") };

        Assert.Equal("Steam", ReinstallPlanner.Pair("Valve.Steam", old)?.Name);
        Assert.Equal("7-Zip 24.08 (x64)", ReinstallPlanner.Pair("7zip.7zip", old)?.Name);
        Assert.Null(ReinstallPlanner.Pair("Spotify.Spotify", old));
    }

    [Fact]
    public void Plans_the_reinstall()
    {
        var oldPrograms = new[]
        {
            App("Microsoft Visual Studio Code (User)", "Microsoft Corporation"),
            App("Mozilla Firefox (x64 en-GB)", "Mozilla"),
            App("Spotify", "Spotify AB"),
            App("TeamViewer", "TeamViewer"),
        };
        string[] oldIds =
        [
            "Spotify.Spotify", "Microsoft.VisualStudioCode", "Mozilla.Firefox", "TeamViewer.TeamViewer",
            "Microsoft.VCRedist.2015+.x64", "Microsoft.Edge", "Intel.IntelDriverAndSupportAssistant", "Obsidian.Obsidian",
        ];

        var plan = ReinstallPlanner.Plan(oldIds, oldPrograms, Catalogue, idsHere: ["spotify.spotify"]);

        // Firefox is on the Pick your apps list, so it's left to that list.
        Assert.Equal(
            [
                new ReinstallItem("Microsoft.VisualStudioCode", "Microsoft Visual Studio Code (User)", "Microsoft Visual Studio Code (User)", false),
                new ReinstallItem("Obsidian.Obsidian", "Obsidian", null, false),
                new ReinstallItem("Spotify.Spotify", "Spotify", "Spotify", true),
            ],
            plan.Items);
        Assert.Equal(
            [LeftOffReason.OldPcParts, LeftOffReason.ComesWithWindows, LeftOffReason.HelperPart, LeftOffReason.RemoteControl],
            plan.LeftOff.OrderBy(l => l.Id, StringComparer.Ordinal).Select(l => l.Reason));
        Assert.Contains("TeamViewer", plan.PairedOldNames);
        Assert.Contains("Spotify", plan.PairedOldNames);
    }

    [Fact]
    public void Says_what_was_left_off_and_why()
    {
        var text = AppsText.LeftOff(
        [
            new LeftOffProgram("Microsoft.VCRedist.2015+.x64", "Visual C++", LeftOffReason.HelperPart),
            new LeftOffProgram("Microsoft.DotNet.DesktopRuntime.8", ".NET", LeftOffReason.HelperPart),
            new LeftOffProgram("Microsoft.Edge", "Edge", LeftOffReason.ComesWithWindows),
            new LeftOffProgram("Intel.X", "Intel thing", LeftOffReason.OldPcParts),
            new LeftOffProgram("TeamViewer.TeamViewer", "TeamViewer", LeftOffReason.RemoteControl),
        ]);

        Assert.StartsWith("Left off on purpose: 2 parts other programs need, which come back by themselves, 1 program that comes with Windows", text, StringComparison.Ordinal);
        Assert.Contains("1 driver or tool made for", text, StringComparison.Ordinal);
        Assert.Contains("TeamViewer isn't reinstalled.", text, StringComparison.Ordinal);
        Assert.Equal("", AppsText.LeftOff([]));
    }

    [Fact]
    public void Reinstall_wording_follows_the_rules()
    {
        var item = new ReinstallItem("Obsidian.Obsidian", "Obsidian", null, false);
        foreach (var text in new[]
                 {
                     AppsText.ReinstallIntro("OLD-PC", true), AppsText.ReinstallIntro("OLD-PC", false), AppsText.ReinstallDetail(item),
                     AppsText.ReinstallDetail(item with { OldName = "Obsidian" }), AppsText.NoReinstallList,
                     AppsText.LeftOff([new LeftOffProgram("AnyDesk.AnyDesk", "AnyDesk", LeftOffReason.RemoteControl), new LeftOffProgram("Intel.X", "X", LeftOffReason.OldPcParts)]),
                 })
        {
            Assert.Empty(WordingRules.Check(text));
        }

        Assert.Contains("£39.99", AppsText.ReinstallIntro("OLD-PC", false), StringComparison.Ordinal);
    }

    [Fact]
    public void The_backup_details_keep_the_winget_list_and_older_backups_have_none()
    {
        var manifest = new BackupManifest
        {
            AppVersion = "0.7.0", Created = DateTimeOffset.Now, PcName = "OLD-PC", UserName = "jo", Complete = true,
            Folders = [], Files = [], Programs = [], WingetPackages = ["Spotify.Spotify"],
        };

        Assert.Equal(["Spotify.Spotify"], BackupManifest.FromJson(manifest.ToJson())!.WingetPackages);
        Assert.Null(BackupManifest.FromJson(manifest.ToJson().Replace("\"wingetPackages\"", "\"somethingElse\"", StringComparison.Ordinal))!.WingetPackages);
    }
}

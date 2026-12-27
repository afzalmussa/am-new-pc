using System.Text.RegularExpressions;
using AMNewPC.Core.Apps;
using AMNewPC.Core.Programs;
using AMNewPC.Core.Wording;

namespace AMNewPC.Tests.Apps;

public class AppCatalogueTests
{
    private static readonly AppCatalogue Catalogue = AppCatalogue.BuiltIn();

    [Fact]
    public void The_built_in_list_loads_with_every_app_complete()
    {
        Assert.True(Catalogue.Apps.Count >= 30);
        foreach (var app in Catalogue.Apps)
        {
            // winget ids are Publisher.Name, with no spaces.
            Assert.Matches(@"^[A-Za-z0-9+\-]+(\.[A-Za-z0-9+\-]+)+$", app.Id);
            Assert.False(string.IsNullOrWhiteSpace(app.Name), app.Id);
            Assert.EndsWith(".", app.Description, StringComparison.Ordinal);
            Assert.NotEmpty(app.Matches);
            foreach (var pattern in app.Matches)
            {
                _ = new Regex(pattern);
            }
        }
    }

    [Fact]
    public void Each_app_is_listed_once() =>
        Assert.Equal(Catalogue.Apps.Count, Catalogue.Apps.Select(a => a.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());

    [Fact]
    public void The_list_has_no_remote_control_apps()
    {
        // Scammers ask people to install these, so AM Software doesn't put them one click away.
        foreach (var name in new[] { "TeamViewer", "AnyDesk", "UltraViewer", "RustDesk", "Supremo" })
        {
            Assert.DoesNotContain(Catalogue.Apps, a => a.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void The_list_reads_well() =>
        Assert.All(Catalogue.Apps, a => Assert.True(WordingRules.Passes(a.Description), $"{a.Id}: {a.Description}"));

    [Theory]
    [InlineData("Mozilla Firefox (x64 en-GB)", "Mozilla.Firefox")]
    [InlineData("VLC media player", "VideoLAN.VLC")]
    [InlineData("Notepad++ (64-bit x64)", "Notepad++.Notepad++")]
    [InlineData("7-Zip 24.09 (x64)", "7zip.7zip")]
    [InlineData("Steam", "Valve.Steam")]
    [InlineData("Google Chrome", "Google.Chrome")]
    public void Recognises_programs_by_their_name(string programName, string id)
    {
        var program = new InstalledProgram(programName, null, null, ProgramKind.App);

        Assert.Equal([id], Catalogue.Apps.Where(a => a.IsIn([program])).Select(a => a.Id));
    }

    [Theory]
    [InlineData("Steam Mover")]
    [InlineData("Google Chrome Remote Desktop Host")]
    [InlineData("Discord Bot Maker")]
    public void Does_not_mistake_similar_names(string programName) =>
        Assert.DoesNotContain(Catalogue.Apps, a => a.IsIn([new InstalledProgram(programName, null, null, ProgramKind.App)]));
}

public class WingetTests
{
    [Theory]
    [InlineData(0, InstallOutcome.Installed)]
    [InlineData(unchecked((int)0x8A150109), InstallOutcome.InstalledNeedsRestart)]
    [InlineData(unchecked((int)0x8A150061), InstallOutcome.AlreadyInstalled)]
    [InlineData(unchecked((int)0x8A15010D), InstallOutcome.AlreadyInstalled)]
    [InlineData(unchecked((int)0x8A15010C), InstallOutcome.Cancelled)]
    [InlineData(unchecked((int)0x8A150101), InstallOutcome.InUse)]
    [InlineData(unchecked((int)0x8A150107), InstallOutcome.NoInternet)]
    [InlineData(unchecked((int)0x8A150105), InstallOutcome.NotEnoughSpace)]
    [InlineData(unchecked((int)0x8A15010F), InstallOutcome.NotAllowed)]
    [InlineData(unchecked((int)0x8A150014), InstallOutcome.NotAvailable)]
    [InlineData(1603, InstallOutcome.Failed)]
    public void Understands_what_winget_says(int exitCode, InstallOutcome outcome) => Assert.Equal(outcome, Winget.Meaning(exitCode));

    [Fact]
    public void Installs_quietly_by_exact_id_from_winget_only()
    {
        var arguments = Winget.InstallArguments("VideoLAN.VLC");

        Assert.Equal(["install", "--id", "VideoLAN.VLC", "--exact", "--source", "winget"], arguments.Take(6));
        Assert.Contains("--silent", arguments);
        Assert.Contains("--disable-interactivity", arguments);
    }

    [Fact]
    public void Every_outcome_has_wording_that_reads_well()
    {
        foreach (var outcome in Enum.GetValues<InstallOutcome>())
        {
            Assert.True(WordingRules.Passes(AppsText.Outcome(outcome)), outcome.ToString());
        }
    }

    [Fact]
    public void Results_say_how_many_apps_are_ready()
    {
        var app = new CatalogueApp("A.B", "App", "An app.", "Tools", ["^App$"]);
        IReadOnlyList<InstallResult> results = [new(app, InstallOutcome.Installed), new(app, InstallOutcome.InstalledNeedsRestart), new(app, InstallOutcome.Failed)];

        Assert.Equal("Most of your apps are installed", AppsText.ResultHeading(results, stopped: false));
        Assert.StartsWith("2 of 3 apps ready to use.", AppsText.ResultBody(results), StringComparison.Ordinal);
        Assert.Contains("Restart", AppsText.ResultBody(results), StringComparison.Ordinal);
    }
}

using AMNewPC.Core.Programs;

namespace AMNewPC.Tests.Programs;

public class ProgramListPageTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 27, 15, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Lists_apps_drivers_and_behind_the_scenes_parts_in_their_own_sections()
    {
        var page = ProgramListPage.Build(
        [
            new InstalledProgram("Mozilla Firefox", "Mozilla", "146.0", ProgramKind.App),
            new InstalledProgram("Realtek Audio Driver", "Realtek", "6.0", ProgramKind.Driver),
            new InstalledProgram("Microsoft Visual C++ 2015-2022 Redistributable", "Microsoft", "14.4", ProgramKind.BehindTheScenes),
        ], "KITCHEN-PC", When);

        Assert.Contains("<h1>Programs on KITCHEN-PC</h1>", page);
        Assert.Contains("27 December 2026", page);
        Assert.Contains("Your programs (1)", page);
        Assert.Contains("Drivers for this PC&#39;s parts (1)", page);
        Assert.Contains("Behind-the-scenes parts (1)", page);
        Assert.True(page.IndexOf("Mozilla Firefox", StringComparison.Ordinal) < page.IndexOf("Realtek Audio Driver", StringComparison.Ordinal));
    }

    [Fact]
    public void Names_from_the_PC_cannot_add_code_to_the_page()
    {
        var page = ProgramListPage.Build([new InstalledProgram("<script>alert(1)</script>", "A & B", null, ProgramKind.App)], "<b>PC</b>", When);

        Assert.DoesNotContain("<script>", page);
        Assert.DoesNotContain("<b>PC</b>", page);
        Assert.Contains("&lt;script&gt;", page);
        Assert.Contains("A &amp; B", page);
    }

    [Fact]
    public void Loads_nothing_from_the_internet()
    {
        var page = ProgramListPage.Build([new InstalledProgram("App", null, null, ProgramKind.App)], "PC", When);

        Assert.DoesNotContain("http://", page);
        Assert.DoesNotContain("src=", page);
        Assert.DoesNotContain("<link", page);
    }

    [Fact]
    public void Empty_sections_are_left_out()
    {
        var page = ProgramListPage.Build([new InstalledProgram("App", null, null, ProgramKind.App)], "PC", When);

        Assert.DoesNotContain("Drivers for", page);
        Assert.DoesNotContain("Behind-the-scenes", page);
    }
}

using System.Xml.Linq;
using AMNewPC.Tests.Support;

namespace AMNewPC.Tests.Repository;

public class RepositoryFileTests
{
    private static readonly XNamespace V3 = "urn:schemas-microsoft-com:asm.v3";

    [Fact]
    public void The_app_never_asks_for_administrator_rights()
    {
        // Running as administrator can mean running as a different account, which would back up the wrong person's files.
        var manifest = XDocument.Parse(RepoFiles.Read("src", "AMNewPC", "app.manifest"));
        var level = manifest.Descendants(V3 + "requestedExecutionLevel").Single().Attribute("level")?.Value;

        Assert.Equal("asInvoker", level);
    }

    [Fact]
    public void The_app_can_copy_files_with_long_names()
    {
        Assert.Contains("<longPathAware xmlns=\"http://schemas.microsoft.com/SMI/2016/WindowsSettings\">true</longPathAware>",
            RepoFiles.Read("src", "AMNewPC", "app.manifest"));
    }

    [Fact]
    public void Core_has_no_Windows_only_code_so_it_tests_on_any_PC()
    {
        var project = XDocument.Parse(RepoFiles.Read("src", "AMNewPC.Core", "AMNewPC.Core.csproj"));

        Assert.Equal("net10.0", project.Descendants("TargetFramework").Single().Value);
    }

    [Fact]
    public void The_build_workflow_tests_Core_on_Linux_and_builds_the_app_on_Windows()
    {
        var workflow = RepoFiles.Read(".github", "workflows", "build.yml");

        Assert.Contains("runs-on: ubuntu-latest", workflow);
        Assert.Contains("runs-on: windows-latest", workflow);
        Assert.Contains("dotnet publish src/AMNewPC", workflow);
    }
}

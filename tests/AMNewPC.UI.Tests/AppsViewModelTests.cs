using AMNewPC.Core.Apps;
using AMNewPC.ViewModels;

namespace AMNewPC.UI.Tests;

public class AppsViewModelTests
{
    private static AppChoiceViewModel App(AppsViewModel model, string id) =>
        model.Categories.SelectMany(c => c.Apps).Single(a => a.App.Id == id);

    [Fact]
    public async Task Ticks_the_apps_from_the_old_PC_and_leaves_ones_already_here_alone()
    {
        var finder = new FakeFinder(Samples.OldPcBackup("OLD-PC", "Mozilla Firefox (x64 en-GB)", "VLC media player", "Google Chrome", "Sage 50"));
        var (model, _, _, _) = Samples.Apps(finder, new FakeProgramsHere("Google Chrome"));

        await model.LoadAsync();

        Assert.True(model.IsChoosing);
        Assert.Equal(["Web browsers", "Music and video"], model.Categories.Select(c => c.Name));
        Assert.True(App(model, "Mozilla.Firefox").IsChecked);
        Assert.True(App(model, "VideoLAN.VLC").IsChecked);
        var chrome = App(model, "Google.Chrome");
        Assert.False(chrome.IsChecked);
        Assert.False(chrome.CanInstall);
        Assert.EndsWith(AppsText.InstalledHereNote, chrome.Description, StringComparison.Ordinal);
        Assert.Equal(["Sage 50"], model.OtherPrograms);
        Assert.Contains("OLD-PC", model.OldPcText, StringComparison.Ordinal);
        Assert.StartsWith("2 apps", model.PlanText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ignores_a_backup_made_on_this_same_PC()
    {
        var (model, _, _, _) = Samples.Apps(new FakeFinder(Samples.OldPcBackup("NEW-PC", "VLC media player")));

        await model.LoadAsync();

        Assert.Empty(model.Ticked);
        Assert.False(model.InstallCommand.CanExecute(null));
        Assert.Equal(AppsText.OldPcText(null), model.OldPcText);
    }

    [Fact]
    public async Task Says_what_to_do_when_Windows_installer_is_missing()
    {
        var (model, installer, _, shell) = Samples.Apps();
        installer.Ready = false;

        await model.LoadAsync();

        Assert.True(model.IsNoInstaller);
        model.GetAppInstallerCommand.Execute(null);
        Assert.Equal([AppsText.AppInstallerAddress], shell.Opened);
    }

    [Fact]
    public async Task Asks_first_then_installs_each_ticked_app_and_shows_how_it_went()
    {
        var (model, installer, dialogs, _) = Samples.Apps(new FakeFinder(Samples.OldPcBackup("OLD-PC", "VLC media player", "Mozilla Firefox")));
        installer.Outcomes["VideoLAN.VLC"] = InstallOutcome.InUse;
        await model.LoadAsync();

        await model.InstallCommand.ExecuteAsync(null);

        Assert.Contains("agree", Assert.Single(dialogs.Asked), StringComparison.Ordinal);
        Assert.Equal(["Mozilla.Firefox", "VideoLAN.VLC"], installer.Installed);
        Assert.True(model.IsFinished);
        Assert.False(model.ResultIsGood);
        Assert.Equal("Most of your apps are installed", model.ResultHeading);
        Assert.Equal(AppsText.Outcome(InstallOutcome.InUse), model.Results.Single(r => r.Name == "VLC media player").Outcome);
    }

    [Fact]
    public async Task Installs_nothing_when_the_person_says_not_now()
    {
        var (model, installer, dialogs, _) = Samples.Apps(new FakeFinder(Samples.OldPcBackup("OLD-PC", "VLC media player")));
        dialogs.Answer = false;
        await model.LoadAsync();

        await model.InstallCommand.ExecuteAsync(null);

        Assert.Empty(installer.Installed);
        Assert.True(model.IsChoosing);
    }

    [Fact]
    public async Task Stop_finishes_the_current_app_and_skips_the_rest()
    {
        var (model, installer, _, _) = Samples.Apps(new FakeFinder(Samples.OldPcBackup("OLD-PC", "VLC media player", "Mozilla Firefox")));
        installer.OnInstall = _ => model.StopCommand.Execute(null);
        await model.LoadAsync();

        await model.InstallCommand.ExecuteAsync(null);

        Assert.Equal(["Mozilla.Firefox"], installer.Installed);
        Assert.Equal("Installing was stopped", model.ResultHeading);
        Assert.Equal(AppsText.Outcome(InstallOutcome.Skipped), model.Results.Single(r => r.Name == "VLC media player").Outcome);
    }

    [Fact]
    public async Task Test_mode_installs_nothing()
    {
        var (model, installer, _, _) = Samples.Apps(new FakeFinder(Samples.OldPcBackup("OLD-PC", "VLC media player")), dryRun: true);
        await model.LoadAsync();

        await model.InstallCommand.ExecuteAsync(null);

        Assert.Empty(installer.Installed);
        Assert.Equal(AppsText.DryRunResult, model.ResultBody);
    }
}

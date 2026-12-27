using System.Windows;
using AMNewPC.Core.Apps;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Licensing;
using AMNewPC.Core.Programs;
using AMNewPC.Core.Unpack;
using AMNewPC.ViewModels;
using AMNewPC.Views;

namespace AMNewPC.UI.Tests;

/// <summary>Reinstalling the old PC's programs in one go, on the Pick your apps tab. Part of Pro.</summary>
public class ReinstallTests
{
    private static FoundBackup OldPc(IReadOnlyList<string>? wingetIds)
    {
        var backup = Samples.OldPcBackup("OLD-PC", "Mozilla Firefox (x64 en-GB)", "Spotify", "Sage 50", "TeamViewer");
        return backup with { Manifest = backup.Manifest with { WingetPackages = wingetIds } };
    }

    private static readonly string[] OldIds = ["Mozilla.Firefox", "Spotify.Spotify", "Obsidian.Obsidian", "Zoom.Zoom", "TeamViewer.TeamViewer", "Microsoft.Edge"];

    private static LicenceManager Licence(bool pro) => new(new ScriptedLicenceService(), new MemoryStore(), new MemoryLog(), developerMode: pro);

    [Fact]
    public async Task The_free_version_shows_the_matches_but_only_installs_the_ticked_apps()
    {
        var (model, installer, dialogs, _) = Samples.Apps(new FakeFinder(OldPc(OldIds)), winget: new FakeWinget(), licence: Licence(pro: false));

        await model.LoadAsync();

        Assert.False(model.IsPro);
        Assert.True(model.ShowGetPro);
        Assert.Equal(["Obsidian", "Spotify", "Zoom"], model.OldPcPrograms.Select(p => p.Name));
        Assert.All(model.OldPcPrograms, p => Assert.False(p.CanTick));
        Assert.Contains("£39.99", model.ReinstallText, StringComparison.Ordinal);
        Assert.Equal(["Mozilla.Firefox"], model.ToInstall.Select(a => a.Id));

        dialogs.Answer = true;
        await model.InstallCommand.ExecuteAsync(null);

        Assert.Equal(["Mozilla.Firefox"], installer.Installed);
    }

    [Fact]
    public async Task Pro_installs_the_old_PCs_programs_by_their_exact_ids_after_the_person_confirms()
    {
        var (model, installer, dialogs, _) = Samples.Apps(new FakeFinder(OldPc(OldIds)), winget: new FakeWinget("Zoom.Zoom"), licence: Licence(pro: true));

        await model.LoadAsync();

        var zoom = model.OldPcPrograms.Single(p => p.Item.Id == "Zoom.Zoom");
        Assert.False(zoom.IsChecked);
        Assert.False(zoom.CanTick);
        Assert.Equal(AppsText.InstalledHereNote, zoom.Detail);
        Assert.False(model.ShowGetPro);
        model.OldPcPrograms.Single(p => p.Item.Id == "Obsidian.Obsidian").IsChecked = false;

        dialogs.Answer = false;
        await model.InstallCommand.ExecuteAsync(null);
        Assert.Empty(installer.Installed);
        Assert.Contains("Spotify", Assert.Single(dialogs.Asked), StringComparison.Ordinal);

        dialogs.Answer = true;
        await model.InstallCommand.ExecuteAsync(null);
        Assert.Equal(["Mozilla.Firefox", "Spotify.Spotify"], installer.Installed);
    }

    [Fact]
    public async Task Remote_control_and_Windows_own_programs_are_never_offered()
    {
        var (model, _, _, _) = Samples.Apps(new FakeFinder(OldPc(OldIds)), winget: new FakeWinget(), licence: Licence(pro: true));

        await model.LoadAsync();

        Assert.DoesNotContain(model.OldPcPrograms, p => p.Item.Id is "TeamViewer.TeamViewer" or "Microsoft.Edge");
        Assert.Contains("TeamViewer isn't reinstalled", model.LeftOffText, StringComparison.Ordinal);
        Assert.Contains("1 program that comes with Windows", model.LeftOffText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Programs_that_were_matched_leave_the_list_of_ones_to_get_yourself()
    {
        var (model, _, _, _) = Samples.Apps(new FakeFinder(OldPc(OldIds)), winget: new FakeWinget(), licence: Licence(pro: true));

        await model.LoadAsync();

        // Spotify was matched and TeamViewer was left off on purpose, so only Sage 50 is left to get from its maker.
        Assert.Equal(["Sage 50"], model.OtherPrograms);
    }

    [Fact]
    public async Task An_older_backup_says_how_to_get_the_programs_matched()
    {
        var winget = new FakeWinget();
        var (model, _, _, _) = Samples.Apps(new FakeFinder(OldPc(null)), winget: winget, licence: Licence(pro: true));

        await model.LoadAsync();

        Assert.False(model.HasOldPcPrograms);
        Assert.Equal(AppsText.NoReinstallList, model.NoReinstallListText);
        Assert.Equal(0, winget.Asked);
        Assert.Equal(["Sage 50", "Spotify", "TeamViewer"], model.OtherPrograms);
    }

    [Fact]
    public async Task Switching_on_Pro_lets_the_person_tick_them()
    {
        var service = new ScriptedLicenceService();
        var licence = new LicenceManager(service, new MemoryStore(), new MemoryLog(), developerMode: false);
        var (model, _, dialogs, _) = Samples.Apps(new FakeFinder(OldPc(OldIds)), winget: new FakeWinget(), licence: licence);
        await model.LoadAsync();
        Assert.Equal(["Mozilla.Firefox"], model.ToInstall.Select(a => a.Id));

        model.GetProCommand.Execute(null);
        Assert.Equal(1, dialogs.LicenceShown);
        await licence.ActivateAsync("38B1460A-5104-4067-A91D-77B872934D51");

        Assert.True(model.IsPro);
        Assert.All(model.OldPcPrograms, p => Assert.True(p.CanTick));
        Assert.Equal(["Mozilla.Firefox", "Obsidian.Obsidian", "Spotify.Spotify", "Zoom.Zoom"], model.ToInstall.Select(a => a.Id));
        Assert.DoesNotContain("£39.99", model.ReinstallText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_screen_lays_out_with_the_old_PCs_programs() => await WpfHost.RunAsync(async () =>
    {
        var (model, _, _, _) = Samples.Apps(new FakeFinder(OldPc(OldIds)), winget: new FakeWinget(), licence: Licence(pro: false));
        await model.LoadAsync();
        var view = new AppsView { DataContext = model };
        view.Measure(new Size(1040, 760));
        view.Arrange(new Rect(0, 0, 1040, 760));
        view.UpdateLayout();

        Assert.True(view.ActualHeight > 0);
    });
}

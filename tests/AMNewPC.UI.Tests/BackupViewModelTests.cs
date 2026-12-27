using AMNewPC.Core.Backup;
using AMNewPC.ViewModels;

namespace AMNewPC.UI.Tests;

public class BackupViewModelTests
{
    [Fact]
    public async Task Lists_the_folders_with_OneDrive_folders_unticked()
    {
        var (model, drives, _, _, _) = Samples.Backup();
        drives.Drives.Add(Samples.Usb());

        await model.LoadAsync();

        Assert.Equal(["Desktop", "Documents", "Pictures"], model.Folders.Select(f => f.Name));
        Assert.True(model.Folders[0].IsChecked);
        Assert.False(model.Folders[1].IsChecked);
        Assert.Contains("OneDrive", model.Folders[1].Note);
        Assert.Contains("shortcut", model.Folders[0].Note);
        Assert.Equal("2 files, 2.93 KB", model.Folders[0].Summary);
        Assert.False(model.IsLooking);
        Assert.StartsWith("2 programs found.", model.ProgramsText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Chooses_the_drive_when_there_is_only_one()
    {
        var (model, drives, _, _, _) = Samples.Backup();
        drives.Drives.Add(Samples.Usb());

        await model.LoadAsync();

        Assert.Equal(@"E:\", model.SelectedDrive?.Drive.Root);
        Assert.True(model.StartCommand.CanExecute(null));
        Assert.Contains("will be copied to SANDISK", model.PlanText);
    }

    [Fact]
    public async Task Waits_for_the_person_to_choose_when_there_are_several_drives()
    {
        var (model, drives, _, _, _) = Samples.Backup();
        drives.Drives.Add(Samples.Usb());
        drives.Drives.Add(Samples.Usb(root: @"F:\"));

        await model.LoadAsync();

        Assert.Null(model.SelectedDrive);
        Assert.False(model.StartCommand.CanExecute(null));

        model.Drives[1].IsSelected = true;

        Assert.Equal(@"F:\", model.SelectedDrive?.Drive.Root);
        Assert.False(model.Drives[0].IsSelected);
        Assert.True(model.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Says_so_when_no_drive_is_plugged_in_and_finds_one_after_Look_again()
    {
        var (model, drives, _, _, _) = Samples.Backup();
        await model.LoadAsync();

        Assert.True(model.HasNoDrives);
        Assert.False(model.StartCommand.CanExecute(null));

        drives.Drives.Add(Samples.Usb());
        model.RefreshDrivesCommand.Execute(null);

        Assert.False(model.HasNoDrives);
        Assert.True(model.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Will_not_start_when_the_drive_is_too_small()
    {
        var (model, drives, _, _, _) = Samples.Backup();
        drives.Drives.Add(Samples.Usb(free: 1 * Samples.GB));

        await model.LoadAsync();

        Assert.True(model.SpaceIsAProblem);
        Assert.Contains("hasn't got enough room", model.SpaceText);
        Assert.False(model.StartCommand.CanExecute(null));

        model.Folders[2].IsChecked = false;

        Assert.True(model.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Nothing_starts_unless_the_person_says_yes()
    {
        var (model, drives, writer, dialogs, _) = Samples.Backup();
        drives.Drives.Add(Samples.Usb());
        await model.LoadAsync();
        dialogs.Answer = false;

        await model.StartCommand.ExecuteAsync(null);

        Assert.Null(writer.Request);
        Assert.True(model.IsChoosing);
        Assert.Contains("Nothing on this PC is changed or deleted", Assert.Single(dialogs.Asked));
    }

    [Fact]
    public async Task Notes_the_programs_Windows_installer_recognises_so_Pro_can_reinstall_them()
    {
        var (model, drives, writer, _, _) = Samples.Backup(winget: new FakeWinget("Spotify.Spotify", "Obsidian.Obsidian"));
        drives.Drives.Add(Samples.Usb());
        await model.LoadAsync();

        await model.StartCommand.ExecuteAsync(null);

        Assert.Equal(["Spotify.Spotify", "Obsidian.Obsidian"], writer.Request!.WingetPackages);
    }

    [Fact]
    public async Task Backs_up_only_the_ticked_folders_with_the_programs_list()
    {
        var (model, drives, writer, _, _) = Samples.Backup();
        drives.Drives.Add(Samples.Usb());
        await model.LoadAsync();

        await model.StartCommand.ExecuteAsync(null);

        Assert.Equal(["Desktop", "Pictures"], writer.Request!.Folders.Select(f => f.Folder.Name));
        Assert.Equal(3, writer.Request.Programs.Count);
        Assert.Equal("KITCHEN-PC", writer.Request.PcName);
        Assert.True(model.IsFinished);
        Assert.True(model.ResultIsGood);
        Assert.Equal("Your backup is finished", model.ResultHeading);
    }

    [Fact]
    public async Task Lists_the_files_that_are_not_in_the_backup()
    {
        var (model, drives, writer, _, _) = Samples.Backup();
        drives.Drives.Add(Samples.Usb());
        writer.Outcome = BackupOutcome.DoneWithProblems;
        await model.LoadAsync();

        await model.StartCommand.ExecuteAsync(null);

        Assert.False(model.ResultIsGood);
        Assert.True(model.HasProblems);
        Assert.Equal("accounts.pst", Assert.Single(model.Problems).Path);
    }

    [Fact]
    public async Task Can_be_stopped_while_it_runs()
    {
        var (model, drives, writer, _, _) = Samples.Backup();
        drives.Drives.Add(Samples.Usb());
        writer.Gate = new TaskCompletionSource();
        await model.LoadAsync();

        var running = model.StartCommand.ExecuteAsync(null);
        Assert.True(model.IsRunning);
        Assert.True(model.StopCommand.CanExecute(null));

        model.StopCommand.Execute(null);
        writer.Gate.SetResult();
        await running;

        Assert.Equal("The backup was stopped", model.ResultHeading);
        Assert.False(model.StopCommand.CanExecute(null));
    }

    [Fact]
    public async Task Opens_the_backup_and_the_programs_list_when_finished()
    {
        var (model, drives, _, _, shell) = Samples.Backup();
        drives.Drives.Add(Samples.Usb());
        await model.LoadAsync();
        await model.StartCommand.ExecuteAsync(null);

        model.OpenBackupCommand.Execute(null);
        model.OpenProgramsCommand.Execute(null);

        Assert.Equal(Path.GetTempPath(), shell.Opened[0]);
        Assert.EndsWith("Programs on the old PC.html", shell.Opened[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Back_up_again_returns_to_the_choices()
    {
        var (model, drives, _, _, _) = Samples.Backup();
        drives.Drives.Add(Samples.Usb());
        await model.LoadAsync();
        await model.StartCommand.ExecuteAsync(null);

        model.BackUpAgainCommand.Execute(null);

        Assert.True(model.IsChoosing);
        Assert.True(model.StartCommand.CanExecute(null));
    }
}

public class BackupViewModelExtrasTests
{
    private static FolderScan GameSaves()
    {
        var folder = new SourceFolder(FolderKind.GameSaves, "Game saves", @"C:\Users\Jo\Saved Games", false);
        return new FolderScan(folder,
        [
            new ScannedFile(@"C:\Users\Jo\Saved Games\Quest\slot1.sav", @"Saved Games\Quest\slot1.sav", 100, DateTime.UtcNow),
            new ScannedFile(@"C:\Users\Jo\OneDrive\Documents\My Games\Racer\save.dat", @"My Games\Racer\save.dat", 200, DateTime.UtcNow),
        ], []);
    }

    [Fact]
    public async Task Lists_the_extras_after_the_folders_with_a_note_saying_what_they_are()
    {
        var (model, drives, _, _, _) = Samples.Backup(extras: new FakeExtras(GameSaves()));
        drives.Drives.Add(Samples.Usb());

        await model.LoadAsync();

        Assert.Equal(["Desktop", "Documents", "Pictures", "Game saves"], model.Folders.Select(f => f.Name));
        var games = model.Folders[3];
        Assert.True(games.IsChecked);
        Assert.Equal("2 files, 300 bytes", games.Summary);
        Assert.Contains("Saved Games", games.Note);
        Assert.False(model.IsLooking);
    }

    [Fact]
    public async Task Copies_game_saves_inside_Documents_once_when_Documents_is_ticked_too()
    {
        var (model, drives, writer, _, _) = Samples.Backup(extras: new FakeExtras(GameSaves()));
        drives.Drives.Add(Samples.Usb());
        await model.LoadAsync();

        model.Folders[1].IsChecked = true;
        await model.StartCommand.ExecuteAsync(null);

        var games = Assert.Single(writer.Request!.Folders, f => f.Folder.Kind == FolderKind.GameSaves);
        Assert.Equal([@"Saved Games\Quest\slot1.sav"], games.Files.Select(f => f.RelativePath));
        Assert.Equal(100, games.TotalBytes);
    }

    [Fact]
    public async Task Copies_all_the_game_saves_when_Documents_is_left_out()
    {
        var (model, drives, writer, _, _) = Samples.Backup(extras: new FakeExtras(GameSaves()));
        drives.Drives.Add(Samples.Usb());
        await model.LoadAsync();

        await model.StartCommand.ExecuteAsync(null);

        var games = Assert.Single(writer.Request!.Folders, f => f.Folder.Kind == FolderKind.GameSaves);
        Assert.Equal(2, games.FileCount);
    }
}

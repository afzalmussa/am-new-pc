using AMNewPC.Core.Backup;
using AMNewPC.Core.Programs;
using AMNewPC.Core.Unpack;
using AMNewPC.ViewModels;

namespace AMNewPC.UI.Tests;

/// <summary>Uses the real backup, finder, planner and unpack code on temporary folders, with pretend drives.</summary>
public sealed class UnpackViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly MemoryLog _log = new();
    private readonly FakeDrives _drives = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeShell _shell = new();

    public UnpackViewModelTests()
    {
        Directory.CreateDirectory(_temp.Combine("USB"));
        _drives.Drives.Add(new BackupDrive(_temp.Combine("USB"), "SANDISK", 10_000_000_000, 16_000_000_000, "exFAT", true));
    }

    public void Dispose() => _temp.Dispose();

    private string Write(string relative, string content)
    {
        var path = _temp.Combine(relative.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private async Task Backup(string pcName = "OLD-PC")
    {
        var scan = new FolderScanner(_log).Scan(new SourceFolder(FolderKind.Desktop, "Desktop", _temp.Combine("Old", "Desktop"), false));
        await new BackupWriter(_log, false).RunAsync(
            new BackupRequest(_drives.Drives[0], [scan], [new InstalledProgram("VLC media player", null, null, ProgramKind.App)], pcName, "jo", DateTimeOffset.Now),
            null, default);
    }

    private UnpackViewModel Model(long? free = 50_000_000_000) => new(
        new UnpackServices(
            _drives,
            new BackupFinder(_log),
            new FakeFolders(new SourceFolder(FolderKind.Desktop, "Desktop", _temp.Combine("New", "Desktop"), false)),
            new UnpackPlanner(_log),
            new UnpackWriter(_log, false),
            new FixedFreeSpace(free),
            new FakeExtraLocations()),
        _dialogs,
        _shell,
        _log,
        false);

    [Fact]
    public async Task Says_so_when_there_are_no_backups()
    {
        var model = Model();

        await model.LoadAsync();

        Assert.True(model.IsChoosing);
        Assert.True(model.HasNoBackups);
        Assert.False(model.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Chooses_the_only_backup_and_shows_where_its_folders_go()
    {
        Write("Old/Desktop/letter.txt", "Dear Sam");
        await Backup();
        var model = Model();

        await model.LoadAsync();

        Assert.Equal("OLD-PC", model.SelectedBackup?.Backup.Manifest.PcName);
        var folder = Assert.Single(model.Folders);
        Assert.Contains(_temp.Combine("New", "Desktop"), folder.Summary);
        Assert.Contains("1 file (8 bytes) will be copied", model.PlanText);
        Assert.True(model.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Copies_the_files_after_the_person_says_yes()
    {
        Write("Old/Desktop/letter.txt", "Dear Sam");
        await Backup();
        var model = Model();
        await model.LoadAsync();

        await model.StartCommand.ExecuteAsync(null);

        Assert.True(model.IsFinished);
        Assert.True(model.ResultIsGood);
        Assert.Equal("Dear Sam", File.ReadAllText(_temp.Combine("New", "Desktop", "letter.txt")));
        Assert.Contains("Nothing already on this PC is replaced or deleted", Assert.Single(_dialogs.Asked));
    }

    [Fact]
    public async Task Nothing_is_copied_unless_the_person_says_yes()
    {
        Write("Old/Desktop/letter.txt", "Dear Sam");
        await Backup();
        var model = Model();
        await model.LoadAsync();
        _dialogs.Answer = false;

        await model.StartCommand.ExecuteAsync(null);

        Assert.True(model.IsChoosing);
        Assert.False(Directory.Exists(_temp.Combine("New", "Desktop")));
    }

    [Fact]
    public async Task Shows_files_copied_with_a_new_name()
    {
        Write("Old/Desktop/letter.txt", "old");
        Write("New/Desktop/letter.txt", "new");
        await Backup();
        var model = Model();
        await model.LoadAsync();

        await model.StartCommand.ExecuteAsync(null);

        Assert.True(model.HasRenamed);
        Assert.EndsWith("letter (from old PC).txt", Assert.Single(model.Renamed), StringComparison.Ordinal);
        Assert.Equal("new", File.ReadAllText(_temp.Combine("New", "Desktop", "letter.txt")));
    }

    [Fact]
    public async Task Will_not_start_without_room_on_this_PC()
    {
        Write("Old/Desktop/letter.txt", "Dear Sam");
        await Backup();
        var model = Model(free: 1000);

        await model.LoadAsync();

        Assert.True(model.SpaceIsAProblem);
        Assert.False(model.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Unticking_every_folder_means_nothing_to_start()
    {
        Write("Old/Desktop/letter.txt", "Dear Sam");
        await Backup();
        var model = Model();
        await model.LoadAsync();

        model.Folders[0].IsChecked = false;
        await model.PlanTask;

        Assert.False(model.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Opens_the_old_PCs_programs_list()
    {
        Write("Old/Desktop/letter.txt", "x");
        await Backup();
        var model = Model();
        await model.LoadAsync();

        model.OpenProgramsCommand.Execute(null);

        Assert.EndsWith(ProgramListPage.FileName, Assert.Single(_shell.Opened), StringComparison.Ordinal);
        Assert.True(File.Exists(_shell.Opened[0]));
    }

    [Fact]
    public async Task Main_window_opens_on_Unpack_when_a_backup_from_another_PC_is_plugged_in()
    {
        Write("Old/Desktop/letter.txt", "x");
        await Backup("OLD-PC");
        var unpack = Model();
        await unpack.LoadAsync();
        var main = new MainViewModel(_log, _shell, AMNewPC.Core.Configuration.AppOptions.Default, Samples.Backup().Model, unpack, Samples.Apps().Model, Samples.Setup().Model);

        main.ChooseStartingTab("NEW-PC");

        Assert.Equal(MainViewModel.UnpackTab, main.SelectedTab);
    }

    [Fact]
    public async Task Main_window_stays_on_Back_up_when_the_only_backup_is_this_PCs_own()
    {
        Write("Old/Desktop/letter.txt", "x");
        await Backup("OLD-PC");
        var unpack = Model();
        await unpack.LoadAsync();
        var main = new MainViewModel(_log, _shell, AMNewPC.Core.Configuration.AppOptions.Default, Samples.Backup().Model, unpack, Samples.Apps().Model, Samples.Setup().Model);

        main.ChooseStartingTab("old-pc");

        Assert.Equal(MainViewModel.BackUpTab, main.SelectedTab);
    }
}

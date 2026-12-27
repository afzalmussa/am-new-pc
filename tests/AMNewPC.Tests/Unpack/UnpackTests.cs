using AMNewPC.Core.Backup;
using AMNewPC.Core.Files;
using AMNewPC.Core.Programs;
using AMNewPC.Core.Unpack;
using AMNewPC.Tests.Support;

namespace AMNewPC.Tests.Unpack;

/// <summary>Backs up a pretend old PC to a pretend drive, then unpacks it onto a pretend new PC.</summary>
public sealed class UnpackTests : IDisposable
{
    private static readonly DateTimeOffset When = new(2026, 12, 27, 15, 30, 0, TimeSpan.Zero);

    private readonly TempDirectory _temp = new();
    private readonly MemoryLog _log = new();

    public UnpackTests()
    {
        foreach (var dir in new[] { "Old", "USB", "New" })
        {
            Directory.CreateDirectory(_temp.Combine(dir));
        }
    }

    public void Dispose() => _temp.Dispose();

    private string Write(string relative, string content)
    {
        var path = _temp.Combine(relative.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private string Usb => _temp.Combine("USB");

    private IReadOnlyList<SourceFolder> NewPcFolders =>
    [
        new(FolderKind.Desktop, "Desktop", _temp.Combine("New", "Desktop"), false),
        new(FolderKind.Documents, "Documents", _temp.Combine("New", "Documents"), false),
    ];

    /// <summary>Makes a real backup with the real backup writer.</summary>
    private async Task<FoundBackup> MakeBackup()
    {
        var scanner = new FolderScanner(_log);
        var scans = new[]
        {
            scanner.Scan(new SourceFolder(FolderKind.Desktop, "Desktop", _temp.Combine("Old", "Desktop"), false)),
            scanner.Scan(new SourceFolder(FolderKind.Documents, "Documents", _temp.Combine("Old", "Documents"), false)),
        };
        var drive = new BackupDrive(Usb, "USB drive", 10_000_000_000, 16_000_000_000, "exFAT", true);
        await new BackupWriter(_log, false).RunAsync(new BackupRequest(drive, scans, [new InstalledProgram("VLC media player", "VideoLAN", "3.0", ProgramKind.App)], "OLD-PC", "jo", When), null, default);
        return Assert.Single(new BackupFinder(_log).Find([Usb]).Backups);
    }

    private UnpackPlan Plan(FoundBackup backup) =>
        new UnpackPlanner(_log).Plan(backup, UnpackPlanner.Destinations(backup, NewPcFolders));

    private Task<UnpackResult> Unpack(UnpackPlan plan, bool dryRun = false, CancellationToken token = default) =>
        new UnpackWriter(_log, dryRun).RunAsync(plan, null, token);

    [Fact]
    public async Task Finds_finished_backups_newest_first()
    {
        Write("Old/Desktop/a.txt", "a");
        var backup = await MakeBackup();

        Assert.Equal("OLD-PC", backup.Manifest.PcName);
        Assert.Equal(1, backup.FileCount);
        Assert.Equal("VLC media player", Assert.Single(backup.Manifest.Programs).Name);
    }

    [Fact]
    public void Leaves_out_backups_that_did_not_finish_or_cannot_be_read()
    {
        var parent = Path.Combine(Usb, BackupWriter.BackupsFolderName);
        Write($"USB/{BackupWriter.BackupsFolderName}/Stopped/{BackupWriter.NotFinishedFileName}", "x");
        Write($"USB/{BackupWriter.BackupsFolderName}/Broken/{BackupManifest.FileName}", "{ not json");
        Directory.CreateDirectory(Path.Combine(parent, "No details"));
        Write($"USB/{BackupWriter.BackupsFolderName}/Newer/{BackupManifest.FileName}",
            """{"formatVersion":99,"appVersion":"9.0.0","created":"2030-01-01T00:00:00+00:00","pcName":"X","userName":"x","complete":true,"folders":[],"files":[],"programs":[]}""");

        var search = new BackupFinder(_log).Find([Usb]);

        Assert.Empty(search.Backups);
        Assert.Equal(UnusableReason.NotFinished, search.Unusable.Single(u => u.Folder.EndsWith("Stopped", StringComparison.Ordinal)).Reason);
        Assert.Equal(UnusableReason.NoDetails, search.Unusable.Single(u => u.Folder.EndsWith("Broken", StringComparison.Ordinal)).Reason);
        Assert.Equal(UnusableReason.NoDetails, search.Unusable.Single(u => u.Folder.EndsWith("No details", StringComparison.Ordinal)).Reason);
        Assert.Equal(UnusableReason.TooNew, search.Unusable.Single(u => u.Folder.EndsWith("Newer", StringComparison.Ordinal)).Reason);
    }

    [Fact]
    public void A_drive_with_no_backups_finds_nothing()
    {
        var search = new BackupFinder(_log).Find([Usb, _temp.Combine("not a drive")]);

        Assert.Empty(search.Backups);
        Assert.Empty(search.Unusable);
    }

    [Fact]
    public async Task Puts_each_folder_back_where_it_belongs_on_the_new_PC()
    {
        Write("Old/Desktop/letter.txt", "Dear Sam");
        Write("Old/Desktop/Holiday/beach.jpg", "sand");
        Write("Old/Documents/tax.pdf", "numbers");
        var plan = Plan(await MakeBackup());

        var result = await Unpack(plan);

        Assert.Equal(UnpackOutcome.Done, result.Outcome);
        Assert.Equal(3, result.FilesCopied);
        Assert.Equal("Dear Sam", File.ReadAllText(_temp.Combine("New", "Desktop", "letter.txt")));
        Assert.Equal("sand", File.ReadAllText(_temp.Combine("New", "Desktop", "Holiday", "beach.jpg")));
        Assert.Equal("numbers", File.ReadAllText(_temp.Combine("New", "Documents", "tax.pdf")));
        Assert.Empty(Directory.GetFiles(_temp.Combine("New"), "*.partial", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Keeps_each_files_date()
    {
        var old = Write("Old/Desktop/old.txt", "x");
        var date = new DateTime(2019, 5, 1, 9, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(old, date);

        await Unpack(Plan(await MakeBackup()));

        Assert.Equal(date, File.GetLastWriteTimeUtc(_temp.Combine("New", "Desktop", "old.txt")));
    }

    [Fact]
    public async Task Never_replaces_a_different_file_already_on_the_new_PC()
    {
        Write("Old/Desktop/letter.txt", "from the old PC");
        var mine = Write("New/Desktop/letter.txt", "already on the new PC");
        var plan = Plan(await MakeBackup());

        Assert.Equal(UnpackAction.CopyRenamed, Assert.Single(plan.Items).Action);
        var result = await Unpack(plan);

        Assert.Equal("already on the new PC", File.ReadAllText(mine));
        Assert.Equal("from the old PC", File.ReadAllText(_temp.Combine("New", "Desktop", "letter (from old PC).txt")));
        Assert.Equal([_temp.Combine("New", "Desktop", "letter (from old PC).txt")], result.Renamed);
    }

    [Fact]
    public void Renamed_copies_get_a_number_if_the_first_new_name_is_taken_too()
    {
        Write("New/Desktop/letter (from old PC).txt", "x");
        var taken = new HashSet<string>();

        var name = UnpackPlanner.FreeName(_temp.Combine("New", "Desktop", "letter.txt"), taken);

        Assert.Equal(_temp.Combine("New", "Desktop", "letter (from old PC 2).txt"), name);
    }

    [Fact]
    public async Task Leaves_the_very_same_file_alone_so_unpacking_twice_copies_nothing_twice()
    {
        Write("Old/Desktop/letter.txt", "Dear Sam");
        Write("Old/Desktop/photo.jpg", "pixels");
        var backup = await MakeBackup();
        await Unpack(Plan(backup));

        var second = Plan(backup);
        var result = await Unpack(second);

        Assert.Equal(2, second.AlreadyThere);
        Assert.Empty(second.ToCopy);
        Assert.Equal(0, result.FilesCopied);
        Assert.Equal(2, Directory.GetFiles(_temp.Combine("New", "Desktop")).Length);
    }

    [Fact]
    public async Task Never_changes_the_backup()
    {
        Write("Old/Desktop/letter.txt", "Dear Sam");
        var backup = await MakeBackup();
        var before = Directory.GetFiles(backup.Folder, "*", SearchOption.AllDirectories)
            .ToDictionary(f => f, f => SafeCopy.Hash(f, default));

        await Unpack(Plan(backup));

        var after = Directory.GetFiles(backup.Folder, "*", SearchOption.AllDirectories)
            .ToDictionary(f => f, f => SafeCopy.Hash(f, default));
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task Only_unpacks_the_folders_chosen()
    {
        Write("Old/Desktop/a.txt", "a");
        Write("Old/Documents/b.txt", "b");
        var backup = await MakeBackup();
        var onlyDocuments = UnpackPlanner.Destinations(backup, NewPcFolders).Where(d => d.Folder.Name == "Documents").ToList();

        await Unpack(new UnpackPlanner(_log).Plan(backup, onlyDocuments));

        Assert.False(Directory.Exists(_temp.Combine("New", "Desktop")));
        Assert.True(File.Exists(_temp.Combine("New", "Documents", "b.txt")));
    }

    [Fact]
    public async Task A_folder_this_PC_has_not_got_is_shown_with_nowhere_to_go()
    {
        Write("Old/Desktop/a.txt", "a");
        var backup = await MakeBackup();

        var destinations = UnpackPlanner.Destinations(backup, [new SourceFolder(FolderKind.Documents, "Documents", _temp.Combine("New", "Documents"), false)]);

        Assert.Null(destinations.Single(d => d.Folder.Name == "Desktop").TargetPath);
    }

    [Fact]
    public async Task A_file_missing_from_the_drive_is_listed_and_the_rest_carries_on()
    {
        Write("Old/Desktop/a.txt", "a");
        Write("Old/Desktop/b.txt", "b");
        var backup = await MakeBackup();
        File.Delete(Path.Combine(backup.Folder, "Desktop", "a.txt"));

        var result = await Unpack(Plan(backup));

        Assert.Equal(UnpackOutcome.DoneWithProblems, result.Outcome);
        Assert.Equal(UnpackText.ProblemMissingFromBackup, Assert.Single(result.Problems).Reason);
        Assert.True(File.Exists(_temp.Combine("New", "Desktop", "b.txt")));
    }

    [Fact]
    public async Task A_file_that_changed_on_the_drive_is_not_unpacked()
    {
        Write("Old/Desktop/a.txt", "original");
        var backup = await MakeBackup();
        File.WriteAllText(Path.Combine(backup.Folder, "Desktop", "a.txt"), "damaged!");

        var result = await Unpack(Plan(backup));

        Assert.Equal(UnpackText.ProblemChangedOnDrive, Assert.Single(result.Problems).Reason);
        Assert.False(File.Exists(_temp.Combine("New", "Desktop", "a.txt")));
    }

    [Fact]
    public async Task A_path_that_climbs_out_of_its_folder_is_never_followed()
    {
        Write("Old/Desktop/a.txt", "a");
        var backup = await MakeBackup();
        var sneaky = backup with
        {
            Manifest = backup.Manifest with { Files = [backup.Manifest.Files[0] with { Path = Path.Combine("..", "..", "outside.txt") }] },
        };

        var plan = Plan(sneaky);

        Assert.Empty(plan.Items);
        Assert.Equal(UnpackText.ProblemOddPath, Assert.Single(plan.Problems).Reason);
    }

    [Fact]
    public async Task Test_mode_copies_nothing()
    {
        Write("Old/Desktop/a.txt", "a");

        var result = await Unpack(Plan(await MakeBackup()), dryRun: true);

        Assert.True(result.DryRun);
        Assert.Equal(1, result.FilesCopied);
        Assert.False(Directory.Exists(_temp.Combine("New", "Desktop")));
    }

    [Fact]
    public async Task Can_be_stopped()
    {
        Write("Old/Desktop/a.txt", "a");
        var plan = Plan(await MakeBackup());
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        var result = await Unpack(plan, token: stop.Token);

        Assert.Equal(UnpackOutcome.Stopped, result.Outcome);
        Assert.Equal(0, result.FilesCopied);
    }
}

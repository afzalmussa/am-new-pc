using System.Security.Cryptography;
using AMNewPC.Core.Files;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Programs;
using AMNewPC.Tests.Support;

namespace AMNewPC.Tests.Backup;

public sealed class BackupWriterTests : IDisposable
{
    private static readonly DateTimeOffset When = new(2026, 12, 27, 15, 30, 0, TimeSpan.Zero);

    private readonly TempDirectory _temp = new();
    private readonly MemoryLog _log = new();

    public BackupWriterTests()
    {
        Directory.CreateDirectory(_temp.Combine("PC"));
        Directory.CreateDirectory(_temp.Combine("USB"));
    }

    public void Dispose() => _temp.Dispose();

    private BackupDrive Drive => new(_temp.Combine("USB"), "USB drive", 10_000_000_000, 16_000_000_000, "exFAT", true);

    private string Write(string relative, string content)
    {
        var path = _temp.Combine(["PC", .. relative.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private FolderScan Scan(string name, FolderKind kind = FolderKind.Desktop) =>
        new FolderScanner(_log).Scan(new SourceFolder(kind, name, _temp.Combine("PC", name), false));

    private BackupRequest Request(params FolderScan[] scans) =>
        new(Drive, scans, [new InstalledProgram("Mozilla Firefox", "Mozilla", "146.0", ProgramKind.App)], "KITCHEN-PC", "jo", When);

    private static string Sha(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    private Task<BackupResult> Run(BackupRequest request, bool dryRun = false, CancellationToken token = default) =>
        new BackupWriter(_log, dryRun).RunAsync(request, null, token);

    [Fact]
    public async Task Copies_every_file_into_a_new_folder_named_after_the_PC_and_time()
    {
        Write("Desktop/letter.txt", "Dear Sam");
        Write("Desktop/Holiday/beach.jpg", "sand");
        Write("Documents/tax.pdf", "numbers");

        var result = await Run(Request(Scan("Desktop"), Scan("Documents", FolderKind.Documents)));

        Assert.Equal(BackupOutcome.Done, result.Outcome);
        Assert.Equal(_temp.Combine("USB", BackupWriter.BackupsFolderName, "KITCHEN-PC 2026-12-27 1530"), result.BackupFolder);
        Assert.Equal("Dear Sam", File.ReadAllText(Path.Combine(result.BackupFolder, "Desktop", "letter.txt")));
        Assert.Equal("sand", File.ReadAllText(Path.Combine(result.BackupFolder, "Desktop", "Holiday", "beach.jpg")));
        Assert.Equal("numbers", File.ReadAllText(Path.Combine(result.BackupFolder, "Documents", "tax.pdf")));
        Assert.Equal(3, result.FilesCopied);
        Assert.Equal(3, result.FilesChecked);
        Assert.Empty(result.Problems);
        Assert.False(File.Exists(Path.Combine(result.BackupFolder, BackupWriter.NotFinishedFileName)));
        Assert.Empty(Directory.GetFiles(result.BackupFolder, "*.partial", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Keeps_each_files_date()
    {
        var source = Write("Desktop/old.txt", "x");
        var date = new DateTime(2019, 5, 1, 9, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(source, date);

        var result = await Run(Request(Scan("Desktop")));

        Assert.Equal(date, File.GetLastWriteTimeUtc(Path.Combine(result.BackupFolder, "Desktop", "old.txt")));
    }

    [Fact]
    public async Task Never_changes_anything_on_the_PC()
    {
        var source = Write("Desktop/letter.txt", "Dear Sam");
        var before = (Sha(source), File.GetLastWriteTimeUtc(source));

        await Run(Request(Scan("Desktop")));

        Assert.Equal(before, (Sha(source), File.GetLastWriteTimeUtc(source)));
        Assert.Equal([source], Directory.GetFiles(_temp.Combine("PC"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_second_backup_goes_in_its_own_folder_and_never_replaces_the_first()
    {
        Write("Desktop/letter.txt", "first");
        var first = await Run(Request(Scan("Desktop")));
        Write("Desktop/letter.txt", "second");

        var second = await Run(Request(Scan("Desktop")));

        Assert.NotEqual(first.BackupFolder, second.BackupFolder);
        Assert.EndsWith("(2)", second.BackupFolder, StringComparison.Ordinal);
        Assert.Equal("first", File.ReadAllText(Path.Combine(first.BackupFolder, "Desktop", "letter.txt")));
        Assert.Equal("second", File.ReadAllText(Path.Combine(second.BackupFolder, "Desktop", "letter.txt")));
    }

    [Fact]
    public async Task Saves_a_details_file_with_every_files_fingerprint()
    {
        var source = Write("Desktop/letter.txt", "Dear Sam");

        var result = await Run(Request(Scan("Desktop")));

        var manifest = BackupManifest.FromJson(File.ReadAllText(Path.Combine(result.BackupFolder, BackupManifest.FileName)))!;
        Assert.True(manifest.Complete);
        Assert.Equal("KITCHEN-PC", manifest.PcName);
        var entry = Assert.Single(manifest.Files);
        Assert.Equal("Desktop", entry.Folder);
        Assert.Equal("letter.txt", entry.Path);
        Assert.Equal(Sha(source), entry.Sha256);
        Assert.Equal(8, entry.Size);
        Assert.Equal("Mozilla Firefox", Assert.Single(manifest.Programs).Name);
        Assert.Equal(_temp.Combine("PC", "Desktop"), Assert.Single(manifest.Folders).OriginalPath);
    }

    [Fact]
    public async Task Saves_the_programs_list_and_a_note_about_the_backup()
    {
        Write("Desktop/letter.txt", "x");

        var result = await Run(Request(Scan("Desktop")));

        Assert.Contains("Mozilla Firefox", File.ReadAllText(Path.Combine(result.BackupFolder, ProgramListPage.FileName)));
        Assert.Contains("KITCHEN-PC", File.ReadAllText(Path.Combine(result.BackupFolder, BackupWriter.ReadMeFileName)));
    }

    [Fact]
    public async Task Puts_a_copy_of_the_app_on_the_drive_once()
    {
        Write("Desktop/letter.txt", "x");
        var app = _temp.Combine("AMNewPC.exe");
        File.WriteAllText(app, "app");
        var request = Request(Scan("Desktop")) with { AppPath = app };

        await Run(request);
        File.WriteAllText(app, "newer app");
        await Run(request);

        Assert.Equal("app", File.ReadAllText(_temp.Combine("USB", BackupWriter.BackupsFolderName, "AMNewPC.exe")));
    }

    [Fact]
    public async Task A_file_deleted_after_it_was_found_is_listed_with_the_reason_and_the_rest_carries_on()
    {
        var gone = Write("Desktop/gone.txt", "x");
        Write("Desktop/kept.txt", "y");
        var scan = Scan("Desktop");
        File.Delete(gone);

        var result = await Run(Request(scan));

        Assert.Equal(BackupOutcome.DoneWithProblems, result.Outcome);
        var problem = Assert.Single(result.Problems);
        Assert.Equal("gone.txt", problem.Path);
        Assert.Equal(BackupText.ProblemGone, problem.Reason);
        Assert.Equal("y", File.ReadAllText(Path.Combine(result.BackupFolder, "Desktop", "kept.txt")));
    }

    [Fact]
    public async Task A_copy_that_does_not_match_is_caught_by_the_check()
    {
        Write("Desktop/a.txt", "original");
        var scan = Scan("Desktop");
        // A file whose size changed after it was listed stands in for a copy that went wrong on the drive.
        var wrong = scan with { Files = [scan.Files[0] with { Size = 999 }] };

        var result = await Run(Request(wrong));

        Assert.Equal(BackupOutcome.DoneWithProblems, result.Outcome);
        Assert.Equal(BackupText.ProblemDidNotMatch, Assert.Single(result.Problems).Reason);
        var manifest = BackupManifest.FromJson(File.ReadAllText(Path.Combine(result.BackupFolder, BackupManifest.FileName)))!;
        Assert.Empty(manifest.Files);
    }

    [Fact]
    public async Task Test_mode_writes_nothing_to_the_drive()
    {
        Write("Desktop/letter.txt", "x");

        var result = await Run(Request(Scan("Desktop")), dryRun: true);

        Assert.True(result.DryRun);
        Assert.Equal(1, result.FilesCopied);
        Assert.Empty(Directory.GetFileSystemEntries(_temp.Combine("USB")));
    }

    [Fact]
    public async Task Stopping_leaves_a_note_saying_the_backup_did_not_finish()
    {
        Write("Desktop/letter.txt", "x");
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        var result = await Run(Request(Scan("Desktop")), token: stop.Token);

        Assert.Equal(BackupOutcome.Stopped, result.Outcome);
        Assert.True(File.Exists(Path.Combine(result.BackupFolder, BackupWriter.NotFinishedFileName)));
        var manifest = BackupManifest.FromJson(File.ReadAllText(Path.Combine(result.BackupFolder, BackupManifest.FileName)))!;
        Assert.False(manifest.Complete);
    }

    [Fact]
    public async Task Reports_progress_while_copying_and_checking()
    {
        Write("Desktop/a.txt", "1");
        Write("Desktop/b.txt", "2");
        var seen = new List<BackupProgress>();
        var progress = new SyncProgress(seen.Add);

        await new BackupWriter(_log, false).RunAsync(Request(Scan("Desktop")), progress, default);

        Assert.Contains(seen, p => p.Stage == BackupStage.Copying && p.CurrentFile == "b.txt");
        Assert.Contains(seen, p => p.Stage == BackupStage.Checking);
        Assert.Equal(BackupStage.Finishing, seen[^1].Stage);
    }

    [Fact]
    public void Copy_never_replaces_a_file_that_is_already_there()
    {
        var source = Write("Desktop/a.txt", "new");
        var target = _temp.Combine("USB", "a.txt");
        File.WriteAllText(target + ".partial", "in the way");

        Assert.Throws<IOException>(() => SafeCopy.Copy(source, target, DateTime.UtcNow, default));
        Assert.Equal("in the way", File.ReadAllText(target + ".partial"));
    }

    [Theory]
    [InlineData("KITCHEN-PC 2026-12-27 1530", "KITCHEN-PC 2026-12-27 1530")]
    [InlineData("A:B*C?", "A-B-C-")]
    [InlineData("  ...  ", "Backup")]
    public void Folder_names_are_safe_for_any_drive(string name, string expected) =>
        Assert.Equal(expected, BackupWriter.SafeName(name));

    [Fact]
    public void Reasons_are_in_everyday_words()
    {
        Assert.Equal(BackupText.ProblemNotAllowed, BackupWriter.ReasonFor(new UnauthorizedAccessException()));
        Assert.Equal(BackupText.ProblemGone, BackupWriter.ReasonFor(new FileNotFoundException()));
        Assert.Equal(BackupText.ProblemNameTooLong, BackupWriter.ReasonFor(new PathTooLongException()));
        Assert.Equal(BackupText.ProblemInUse, BackupWriter.ReasonFor(new IOException("in use", unchecked((int)0x80070020))));
        Assert.Equal(BackupText.ProblemCouldNotCopy, BackupWriter.ReasonFor(new IOException("other")));
    }

    private sealed class SyncProgress(Action<BackupProgress> report) : IProgress<BackupProgress>
    {
        public void Report(BackupProgress value) => report(value);
    }
}

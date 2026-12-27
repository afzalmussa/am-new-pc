using AMNewPC.Core.Backup;
using AMNewPC.Core.Wording;

namespace AMNewPC.Tests.Backup;

public class BackupTextTests
{
    [Theory]
    [InlineData(0, "0 bytes")]
    [InlineData(1, "1 byte")]
    [InlineData(1023, "1023 bytes")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(10L * 1024 * 1024, "10 MB")]
    [InlineData(150L * 1024 * 1024, "150 MB")]
    [InlineData(1288490189L, "1.2 GB")]
    public void Sizes_read_like_File_Explorer(long bytes, string expected) =>
        Assert.Equal(expected, BackupText.Size(bytes));

    [Theory]
    [InlineData(1, "file", "1 file")]
    [InlineData(2, "file", "2 files")]
    [InlineData(12345, "file", "12,345 files")]
    [InlineData(3, "entry", "3 entries")]
    public void Counts_use_the_right_plural(long n, string word, string expected) =>
        Assert.Equal(expected, BackupText.Count(n, word));

    [Fact]
    public void Everything_the_screens_build_from_parts_passes_the_wording_rules()
    {
        var drive = new BackupDrive(@"E:\", "SANDISK", 5_000_000_000, 32_000_000_000, "FAT32", true);
        var scan = new FolderScan(
            new SourceFolder(FolderKind.Desktop, "Desktop", @"C:\Users\Jo\Desktop", false),
            [new ScannedFile(@"C:\Users\Jo\Desktop\a.jpg", "a.jpg", 10, DateTime.UtcNow)],
            [new SkippedItem("x.lnk", SkipReason.Shortcut), new SkippedItem("y", SkipReason.OnlineOnly), new SkippedItem("z", SkipReason.CantRead)]);
        var big = new ScannedFile("film", "film", 5_000_000_000, DateTime.UtcNow);

        var texts = new List<string>
        {
            BackupText.FolderSummary(scan),
            BackupText.LeftOutSummary(scan),
            BackupText.DriveSummary(drive),
            BackupText.Plan(10, 1000, drive),
            BackupText.ConfirmBody(10, 1000, drive),
            BackupText.Space(new SpaceCheckResult(SpaceVerdict.Fits, 10, 100, [])),
            BackupText.Space(new SpaceCheckResult(SpaceVerdict.NotEnoughSpace, 100, 10, [])),
            BackupText.Space(new SpaceCheckResult(SpaceVerdict.FitsWithoutLargeFiles, 10, 100, [big])),
            BackupText.ReadMe("KITCHEN-PC", DateTimeOffset.Now),
        };
        foreach (var stage in Enum.GetValues<BackupStage>())
        {
            texts.Add(BackupText.Progress(new BackupProgress(stage, 1, 2, 10, 20, "a.jpg")));
        }

        foreach (var outcome in Enum.GetValues<BackupOutcome>())
        {
            texts.Add(BackupText.ResultHeading(outcome));
            texts.Add(BackupText.ResultBody(new BackupResult(outcome, "E:\\x", 3, 3, 300, [new FileProblem("Desktop", "a.jpg", BackupText.ProblemInUse)], false)));
        }

        foreach (var text in texts)
        {
            Assert.True(WordingRules.Passes(text), $"\"{text}\" -> {string.Join(", ", WordingRules.Check(text))}");
        }
    }

    [Fact]
    public void Left_out_summary_says_nothing_when_nothing_worth_mentioning_was_left_out()
    {
        var scan = new FolderScan(new SourceFolder(FolderKind.Desktop, "Desktop", "x", false), [], [new SkippedItem("desktop.ini", SkipReason.SystemFile)]);

        Assert.Equal("", BackupText.LeftOutSummary(scan));
    }
}

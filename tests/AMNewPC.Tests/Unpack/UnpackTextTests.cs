using AMNewPC.Core.Backup;
using AMNewPC.Core.Unpack;
using AMNewPC.Core.Wording;

namespace AMNewPC.Tests.Unpack;

public class UnpackTextTests
{
    private static FoundBackup Backup() => new(@"E:\AM New PC backups\OLD-PC 2026-12-27 1530", new BackupManifest
    {
        AppVersion = "0.1.0",
        Created = DateTimeOffset.Now,
        PcName = "OLD-PC",
        UserName = "jo",
        Complete = true,
        Folders = [new ManifestFolder(FolderKind.Desktop, "Desktop", @"C:\Users\Jo\Desktop")],
        Files = [new ManifestFile("Desktop", "a.txt", 10, "00", DateTime.UtcNow)],
        Programs = [],
    });

    [Fact]
    public void Everything_the_screens_build_from_parts_passes_the_wording_rules()
    {
        var backup = Backup();
        var file = backup.Manifest.Files[0];
        var plan = new UnpackPlan(backup,
            [new UnpackItem(file, "s", "t", UnpackAction.Copy), new UnpackItem(file, "s", "t2", UnpackAction.CopyRenamed), new UnpackItem(file, "s", "t3", UnpackAction.AlreadyThere)],
            []);
        var folder = backup.Manifest.Folders[0];

        var texts = new List<string>
        {
            UnpackText.BackupSummary(backup),
            UnpackText.BackupDetail(backup),
            UnpackText.Unusable([new UnusableBackup("a", UnusableReason.NotFinished), new UnusableBackup("b", UnusableReason.TooNew)]),
            UnpackText.FolderGoesTo(new FolderDestination(folder, @"C:\Users\Sam\OneDrive\Desktop", true), 10, 1),
            UnpackText.FolderGoesTo(new FolderDestination(folder, null, false), 10, 1),
            UnpackText.Plan(plan),
            UnpackText.Plan(plan with { Items = [new UnpackItem(file, "s", "t", UnpackAction.AlreadyThere)] }),
            UnpackText.Space(100, 1000),
            UnpackText.Space(1000, 100),
            UnpackText.ConfirmBody(plan),
        };
        foreach (var stage in Enum.GetValues<BackupStage>())
        {
            texts.Add(UnpackText.Progress(new UnpackProgress(stage, 1, 2, 10, 20, "a.txt")));
        }

        foreach (var outcome in Enum.GetValues<UnpackOutcome>())
        {
            texts.Add(UnpackText.ResultHeading(outcome));
            texts.Add(UnpackText.ResultBody(new UnpackResult(outcome, 3, 300, 2, ["x (from old PC).txt"], [], false)));
        }

        foreach (var text in texts)
        {
            Assert.True(WordingRules.Passes(text), $"\"{text}\" -> {string.Join(", ", WordingRules.Check(text))}");
        }
    }

    [Fact]
    public void Says_when_everything_is_already_here()
    {
        var backup = Backup();
        var plan = new UnpackPlan(backup, [new UnpackItem(backup.Manifest.Files[0], "s", "t", UnpackAction.AlreadyThere)], []);

        Assert.Equal("That file is already on this PC, so there's nothing to copy.", UnpackText.Plan(plan));
    }
}

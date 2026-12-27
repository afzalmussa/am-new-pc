using AMNewPC.Core.Backup;
using AMNewPC.Tests.Support;

namespace AMNewPC.Tests.Backup;

public sealed class FolderScannerTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly MemoryLog _log = new();

    public void Dispose() => _temp.Dispose();

    private SourceFolder Folder(string name = "Desktop") =>
        new(FolderKind.Desktop, name, _temp.Combine(name), InOneDrive: false);

    private string Write(string relative, string content = "hello")
    {
        var path = _temp.Combine(relative.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void Finds_files_in_the_folder_and_every_folder_under_it()
    {
        Write("Desktop/letter.txt", "abc");
        Write("Desktop/Holiday/beach.jpg", "12345");
        Write("Desktop/Holiday/Day 2/sea.jpg", "1");

        var scan = new FolderScanner(_log).Scan(Folder());

        Assert.Equal(
            ["Holiday/beach.jpg", "Holiday/Day 2/sea.jpg", "letter.txt"],
            scan.Files.Select(f => f.RelativePath.Replace('\\', '/')));
        Assert.Equal(9, scan.TotalBytes);
        Assert.Equal(3, scan.FileCount);
    }

    [Fact]
    public void Leaves_out_program_shortcuts_and_says_why()
    {
        Write("Desktop/Word.lnk");
        Write("Desktop/photo.jpg");

        var scan = new FolderScanner(_log).Scan(Folder());

        Assert.Equal(["photo.jpg"], scan.Files.Select(f => f.RelativePath));
        Assert.Contains(scan.WorthMentioning, s => s.Reason == SkipReason.Shortcut && s.Path.EndsWith("Word.lnk", StringComparison.Ordinal));
    }

    [Fact]
    public void Web_shortcuts_are_kept_because_they_work_on_any_PC()
    {
        Write("Desktop/BBC News.url", "[InternetShortcut]\nURL=https://www.bbc.co.uk/news");

        var scan = new FolderScanner(_log).Scan(Folder());

        Assert.Equal(["BBC News.url"], scan.Files.Select(f => f.RelativePath));
    }

    [Fact]
    public void Leaves_out_Windows_and_Office_housekeeping_files_without_mentioning_them()
    {
        Write("Desktop/desktop.ini");
        Write("Desktop/Thumbs.db");
        Write("Desktop/~$report.docx");
        Write("Desktop/report.docx");

        var scan = new FolderScanner(_log).Scan(Folder());

        Assert.Equal(["report.docx"], scan.Files.Select(f => f.RelativePath));
        Assert.Empty(scan.WorthMentioning);
        Assert.Equal(3, scan.Skipped.Count);
    }

    [Fact]
    public void Does_not_follow_linked_folders()
    {
        Write("Elsewhere/big.bin", "data");
        Write("Desktop/real.txt");
        Directory.CreateSymbolicLink(_temp.Combine("Desktop", "Link to elsewhere"), _temp.Combine("Elsewhere"));

        var scan = new FolderScanner(_log).Scan(Folder());

        Assert.Equal(["real.txt"], scan.Files.Select(f => f.RelativePath));
        Assert.Contains(scan.Skipped, s => s.Reason == SkipReason.LinkedFolder);
    }

    [Fact]
    public void A_missing_folder_has_nothing_to_back_up()
    {
        var scan = new FolderScanner(_log).Scan(Folder("Not there"));

        Assert.Empty(scan.Files);
        Assert.Equal(0, scan.TotalBytes);
    }

    [Fact]
    public void Only_reads_nothing_in_the_folder_changes()
    {
        var file = Write("Desktop/letter.txt", "abc");
        var before = File.GetLastWriteTimeUtc(file);

        new FolderScanner(_log).Scan(Folder());

        Assert.Equal("abc", File.ReadAllText(file));
        Assert.Equal(before, File.GetLastWriteTimeUtc(file));
        Assert.Single(Directory.GetFileSystemEntries(_temp.Combine("Desktop")));
    }

    [Fact]
    public void Can_be_stopped()
    {
        Write("Desktop/a.txt");
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        Assert.Throws<OperationCanceledException>(() => new FolderScanner(_log).Scan(Folder(), stop.Token));
    }
}

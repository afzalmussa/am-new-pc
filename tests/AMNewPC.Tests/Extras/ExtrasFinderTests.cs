using AMNewPC.Core.Backup;
using AMNewPC.Core.Extras;
using AMNewPC.Core.Files;
using AMNewPC.Core.Programs;
using AMNewPC.Core.Unpack;
using AMNewPC.Tests.Support;

namespace AMNewPC.Tests.Extras;

public sealed class ExtrasFinderTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly MemoryLog _log = new();

    public void Dispose() => _temp.Dispose();

    private string Write(string relative, string content)
    {
        var path = _temp.Combine(relative.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private sealed class Locations(ExtraLocations locations) : IExtraLocations
    {
        public ExtraLocations Get() => locations;
    }

    private ExtraLocations OldPc(string? wallpaper = null) => new(
        SavedGames: _temp.Combine("Old", "Saved Games"),
        LocalAppData: _temp.Combine("Old", "Local"),
        RoamingAppData: _temp.Combine("Old", "Roaming"),
        WallpaperSetting: wallpaper,
        WindowsFolder: _temp.Combine("Windows"));

    private SourceFolder OldDocuments => new(FolderKind.Documents, "Documents", _temp.Combine("Old", "Documents"), false);

    private IReadOnlyList<FolderScan> Find(ExtraLocations where) =>
        new ExtrasFinder(new Locations(where), new FolderScanner(_log), _log, _temp.Combine("Staging")).Find([OldDocuments]);

    [Fact]
    public void Finds_Outlook_files_but_not_the_copies_Outlook_makes_again()
    {
        Write("Old/Documents/Outlook Files/archive.pst", "old mail");
        Write("Old/Local/Microsoft/Outlook/archive.pst", "more old mail");
        Write("Old/Local/Microsoft/Outlook/jo@example.com.ost", "copy of online mail");

        var email = Assert.Single(Find(OldPc()), s => s.Folder.Kind == FolderKind.Email);

        Assert.Equal(["archive (2).pst", "archive.pst"], email.Files.Select(f => f.RelativePath).Order(StringComparer.Ordinal));
        Assert.Equal(ExtrasFinder.EmailName, email.Folder.Name);
    }

    [Fact]
    public void Finds_game_saves_in_both_places()
    {
        Write("Old/Saved Games/Quest/slot1.sav", "level 9");
        Write("Old/Documents/My Games/Racer/save.dat", "lap 3");

        var games = Assert.Single(Find(OldPc()), s => s.Folder.Kind == FolderKind.GameSaves);

        Assert.Equal([Path.Combine("My Games", "Racer", "save.dat"), Path.Combine("Saved Games", "Quest", "slot1.sav")],
            games.Files.Select(f => f.RelativePath).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Finds_the_wallpaper_picture()
    {
        var picture = Write("Old/Pictures/dog.jpg", "woof");

        var wallpaper = Assert.Single(Find(OldPc(picture)), s => s.Folder.Kind == FolderKind.Wallpaper);

        Assert.Equal("dog.jpg", Assert.Single(wallpaper.Files).RelativePath);
    }

    [Fact]
    public void Uses_the_copy_Windows_keeps_when_the_wallpaper_picture_has_gone()
    {
        var copy = _temp.Combine("Old", "Roaming", "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.WriteAllBytes(copy, [0x89, (byte)'P', (byte)'N', (byte)'G', 1, 2, 3]);

        var wallpaper = Assert.Single(Find(OldPc(_temp.Combine("Old", "Pictures", "gone.jpg"))), s => s.Folder.Kind == FolderKind.Wallpaper);

        var file = Assert.Single(wallpaper.Files);
        Assert.Equal("gone.png", file.RelativePath);
        Assert.Equal(copy, file.FullPath);
    }

    [Fact]
    public void Leaves_out_wallpapers_that_come_with_Windows_and_plain_colours()
    {
        var stock = Write("Windows/Web/Wallpaper/img0.jpg", "hills");

        Assert.DoesNotContain(Find(OldPc(stock)), s => s.Folder.Kind == FolderKind.Wallpaper);
        Assert.DoesNotContain(Find(OldPc("")), s => s.Folder.Kind == FolderKind.Wallpaper);
    }

    [Fact]
    public void Saves_bookmarks_as_files_and_clears_out_last_time()
    {
        Write("Old/Local/Google/Chrome/User Data/Default/Bookmarks", BookmarkReaderTests.ChromeJson);
        Write("Staging/left over.html", "old");

        var bookmarks = Assert.Single(Find(OldPc()), s => s.Folder.Kind == FolderKind.Bookmarks);

        Assert.Equal(["Chrome bookmarks.html", BookmarksExporter.GuideFileName], bookmarks.Files.Select(f => f.RelativePath).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Finds_nothing_on_a_PC_without_any_extras() => Assert.Empty(Find(OldPc()));

    [Fact]
    public void Takes_out_files_that_a_ticked_folder_already_copies()
    {
        Write("Old/Saved Games/Quest/slot1.sav", "level 9");
        Write("Old/Documents/My Games/Racer/save.dat", "lap 3");
        var games = Find(OldPc()).Single(s => s.Folder.Kind == FolderKind.GameSaves);

        var trimmed = ScanOverlap.Without(games, [OldDocuments.Path]);

        Assert.Equal(Path.Combine("Saved Games", "Quest", "slot1.sav"), Assert.Single(trimmed.Files).RelativePath);
        Assert.Equal(7, trimmed.TotalBytes);
        Assert.Same(games, ScanOverlap.Without(games, [_temp.Combine("Old", "Desktop")]));
    }

    [Fact]
    public async Task Backs_up_and_unpacks_the_extras_into_the_right_places()
    {
        Write("Old/Saved Games/Quest/slot1.sav", "level 9");
        Write("Old/Documents/My Games/Racer/save.dat", "lap 3");
        Write("Old/Documents/Outlook Files/archive.pst", "old mail");
        var picture = Write("Old/Pictures/dog.jpg", "woof");
        Write("Old/Local/Microsoft/Edge/User Data/Default/Bookmarks", BookmarkReaderTests.ChromeJson);
        var usb = _temp.Combine("USB");
        Directory.CreateDirectory(usb);

        var scans = Find(OldPc(picture));
        Assert.Equal(4, scans.Count);
        var drive = new BackupDrive(usb, "USB drive", 10_000_000_000, 16_000_000_000, "exFAT", true);
        await new BackupWriter(_log, false).RunAsync(new BackupRequest(drive, scans, Array.Empty<InstalledProgram>(), "OLD-PC", "jo", DateTimeOffset.Now), null, default);
        var backup = Assert.Single(new BackupFinder(_log).Find([usb]).Backups);

        var newDocuments = _temp.Combine("New", "Documents");
        var newPictures = _temp.Combine("New", "Pictures");
        var newSavedGames = _temp.Combine("New", "Saved Games");
        IReadOnlyList<SourceFolder> here =
        [
            new(FolderKind.Documents, "Documents", newDocuments, false),
            new(FolderKind.Pictures, "Pictures", newPictures, false),
        ];
        var extrasHere = new ExtraLocations(newSavedGames, null, null, null, null);
        var destinations = UnpackPlanner.Destinations(backup, here, extrasHere);
        var plan = new UnpackPlanner(_log).Plan(backup, destinations);
        var result = await new UnpackWriter(_log, false).RunAsync(plan, null, default);

        Assert.Equal(UnpackOutcome.Done, result.Outcome);
        Assert.Equal("level 9", File.ReadAllText(Path.Combine(newSavedGames, "Quest", "slot1.sav")));
        Assert.Equal("lap 3", File.ReadAllText(Path.Combine(newDocuments, "My Games", "Racer", "save.dat")));
        Assert.Equal("old mail", File.ReadAllText(Path.Combine(newDocuments, "Outlook Files", "archive.pst")));
        Assert.Equal("woof", File.ReadAllText(Path.Combine(newPictures, UnpackPlanner.WallpaperFolderName, "dog.jpg")));
        Assert.True(File.Exists(Path.Combine(newDocuments, UnpackPlanner.BookmarksFolderName, "Edge bookmarks.html")));
        Assert.True(File.Exists(Path.Combine(newDocuments, UnpackPlanner.BookmarksFolderName, BookmarksExporter.GuideFileName)));

        var games = destinations.Single(d => d.Folder.Kind == FolderKind.GameSaves);
        Assert.Contains(" and ", UnpackText.FolderGoesTo(games, 12, 2), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leaves_game_saves_out_when_this_PC_has_nowhere_for_them()
    {
        Write("Old/Saved Games/Quest/slot1.sav", "level 9");
        var usb = _temp.Combine("USB");
        Directory.CreateDirectory(usb);
        var drive = new BackupDrive(usb, "USB drive", 10_000_000_000, 16_000_000_000, "exFAT", true);
        await new BackupWriter(_log, false).RunAsync(new BackupRequest(drive, Find(OldPc()), Array.Empty<InstalledProgram>(), "OLD-PC", "jo", DateTimeOffset.Now), null, default);
        var backup = Assert.Single(new BackupFinder(_log).Find([usb]).Backups);

        // Documents is here, but Windows didn't say where Saved Games is.
        var destinations = UnpackPlanner.Destinations(backup, [new SourceFolder(FolderKind.Documents, "Documents", _temp.Combine("New", "Documents"), false)], null);
        var plan = new UnpackPlanner(_log).Plan(backup, destinations);

        Assert.Empty(plan.Items);
        Assert.Equal(UnpackText.ProblemNoFolderHere, Assert.Single(plan.Problems).Reason);
    }

    [Fact]
    public void Next_steps_mention_each_extra_that_was_unpacked()
    {
        Assert.Equal(UnpackText.NextSteps, UnpackText.NextStepsFor([FolderKind.Desktop]));

        var text = UnpackText.NextStepsFor([FolderKind.Email, FolderKind.Wallpaper, FolderKind.GameSaves, FolderKind.Bookmarks]);

        Assert.Contains("Open Outlook Data File", text, StringComparison.Ordinal);
        Assert.Contains("Set as desktop background", text, StringComparison.Ordinal);
        Assert.Contains(UnpackPlanner.BookmarksFolderName, text, StringComparison.Ordinal);
        Assert.Contains("Game saves", text, StringComparison.Ordinal);
    }
}

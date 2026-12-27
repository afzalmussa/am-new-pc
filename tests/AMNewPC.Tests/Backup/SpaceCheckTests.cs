using AMNewPC.Core.Backup;

namespace AMNewPC.Tests.Backup;

public class SpaceCheckTests
{
    private const long GB = 1024L * 1024 * 1024;

    private static BackupDrive Drive(long free, string format = "exFAT") => new(@"E:\", "USB drive", free, free * 2, format, true);

    private static ScannedFile File(long size, string name = "a.jpg") => new(name, name, size, DateTime.UtcNow);

    [Fact]
    public void Fits_when_there_is_room_to_spare()
    {
        var result = SpaceCheck.Check(Drive(10 * GB), [File(2 * GB), File(1 * GB)]);

        Assert.Equal(SpaceVerdict.Fits, result.Verdict);
        Assert.True(result.CanStart);
        Assert.Equal(0, result.ShortBy);
    }

    [Fact]
    public void Does_not_fit_when_the_drive_is_too_small()
    {
        var result = SpaceCheck.Check(Drive(1 * GB), [File(2 * GB)]);

        Assert.Equal(SpaceVerdict.NotEnoughSpace, result.Verdict);
        Assert.False(result.CanStart);
        Assert.True(result.ShortBy > 1 * GB);
    }

    [Fact]
    public void Keeps_some_room_spare_rather_than_filling_the_drive_to_the_last_byte()
    {
        var result = SpaceCheck.Check(Drive(2 * GB), [File(2 * GB)]);

        Assert.Equal(SpaceVerdict.NotEnoughSpace, result.Verdict);
    }

    [Theory]
    [InlineData("FAT32")]
    [InlineData("fat32")]
    [InlineData("FAT")]
    public void Files_of_4_GB_or_more_cannot_go_on_a_FAT32_drive(string format)
    {
        var big = File(5 * GB, "film.mp4");
        var result = SpaceCheck.Check(Drive(100 * GB, format), [big, File(1 * GB)]);

        Assert.Equal(SpaceVerdict.FitsWithoutLargeFiles, result.Verdict);
        Assert.Equal([big], result.TooBigFiles);
        Assert.True(result.CanStart);
    }

    [Theory]
    [InlineData("exFAT")]
    [InlineData("NTFS")]
    public void Big_files_are_fine_on_exFAT_and_NTFS(string format)
    {
        var result = SpaceCheck.Check(Drive(100 * GB, format), [File(5 * GB)]);

        Assert.Equal(SpaceVerdict.Fits, result.Verdict);
        Assert.Empty(result.TooBigFiles);
    }
}

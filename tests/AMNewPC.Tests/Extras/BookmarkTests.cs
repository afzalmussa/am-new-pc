using System.Buffers.Binary;
using System.Text;
using AMNewPC.Core.Extras;
using AMNewPC.Core.Logging;
using AMNewPC.Tests.Support;

namespace AMNewPC.Tests.Extras;

public class Lz4Tests
{
    [Fact]
    public void Unpacks_literals_and_repeats()
    {
        // "abc", then repeat it for 9 bytes, then "XYZ".
        byte[] block = [0x35, (byte)'a', (byte)'b', (byte)'c', 3, 0, 0x30, (byte)'X', (byte)'Y', (byte)'Z'];

        Assert.Equal("abcabcabcabcXYZ", Encoding.ASCII.GetString(Lz4.UnpackBlock(block, 15)));
    }

    [Fact]
    public void Unpacks_long_runs_of_literals()
    {
        var text = "twenty letters here.";
        var block = new byte[] { 0xF0, 5 }.Concat(Encoding.ASCII.GetBytes(text)).ToArray();

        Assert.Equal(text, Encoding.ASCII.GetString(Lz4.UnpackBlock(block, 20)));
    }

    [Fact]
    public void Reads_a_Firefox_file()
    {
        Assert.Equal("{}", Encoding.ASCII.GetString(Lz4.UnpackMozilla(MozLz4("{}"))));
    }

    [Theory]
    [InlineData(new byte[] { 0x10, (byte)'a', 9, 0 })] // points back further than there is data
    [InlineData(new byte[] { 0x50, (byte)'a' })] // says 5 letters, has 1
    public void Turns_down_damaged_data(byte[] block) =>
        Assert.Throws<InvalidDataException>(() => Lz4.UnpackBlock(block, 10));

    [Fact]
    public void Turns_down_files_that_are_not_from_Firefox() =>
        Assert.Throws<InvalidDataException>(() => Lz4.UnpackMozilla("not a firefox file"u8));

    /// <summary>A .jsonlz4 file holding the text as literals only, which is valid LZ4.</summary>
    internal static byte[] MozLz4(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var block = new List<byte>();
        if (bytes.Length < 15)
        {
            block.Add((byte)(bytes.Length << 4));
        }
        else
        {
            block.Add(0xF0);
            var rest = bytes.Length - 15;
            while (rest >= 255)
            {
                block.Add(255);
                rest -= 255;
            }

            block.Add((byte)rest);
        }

        block.AddRange(bytes);
        var size = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)bytes.Length);
        return [.. "mozLz40\0"u8.ToArray(), .. size, .. block];
    }
}

public sealed class BookmarkReaderTests
{
    internal const string ChromeJson = """
        {
          "roots": {
            "bookmark_bar": { "type": "folder", "name": "Bookmarks bar", "children": [
              { "type": "url", "name": "BBC News", "url": "https://www.bbc.co.uk/news", "date_added": "13380000000000000" },
              { "type": "folder", "name": "Recipes", "children": [
                { "type": "url", "name": "", "url": "https://example.org/soup" },
                { "type": "url", "name": "Settings", "url": "chrome://settings" }
              ] }
            ] },
            "other": { "type": "folder", "children": [] },
            "synced": { "type": "folder", "children": [ { "type": "url", "name": "Phone link", "url": "http://example.com/" } ] }
          }
        }
        """;

    internal const string FirefoxJson = """
        { "guid": "root________", "children": [
          { "guid": "menu________", "title": "menu", "children": [
            { "type": "text/x-moz-place", "title": "Mozilla", "uri": "https://www.mozilla.org/", "dateAdded": 1700000000000000 },
            { "type": "text/x-moz-place-separator" },
            { "type": "text/x-moz-place", "title": "Script", "uri": "javascript:alert(1)" }
          ] },
          { "guid": "toolbar_____", "title": "toolbar", "children": [
            { "type": "text/x-moz-place-container", "title": "Shops", "children": [
              { "type": "text/x-moz-place", "title": "Tea & cake", "uri": "https://example.net/?a=1&b=2" }
            ] }
          ] },
          { "guid": "unfiled_____", "title": "unfiled", "children": [] }
        ] }
        """;

    [Fact]
    public void Reads_Edge_and_Chrome_bookmarks_and_leaves_out_browser_pages()
    {
        var roots = BookmarkReaders.ReadChromium(ChromeJson, "Favorites bar", "Other favorites");

        Assert.Equal(["Favorites bar", "Mobile bookmarks"], roots.Select(r => r.Title));
        var bar = roots[0];
        Assert.True(bar.IsToolbar);
        Assert.Equal(2, bar.CountLinks());
        Assert.Equal(1_735_526_400, bar.Children[0].AddedUnixSeconds);
        var recipes = bar.Children[1];
        Assert.True(recipes.IsFolder);
        Assert.Equal("https://example.org/soup", Assert.Single(recipes.Children).Title);
    }

    [Fact]
    public void Reads_Firefox_bookmarks_and_leaves_out_bits_of_script()
    {
        var roots = BookmarkReaders.ReadFirefox(FirefoxJson);

        Assert.Equal(["Bookmarks menu", "Bookmarks toolbar"], roots.Select(r => r.Title));
        Assert.Equal("Mozilla", Assert.Single(roots[0].Children).Title);
        Assert.Equal(1_700_000_000, roots[0].Children[0].AddedUnixSeconds);
        Assert.True(roots[1].IsToolbar);
    }

    [Fact]
    public void Writes_a_bookmarks_file_browsers_can_bring_in()
    {
        var html = BookmarksPage.Build(BookmarkReaders.ReadFirefox(FirefoxJson));

        Assert.StartsWith("<!DOCTYPE NETSCAPE-Bookmark-file-1>", html, StringComparison.Ordinal);
        Assert.Contains("<H3 PERSONAL_TOOLBAR_FOLDER=\"true\">Bookmarks toolbar</H3>", html, StringComparison.Ordinal);
        Assert.Contains("<A HREF=\"https://example.net/?a=1&amp;b=2\">Tea &amp; cake</A>", html, StringComparison.Ordinal);
        Assert.Contains("ADD_DATE=\"1700000000\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class BookmarksExporterTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public void Saves_a_file_for_each_browser_profile_with_a_guide()
    {
        var local = _temp.Combine("Local");
        var roaming = _temp.Combine("Roaming");
        var edge = Path.Combine(local, "Microsoft", "Edge", "User Data");
        Write(Path.Combine(edge, "Default", "Bookmarks"), BookmarkReaderTests.ChromeJson);
        Write(Path.Combine(edge, "Profile 1", "Bookmarks"), BookmarkReaderTests.ChromeJson);
        Write(Path.Combine(edge, "Local State"), """{ "profile": { "info_cache": { "Default": { "name": "Personal" }, "Profile 1": { "name": "Work: office" } } } }""");
        Write(Path.Combine(local, "Google", "Chrome", "User Data", "Default", "Bookmarks"), "{ damaged");
        var backups = Path.Combine(roaming, "Mozilla", "Firefox", "Profiles", "ab12cd.default-release", "bookmarkbackups");
        Directory.CreateDirectory(backups);
        File.WriteAllBytes(Path.Combine(backups, "bookmarks-old.jsonlz4"), Lz4Tests.MozLz4("""{ "children": [] }"""));
        File.SetLastWriteTimeUtc(Path.Combine(backups, "bookmarks-old.jsonlz4"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.WriteAllBytes(Path.Combine(backups, "bookmarks-new.jsonlz4"), Lz4Tests.MozLz4(BookmarkReaderTests.FirefoxJson));
        var output = _temp.Combine("Out");
        Directory.CreateDirectory(output);
        var log = new MemoryLog();

        var saved = new BookmarksExporter(log).Export(local, roaming, output);

        Assert.Equal(["Edge bookmarks (Personal).html", "Edge bookmarks (Work  office).html", "Firefox bookmarks.html"],
            saved.Select(s => Path.GetFileName(s.FilePath)).Order(StringComparer.Ordinal));
        Assert.Equal(2, saved.Single(s => s.Browser == "Firefox").Links);
        Assert.True(File.Exists(Path.Combine(output, BookmarksExporter.GuideFileName)));
        Assert.True(log.Has(LogLevel.Warning, "Chrome bookmarks"));
    }

    [Fact]
    public void Saves_nothing_when_there_are_no_browsers()
    {
        var output = _temp.Combine("Out");
        Directory.CreateDirectory(output);

        Assert.Empty(new BookmarksExporter(new MemoryLog()).Export(_temp.Combine("Local"), _temp.Combine("Roaming"), output));
        Assert.Empty(Directory.GetFiles(output));
    }
}

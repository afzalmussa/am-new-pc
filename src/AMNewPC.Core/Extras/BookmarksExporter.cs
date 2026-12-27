using System.Text;
using System.Text.Json;
using AMNewPC.Core.Logging;

namespace AMNewPC.Core.Extras;

/// <summary>One browser profile's bookmarks, saved as a file.</summary>
public sealed record ExportedBookmarks(string Browser, string FilePath, int Links);

/// <summary>
/// Saves the bookmarks from Edge, Chrome and Firefox as bookmarks HTML files in a folder of AM New PC's
/// own, ready to go in the backup. Only reads the browsers' files, and works with the browsers still open.
/// </summary>
public sealed class BookmarksExporter(IAppLog log)
{
    public const string GuideFileName = "How to bring in your bookmarks.txt";

    public IReadOnlyList<ExportedBookmarks> Export(string? localAppData, string? roamingAppData, string toFolder)
    {
        var saved = new List<ExportedBookmarks>();
        if (localAppData is not null)
        {
            ExportChromium("Edge", Path.Combine(localAppData, "Microsoft", "Edge", "User Data"), "Favorites bar", "Other favorites", toFolder, saved);
            ExportChromium("Chrome", Path.Combine(localAppData, "Google", "Chrome", "User Data"), "Bookmarks bar", "Other bookmarks", toFolder, saved);
        }

        if (roamingAppData is not null)
        {
            ExportFirefox(Path.Combine(roamingAppData, "Mozilla", "Firefox", "Profiles"), toFolder, saved);
        }

        if (saved.Count > 0)
        {
            File.WriteAllText(Path.Combine(toFolder, GuideFileName), Guide, Encoding.UTF8);
        }

        log.Info($"Bookmarks saved: {(saved.Count == 0 ? "none found" : string.Join("; ", saved.Select(s => $"{Path.GetFileName(s.FilePath)} ({s.Links} links)")))}.");
        return saved;
    }

    private void ExportChromium(string browser, string userData, string toolbarName, string otherName, string toFolder, List<ExportedBookmarks> saved)
    {
        if (!Directory.Exists(userData))
        {
            return;
        }

        var names = ProfileNames(Path.Combine(userData, "Local State"));
        var profiles = SafeList(() => Directory.GetDirectories(userData))
            .Where(dir => File.Exists(Path.Combine(dir, "Bookmarks")))
            .OrderBy(dir => Path.GetFileName(dir) == "Default" ? 0 : 1)
            .ThenBy(dir => dir, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var found = new List<(string Label, IReadOnlyList<Bookmark> Bookmarks)>();
        foreach (var profile in profiles)
        {
            try
            {
                var bookmarks = BookmarkReaders.ReadChromium(ReadShared(Path.Combine(profile, "Bookmarks")), toolbarName, otherName);
                var folder = Path.GetFileName(profile);
                found.Add((names.TryGetValue(folder, out var name) && name.Length > 0 ? name : folder, bookmarks));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                log.Warning($"Couldn't read the {browser} bookmarks in {profile}: {ex.Message}");
            }
        }

        Save(browser, found, toFolder, saved);
    }

    private void ExportFirefox(string profilesFolder, string toFolder, List<ExportedBookmarks> saved)
    {
        if (!Directory.Exists(profilesFolder))
        {
            return;
        }

        var found = new List<(string Label, IReadOnlyList<Bookmark> Bookmarks)>();
        foreach (var profile in SafeList(() => Directory.GetDirectories(profilesFolder)).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var backups = Path.Combine(profile, "bookmarkbackups");
            var latest = SafeList(() => Directory.Exists(backups) ? Directory.GetFiles(backups, "*.jsonlz4") : [])
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (latest is null)
            {
                log.Info($"No Firefox bookmark backup in {profile}.");
                continue;
            }

            try
            {
                var json = Encoding.UTF8.GetString(Lz4.UnpackMozilla(File.ReadAllBytes(latest)));
                // Firefox names profile folders like "x1y2z3.default-release". The part after the dot is the readable bit.
                var folder = Path.GetFileName(profile);
                var dot = folder.IndexOf('.');
                found.Add((dot >= 0 ? folder[(dot + 1)..] : folder, BookmarkReaders.ReadFirefox(json)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                log.Warning($"Couldn't read the Firefox bookmarks in {latest}: {ex.Message}");
            }
        }

        Save("Firefox", found, toFolder, saved);
    }

    private void Save(string browser, List<(string Label, IReadOnlyList<Bookmark> Bookmarks)> found, string toFolder, List<ExportedBookmarks> saved)
    {
        var withLinks = found.Where(f => f.Bookmarks.Sum(b => b.CountLinks()) > 0).ToList();
        foreach (var (label, bookmarks) in withLinks)
        {
            var name = withLinks.Count == 1 ? $"{browser} bookmarks" : $"{browser} bookmarks ({SafeName(label)})";
            var path = Path.Combine(toFolder, name + ".html");
            for (var n = 2; File.Exists(path); n++)
            {
                path = Path.Combine(toFolder, $"{name} {n}.html");
            }

            Directory.CreateDirectory(toFolder);
            File.WriteAllText(path, BookmarksPage.Build(bookmarks), new UTF8Encoding(false));
            saved.Add(new ExportedBookmarks(browser, path, bookmarks.Sum(b => b.CountLinks())));
        }
    }

    /// <summary>The names people gave their browser profiles, from the browser's "Local State" file.</summary>
    private Dictionary<string, string> ProfileNames(string localState)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(localState))
            {
                return names;
            }

            using var document = JsonDocument.Parse(ReadShared(localState));
            if (document.RootElement.TryGetProperty("profile", out var profile)
                && profile.TryGetProperty("info_cache", out var cache)
                && cache.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in cache.EnumerateObject())
                {
                    if (entry.Value.ValueKind == JsonValueKind.Object && entry.Value.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
                    {
                        names[entry.Name] = name.GetString() ?? "";
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Warning($"Couldn't read the browser profile names in {localState}: {ex.Message}");
        }

        return names;
    }

    /// <summary>Reads a file the browser may have open, without getting in its way.</summary>
    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private IReadOnlyList<string> SafeList(Func<string[]> list)
    {
        try
        {
            return list();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Couldn't look in a browser folder: {ex.Message}");
            return [];
        }
    }

    private static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var clean = new string(name.Select(c => invalid.Contains(c) || char.IsControl(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
        return clean.Length == 0 ? "profile" : clean.Length > 40 ? clean[..40].Trim() : clean;
    }

    public const string Guide =
        "These files hold the bookmarks from your old PC's web browsers. There's one file for each browser.\r\n\r\n" +
        "Before you bring them in: if you sign in to your browser on the new PC with the same account as before " +
        "(a Microsoft account in Edge, a Google account in Chrome, or a Mozilla account in Firefox), your bookmarks " +
        "may come back by themselves. Have a look first, so you don't end up with two of everything.\r\n\r\n" +
        "To bring a file in:\r\n" +
        "1. Open the web browser you want them in.\r\n" +
        "2. Press Ctrl, Shift and O together. This opens your favorites or bookmarks.\r\n" +
        "3. Look for Import. In Edge it's under the three dots at the top. In Chrome it's under the three dots at the top right. " +
        "In Firefox it's under Import and Backup.\r\n" +
        "4. Choose the option for a bookmarks HTML file, then pick the file from this folder.\r\n\r\n" +
        "You can bring a file from one browser into another. For example, Chrome bookmarks can go into Edge.\r\n" +
        "You can also double-click any of these files to open it as a page of links.\r\n";
}

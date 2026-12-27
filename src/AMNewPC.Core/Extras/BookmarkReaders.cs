using System.Text.Json;

namespace AMNewPC.Core.Extras;

/// <summary>Reads the bookmarks files that Edge, Chrome and Firefox keep. Only reads.</summary>
public static class BookmarkReaders
{
    // Chrome and Edge count time in microseconds since 1 January 1601.
    private const long MicrosecondsFrom1601To1970 = 11_644_473_600_000_000;

    /// <summary>Reads an Edge or Chrome "Bookmarks" file.</summary>
    /// <param name="toolbarName">What the browser calls the bar under the address box, such as "Favorites bar".</param>
    /// <exception cref="JsonException">The file is damaged.</exception>
    public static IReadOnlyList<Bookmark> ReadChromium(string json, string toolbarName, string otherName)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("roots", out var roots) || roots.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        var result = new List<Bookmark>();
        foreach (var (key, title, isToolbar) in new[] { ("bookmark_bar", toolbarName, true), ("other", otherName, false), ("synced", "Mobile bookmarks", false) })
        {
            if (roots.TryGetProperty(key, out var root) && ChromiumChildren(root) is { Count: > 0 } children)
            {
                result.Add(Bookmark.Folder(title, children, isToolbar: isToolbar));
            }
        }

        return result;
    }

    private static List<Bookmark> ChromiumChildren(JsonElement folder)
    {
        var list = new List<Bookmark>();
        if (!folder.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var child in children.EnumerateArray())
        {
            var type = Text(child, "type");
            var name = Text(child, "name") ?? "";
            var added = ChromiumTime(Text(child, "date_added"));
            if (type == "url" && Text(child, "url") is { } url && Bookmark.IsWebAddress(url))
            {
                list.Add(Bookmark.Link(name.Length > 0 ? name : url, url, added));
            }
            else if (type == "folder")
            {
                list.Add(Bookmark.Folder(name, ChromiumChildren(child), added));
            }
        }

        return list;
    }

    private static long? ChromiumTime(string? value) =>
        long.TryParse(value, out var microseconds) && microseconds > MicrosecondsFrom1601To1970
            ? (microseconds - MicrosecondsFrom1601To1970) / 1_000_000
            : null;

    /// <summary>Reads one of Firefox's bookmark backups, already unpacked from .jsonlz4.</summary>
    /// <exception cref="JsonException">The file is damaged.</exception>
    public static IReadOnlyList<Bookmark> ReadFirefox(string json)
    {
        using var document = JsonDocument.Parse(json);
        var result = new List<Bookmark>();
        if (!document.RootElement.TryGetProperty("children", out var roots) || roots.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var root in roots.EnumerateArray())
        {
            var (title, isToolbar) = Text(root, "guid") switch
            {
                "toolbar_____" => ("Bookmarks toolbar", true),
                "menu________" => ("Bookmarks menu", false),
                "unfiled_____" => ("Other bookmarks", false),
                "mobile______" => ("Mobile bookmarks", false),
                _ => (Text(root, "title") ?? "Bookmarks", false),
            };

            if (FirefoxChildren(root) is { Count: > 0 } children)
            {
                result.Add(Bookmark.Folder(title, children, isToolbar: isToolbar));
            }
        }

        return result;
    }

    private static List<Bookmark> FirefoxChildren(JsonElement folder)
    {
        var list = new List<Bookmark>();
        if (!folder.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var child in children.EnumerateArray())
        {
            var title = Text(child, "title") ?? "";
            long? added = child.TryGetProperty("dateAdded", out var d) && d.TryGetInt64(out var micro) ? micro / 1_000_000 : null;
            switch (Text(child, "type"))
            {
                case "text/x-moz-place" when Text(child, "uri") is { } uri && Bookmark.IsWebAddress(uri):
                    list.Add(Bookmark.Link(title.Length > 0 ? title : uri, uri, added));
                    break;
                case "text/x-moz-place-container":
                    list.Add(Bookmark.Folder(title, FirefoxChildren(child), added));
                    break;
            }
        }

        return list;
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

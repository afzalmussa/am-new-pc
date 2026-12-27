using System.Net;
using System.Text;

namespace AMNewPC.Core.Extras;

/// <summary>
/// Writes bookmarks in the "bookmarks HTML file" layout that Edge, Chrome, Firefox and Safari can all
/// bring in. It's a plain list of links with no scripts, so it can also be opened and clicked.
/// </summary>
public static class BookmarksPage
{
    public static string Build(IReadOnlyList<Bookmark> bookmarks)
    {
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE NETSCAPE-Bookmark-file-1>"); // wording-check: ignore
        html.AppendLine("<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">");
        html.AppendLine("<TITLE>Bookmarks</TITLE>");
        html.AppendLine("<H1>Bookmarks</H1>");
        html.AppendLine("<DL><p>");
        foreach (var bookmark in bookmarks)
        {
            Write(html, bookmark, 1);
        }

        html.AppendLine("</DL><p>");
        return html.ToString();
    }

    private static void Write(StringBuilder html, Bookmark bookmark, int depth)
    {
        var indent = new string(' ', depth * 4);
        var added = bookmark.AddedUnixSeconds is { } seconds ? $" ADD_DATE=\"{seconds}\"" : "";
        var title = WebUtility.HtmlEncode(bookmark.Title);
        if (!bookmark.IsFolder)
        {
            html.AppendLine($"{indent}<DT><A HREF=\"{WebUtility.HtmlEncode(bookmark.Url)}\"{added}>{title}</A>");
            return;
        }

        var toolbar = bookmark.IsToolbar ? " PERSONAL_TOOLBAR_FOLDER=\"true\"" : "";
        html.AppendLine($"{indent}<DT><H3{added}{toolbar}>{title}</H3>");
        html.AppendLine($"{indent}<DL><p>");
        foreach (var child in bookmark.Children)
        {
            Write(html, child, depth + 1);
        }

        html.AppendLine($"{indent}</DL><p>");
    }
}

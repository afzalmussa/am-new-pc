namespace AMNewPC.Core.Extras;

/// <summary>A bookmark, or a folder of them when <see cref="Url"/> is null.</summary>
/// <param name="AddedUnixSeconds">When it was saved, if the browser recorded it.</param>
/// <param name="IsToolbar">True for the bar under the address box, so browsers put it back there.</param>
public sealed record Bookmark(string Title, string? Url, IReadOnlyList<Bookmark> Children, long? AddedUnixSeconds, bool IsToolbar = false)
{
    public bool IsFolder => Url is null;

    public int CountLinks() => IsFolder ? Children.Sum(c => c.CountLinks()) : 1;

    public static Bookmark Link(string title, string url, long? added = null) => new(title, url, [], added);

    public static Bookmark Folder(string title, IReadOnlyList<Bookmark> children, long? added = null, bool isToolbar = false) =>
        new(title, null, children, added, isToolbar);

    /// <summary>Web addresses only. Browser settings pages and bits of script are left out.</summary>
    public static bool IsWebAddress(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "ftp";
}

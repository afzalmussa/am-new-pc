using System.Text.Json;
using System.Text.RegularExpressions;
using AMNewPC.Core.Programs;

namespace AMNewPC.Core.Apps;

/// <summary>An app on the Pick your apps list.</summary>
/// <param name="Id">Its id in winget, Windows' own installer, such as "VideoLAN.VLC".</param>
/// <param name="Matches">Patterns for its name in a programs list, used to tell if it's installed.</param>
public sealed record CatalogueApp(string Id, string Name, string Description, string Category, IReadOnlyList<string> Matches)
{
    /// <summary>True if one of the programs looks like this app.</summary>
    public bool IsIn(IEnumerable<InstalledProgram> programs) =>
        programs.Any(p => Matches.Any(m => Regex.IsMatch(p.Name, m, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200))));
}

/// <summary>The apps offered on the Pick your apps screen, from data/apps.json.</summary>
public sealed record AppCatalogue(IReadOnlyList<CatalogueApp> Apps)
{
    /// <summary>The list built into the app.</summary>
    public static AppCatalogue BuiltIn()
    {
        using var stream = typeof(AppCatalogue).Assembly.GetManifestResourceStream("AMNewPC.apps.json")
            ?? throw new InvalidOperationException("The app list isn't built into the app.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <exception cref="JsonException">The list is damaged.</exception>
    public static AppCatalogue Parse(string json)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var apps = new List<CatalogueApp>();
        foreach (var category in document.RootElement.GetProperty("categories").EnumerateArray())
        {
            var categoryName = category.GetProperty("name").GetString()!;
            foreach (var app in category.GetProperty("apps").EnumerateArray())
            {
                apps.Add(new CatalogueApp(
                    app.GetProperty("id").GetString()!,
                    app.GetProperty("name").GetString()!,
                    app.GetProperty("description").GetString()!,
                    categoryName,
                    app.TryGetProperty("matches", out var matches) ? matches.EnumerateArray().Select(m => m.GetString()!).ToList() : []));
            }
        }

        return new AppCatalogue(apps);
    }
}

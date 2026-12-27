namespace AMNewPC.Core.Extras;

/// <summary>Where Windows keeps the extra things AM New PC gathers. Any of them can be missing.</summary>
/// <param name="SavedGames">The Saved Games folder, such as "C:\Users\Sam\Saved Games".</param>
/// <param name="LocalAppData">%LocalAppData%, where Edge, Chrome and Outlook keep their files.</param>
/// <param name="RoamingAppData">%AppData%, where Firefox and the copy of the wallpaper are kept.</param>
/// <param name="WallpaperSetting">The wallpaper file Windows has been told to use. Empty for a plain colour or a slideshow.</param>
/// <param name="WindowsFolder">Such as "C:\Windows". Wallpapers from in here come with Windows, so aren't copied.</param>
public sealed record ExtraLocations(
    string? SavedGames,
    string? LocalAppData,
    string? RoamingAppData,
    string? WallpaperSetting,
    string? WindowsFolder);

/// <summary>Finds <see cref="ExtraLocations"/> on this PC.</summary>
public interface IExtraLocations
{
    ExtraLocations Get();
}

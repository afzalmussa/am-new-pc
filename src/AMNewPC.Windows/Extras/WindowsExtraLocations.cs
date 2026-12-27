using AMNewPC.Core.Extras;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Platform;
using AMNewPC.Windows.Platform;

namespace AMNewPC.Windows.Extras;

/// <summary>Finds where this PC keeps game saves, browser and Outlook files, and the wallpaper. Only reads.</summary>
public sealed class WindowsExtraLocations(IRegistryReader registry, IAppLog log) : IExtraLocations
{
    public ExtraLocations Get()
    {
        var locations = new ExtraLocations(
            SavedGames: KnownFolders.Path(KnownFolders.SavedGames),
            LocalAppData: Existing(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
            RoamingAppData: Existing(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)),
            WallpaperSetting: registry.GetString(RegistryRoot.CurrentUser, @"Control Panel\Desktop", "Wallpaper"),
            WindowsFolder: Existing(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));
        log.Info($"Extras: saved games = {locations.SavedGames}, wallpaper = {locations.WallpaperSetting}.");
        return locations;
    }

    private static string? Existing(string path) => string.IsNullOrWhiteSpace(path) ? null : path;
}

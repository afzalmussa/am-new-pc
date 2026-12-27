namespace AMNewPC.Core.Configuration;

/// <summary>
/// Where the app keeps its own files: %LocalAppData%\AMSoftware\NewPC on Windows. It's the signed-in
/// person's own folder, because the app never runs as administrator.
/// </summary>
public static class AppPaths
{
    public static string DataRoot { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AMSoftware", "NewPC");

    public static string Logs => Path.Combine(DataRoot, "logs");

    /// <summary>The Pro licence for this PC, protected so it only works for this Windows account.</summary>
    public static string Licence => Path.Combine(DataRoot, "licence.dat");

    /// <summary>Where files from the old PC arrive over the home network, as a backup ready to unpack.</summary>
    public static string Received => Path.Combine(DataRoot, "Received from old PC");
}

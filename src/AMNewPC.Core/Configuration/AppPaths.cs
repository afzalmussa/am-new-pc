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
}

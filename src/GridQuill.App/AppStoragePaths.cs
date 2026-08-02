namespace GridQuill.App;

internal static class AppStoragePaths
{
    private const string AppName = "GridQuill";
    private const string PortableMarkerFileName = "portable.mode";

    public static string GetAppStorageRoot()
    {
        var baseDirectory = AppContext.BaseDirectory;

        if (File.Exists(Path.Combine(baseDirectory, PortableMarkerFileName)))
        {
            return Path.Combine(baseDirectory, "data");
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(appData))
        {
            return Path.Combine(appData, AppName);
        }

        return Path.Combine(baseDirectory, "data");
    }
}

namespace SLTDownloader;

internal static class DownloadFolder
{
    private static string SettingsFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SLTDownloader", "destination.txt");

    public static string Load()
    {
        if (File.Exists(SettingsFile))
        {
            var path = File.ReadAllText(SettingsFile);
            if (Path.IsPathFullyQualified(path)) return path;
        }
        return DownloadEngine.DefaultOutputDirectory;
    }

    public static void Store(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        File.WriteAllText(SettingsFile, path);
    }
}

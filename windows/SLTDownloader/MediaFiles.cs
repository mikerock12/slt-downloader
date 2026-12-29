namespace SLTDownloader;

internal static class MediaFiles
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".webm", ".mov", ".m4a", ".mp3", ".opus", ".ogg", ".wav", ".aac", ".flac",
        ".jpg", ".jpeg", ".png", ".webp"
    };

    public static bool IsMedia(string path) =>
        Extensions.Contains(Path.GetExtension(path));

    public static string? PickDownloaded(string directory, ISet<string> before, DateTime startedUtc)
    {
        if (!Directory.Exists(directory))
            return null;

        var files = Directory.GetFiles(directory)
            .Select(path => new FileInfo(path))
            .Where(file => file.Exists && IsMedia(file.FullName))
            .ToList();

        var created = files
            .Where(file => !before.Contains(file.FullName))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .FirstOrDefault();
        if (created is not null)
            return created.FullName;

        return files
            .Where(file => file.LastWriteTimeUtc >= startedUtc.AddSeconds(-2))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .FirstOrDefault()
            ?.FullName;
    }
}

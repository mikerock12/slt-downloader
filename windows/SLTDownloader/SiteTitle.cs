using System.Text.RegularExpressions;

namespace SLTDownloader;

internal static class SiteTitle
{
    private static readonly Regex Reserved = new(
        @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *(?:\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // O extrator html5 enumera os vídeos da página inclusive quando há apenas um.
    public static string Original(string title, string extractor, string id)
    {
        if (extractor == "html5")
        {
            var index = Regex.Match(id, @"-([0-9]+)$");
            var suffix = $" ({index.Groups[1].Value})";
            if (index.Success && title.EndsWith(suffix, StringComparison.Ordinal))
                return title[..^suffix.Length];
        }
        return title;
    }

    public static string FileName(string title, string format, int copy = 1)
    {
        const string forbidden = "\\/:*?\"<>|";
        const string alternatives = "＼／：＊？＂＜＞｜";
        var name = new string(title.Select(c =>
        {
            var index = forbidden.IndexOf(c);
            return index >= 0 ? alternatives[index] : c < ' ' ? ' ' : c;
        }).ToArray());
        if (Reserved.IsMatch(name)) name = "－" + name;
        var suffix = (copy == 1 ? "" : $" ({copy})") + "." + format;
        var limit = 255 - suffix.Length;
        if (name.Length > limit)
            name = name[..(char.IsHighSurrogate(name[limit - 1]) ? limit - 1 : limit)];
        return (string.IsNullOrWhiteSpace(name) ? "Sem título" : name) + suffix;
    }

    public static string Save(string file, string directory, string title, string format)
    {
        for (int copy = 1; ; copy++)
        {
            var path = Path.Combine(directory, FileName(title, format, copy));
            if (File.Exists(path) || Directory.Exists(path)) continue;
            try
            {
                File.Move(file, path);
                return path;
            }
            catch (IOException) when (File.Exists(path)) { /* Criado em paralelo. */ }
        }
    }
}

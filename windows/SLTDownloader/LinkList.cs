namespace SLTDownloader;

internal static class LinkList
{
    public static (List<string> Links, int Invalid) Parse(IEnumerable<string> lines)
    {
        var links = new List<string>();
        int invalid = 0;
        foreach (var raw in lines)
        {
            var line = raw.TrimStart('\uFEFF').Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            foreach (var part in line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.StartsWith('#')) break;
                if (UrlGuard.TryNormalize(part, out var link, out _)) links.Add(link);
                else invalid++;
            }
        }
        return (links, invalid);
    }
}

using System.Text.Json;
using System.Text.RegularExpressions;

namespace SLTDownloader;

internal sealed record DownloadTarget(
    string Url,
    int? PlaylistIndex = null,
    string? DisplayLabel = null,
    string? DirectMediaUrl = null,
    string? SuggestedTitle = null)
{
    public string QueueText => DisplayLabel is { Length: > 0 } label ? label : Url;
}

internal sealed record CarouselEntry(
    int PlaylistIndex,
    string Id,
    string Title,
    string? ThumbnailUrl,
    int? Width,
    int? Height,
    int? DurationSeconds,
    int TotalSlides,
    bool IsImage = false,
    string? DirectMediaUrl = null,
    string? KindBadge = null)
{
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(KindBadge))
                parts.Add(KindBadge);
            parts.Add(TotalSlides > 1 ? $"Item {PlaylistIndex} de {TotalSlides}" : $"Item {PlaylistIndex}");
            if (Width is > 0 && Height is > 0)
                parts.Add($"{Width}×{Height}");
            if (DurationSeconds is > 0)
            {
                var ts = TimeSpan.FromSeconds(DurationSeconds.Value);
                parts.Add(ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"m\:ss"));
            }
            return string.Join(" · ", parts);
        }
    }
}

internal sealed record CarouselInspection(
    bool IsMultiItem,
    string? CollectionTitle,
    int TotalEntries,
    int SkippedNonVideoCount,
    IReadOnlyList<CarouselEntry> Entries,
    string? CanonicalUrl = null,
    bool IsImageCollection = false);

internal static class MediaCarousel
{
    private static readonly Regex SocialMultiMediaPattern = new(
        @"^https?://(?:www\.|m\.|mobile\.)?(?:" +
        @"instagram\.com/(?:p|reel|reels|stories|highlights|share)/|" +
        @"instagr\.am/|" +
        @"ig\.me/|" +
        @"threads\.(?:net|com)/|" +
        @"(?:x|twitter)\.com/[^/?#]+/status/|" +
        @"t\.co/|" +
        @"(?:web\.)?facebook\.com/(?:stories|posts|share|reel|watch|photo|story\.php|permalink\.php)|" +
        @"fb\.watch/|" +
        @"snapchat\.com/(?:stories|spotlight|add)/|" +
        @"bsky\.app/profile/[^/?#]+/post/|" +
        @"tiktok\.com/(?:@[^/?#]+/(?:photo|video)/|t/)|" +
        @"(?:vm|vt)\.tiktok\.com/|" +
        @"reddit\.com/r/[^/?#]+/comments/" +
        @")",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool MayContainMultipleVideos(string url) =>
        !string.IsNullOrWhiteSpace(url) && SocialMultiMediaPattern.IsMatch(url.Trim());

    public static CarouselInspection ParseDumpJson(string output)
    {
        var jsonLine = output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(line => line.StartsWith('{') && line.EndsWith('}'));

        if (string.IsNullOrWhiteSpace(jsonLine))
            return new(false, null, 0, 0, []);

        using var doc = JsonDocument.Parse(jsonLine);
        var root = doc.RootElement;
        var canonical = GetString(root, "webpage_url");
        var type = GetString(root, "_type");
        if (!string.Equals(type, "playlist", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(type, "multi_video", StringComparison.OrdinalIgnoreCase))
        {
            return new(false, GetString(root, "title"), 1, 0, [], canonical);
        }

        if (!root.TryGetProperty("entries", out var entriesEl) || entriesEl.ValueKind != JsonValueKind.Array)
            return new(false, GetString(root, "title"), 0, 0, [], canonical);

        var total = entriesEl.GetArrayLength();
        var entries = new List<CarouselEntry>();
        var skipped = 0;
        var collectionTitle = GetString(root, "title");

        for (var i = 0; i < total; i++)
        {
            var item = entriesEl[i];
            if (item.ValueKind != JsonValueKind.Object)
            {
                skipped++;
                continue;
            }

            if (!HasDownloadableMedia(item))
            {
                skipped++;
                continue;
            }

            var playlistIndex = GetInt(item, "playlist_index") ?? (i + 1);
            var id = GetString(item, "id") ?? playlistIndex.ToString();
            var title = GetString(item, "title") ?? collectionTitle ?? $"Vídeo {playlistIndex}";
            var thumbnail = PickThumbnail(item);
            var width = GetInt(item, "width");
            var height = GetInt(item, "height");
            var duration = GetDurationSeconds(item);

            entries.Add(new CarouselEntry(
                playlistIndex,
                id,
                title,
                thumbnail,
                width,
                height,
                duration,
                total));
        }

        return new(true, collectionTitle, total, skipped, entries, canonical);
    }

    public static IReadOnlyList<CarouselEntry> ExtractThumbnailsFromDumpJson(string output)
    {
        var jsonLine = output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(line => line.StartsWith('{') && line.EndsWith('}'));
        if (string.IsNullOrWhiteSpace(jsonLine))
            return [];

        using var doc = JsonDocument.Parse(jsonLine);
        var root = doc.RootElement;
        var results = new List<CarouselEntry>();
        var rootTitle = GetString(root, "title") ?? "Imagem";

        if (root.TryGetProperty("entries", out var entriesEl) && entriesEl.ValueKind == JsonValueKind.Array)
        {
            var total = entriesEl.GetArrayLength();
            for (var i = 0; i < total; i++)
            {
                var item = entriesEl[i];
                if (item.ValueKind != JsonValueKind.Object) continue;
                var thumb = PickThumbnail(item);
                if (string.IsNullOrWhiteSpace(thumb)) continue;
                var idx = GetInt(item, "playlist_index") ?? (i + 1);
                var id = GetString(item, "id") ?? idx.ToString();
                var title = GetString(item, "title") ?? rootTitle;
                results.Add(new CarouselEntry(idx, id, title, thumb, GetInt(item, "width"), GetInt(item, "height"), null, total,
                    IsImage: true, DirectMediaUrl: thumb, KindBadge: "Capa"));
            }
            if (results.Count > 0) return results;
        }

        var singleThumb = PickThumbnail(root);
        if (!string.IsNullOrWhiteSpace(singleThumb))
        {
            results.Add(new CarouselEntry(
                1,
                GetString(root, "id") ?? "1",
                rootTitle,
                singleThumb,
                GetInt(root, "width"),
                GetInt(root, "height"),
                null,
                1,
                IsImage: true,
                DirectMediaUrl: singleThumb,
                KindBadge: "Imagem"));
        }
        return results;
    }

    private static bool HasDownloadableMedia(JsonElement item)
    {
        if (item.TryGetProperty("formats", out var formats) &&
            formats.ValueKind == JsonValueKind.Array &&
            formats.GetArrayLength() > 0)
        {
            return true;
        }
        return !string.IsNullOrWhiteSpace(GetString(item, "url"));
    }

    private static string? PickThumbnail(JsonElement item)
    {
        var direct = GetString(item, "thumbnail");
        if (!string.IsNullOrWhiteSpace(direct))
            return direct;

        if (!item.TryGetProperty("thumbnails", out var thumbs) || thumbs.ValueKind != JsonValueKind.Array)
            return null;

        string? best = null;
        for (var i = thumbs.GetArrayLength() - 1; i >= 0; i--)
        {
            var url = GetString(thumbs[i], "url");
            if (!string.IsNullOrWhiteSpace(url))
            {
                best = url;
                break;
            }
        }
        return best;
    }

    private static string? GetString(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var prop))
            return null;
        return prop.ValueKind == JsonValueKind.String ? prop.GetString()?.Trim() : null;
    }

    private static int? GetInt(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var prop))
            return null;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var val))
            return val;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out var dbl))
            return (int)Math.Round(dbl);
        return null;
    }

    private static int? GetDurationSeconds(JsonElement element)
    {
        var raw = GetInt(element, "duration");
        return raw is > 0 ? raw : null;
    }
}

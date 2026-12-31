using System.Text.Json;
using System.Text.RegularExpressions;

namespace SLTDownloader;

internal sealed record GalleryDlResult(
    IReadOnlyList<CarouselEntry> Entries,
    string? ErrorType,
    string? ErrorMessage,
    bool RequiresAuth);

internal static class GalleryDlParser
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "jpg", "jpeg", "png", "webp", "gif", "bmp", "avif", "heic", "heif"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp4", "mkv", "webm", "mov", "m4v", "ts", "m3u8", "flv", "avi"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp3", "m4a", "ogg", "opus", "flac", "wav", "aac"
    };

    public static GalleryDlResult ParseDumpJson(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return new([], null, null, false);

        var start = output.IndexOf('[');
        var end = output.LastIndexOf(']');
        if (start < 0 || end <= start)
            return new([], null, null, false);

        var jsonSlice = output[start..(end + 1)];
        try
        {
            using var doc = JsonDocument.Parse(jsonSlice);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return new([], null, null, false);

            var entries = new List<CarouselEntry>();
            var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? fallbackTitle = null;
            string? errorType = null;
            string? errorMessage = null;
            var requiresAuth = false;

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 2)
                    continue;
                if (item[0].ValueKind != JsonValueKind.Number || !item[0].TryGetInt32(out var code))
                    continue;

                if (code == -1 && item[1].ValueKind == JsonValueKind.Object)
                {
                    var errObj = item[1];
                    errorType = GetStr(errObj, "error");
                    errorMessage = GetStr(errObj, "message");
                    if (LooksLikeAuthError(errorType, errorMessage))
                        requiresAuth = true;
                    continue;
                }

                if (code == 2 && item[1].ValueKind == JsonValueKind.Object)
                {
                    fallbackTitle ??= ExtractTitle(item[1]);
                    continue;
                }

                if (code == 3 && item.GetArrayLength() >= 3 && item[1].ValueKind == JsonValueKind.String)
                {
                    var rawUrl = item[1].GetString()?.Trim();
                    if (string.IsNullOrWhiteSpace(rawUrl))
                        continue;

                    var isYtdlWrapped = rawUrl.StartsWith("ytdl:", StringComparison.OrdinalIgnoreCase);
                    var mediaUrl = isYtdlWrapped ? rawUrl["ytdl:".Length..].Trim() : rawUrl;
                    if (!mediaUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                        !mediaUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!seenUrls.Add(mediaUrl))
                        continue;

                    var meta = item[2].ValueKind == JsonValueKind.Object ? item[2] : default;
                    var ext = (GetStr(meta, "extension") ?? GuessExtensionFromUrl(mediaUrl) ?? "").ToLowerInvariant();
                    var isImage = !isYtdlWrapped && ImageExtensions.Contains(ext);
                    var isVideo = isYtdlWrapped || VideoExtensions.Contains(ext) || AudioExtensions.Contains(ext);
                    if (!isImage && !isVideo)
                    {
                        var typeHint = GetStr(meta, "type") ?? GetStr(meta, "typename") ?? "";
                        isImage = !typeHint.Contains("video", StringComparison.OrdinalIgnoreCase);
                    }

                    var title = ExtractTitle(meta) ?? fallbackTitle ?? "Mídia";
                    var id = GetStr(meta, "media_id")
                        ?? GetStr(meta, "post_id")
                        ?? GetStr(meta, "id")
                        ?? GetStr(meta, "filename")
                        ?? (entries.Count + 1).ToString();
                    var width = GetInt(meta, "width");
                    var height = GetInt(meta, "height");
                    var duration = GetInt(meta, "duration");
                    var thumb = isImage
                        ? mediaUrl
                        : GetStr(meta, "display_url")
                            ?? GetStr(meta, "thumbnail")
                            ?? GetStr(meta, "preview_url");

                    entries.Add(new CarouselEntry(
                        PlaylistIndex: entries.Count + 1,
                        Id: id,
                        Title: title,
                        ThumbnailUrl: thumb,
                        Width: width,
                        Height: height,
                        DurationSeconds: duration is > 0 ? duration : null,
                        TotalSlides: 0,
                        IsImage: isImage,
                        DirectMediaUrl: mediaUrl,
                        KindBadge: isImage ? "Foto" : "Vídeo"));
                }
            }

            var finalized = entries
                .Select(e => e with { TotalSlides = entries.Count })
                .ToList();
            return new GalleryDlResult(finalized, errorType, errorMessage, requiresAuth);
        }
        catch
        {
            return new([], null, null, false);
        }
    }

    public static IReadOnlyList<CarouselEntry> FilterByMode(GalleryDlResult result, DownloadMode mode)
    {
        if (result.Entries.Count == 0)
            return [];
        if (mode == DownloadMode.Image)
        {
            var images = result.Entries.Where(e => e.IsImage).ToList();
            if (images.Count > 0)
                return Reindex(images);
            // If post only has videos, offer their thumbnails if available
            var thumbs = result.Entries
                .Where(e => !string.IsNullOrWhiteSpace(e.ThumbnailUrl))
                .Select(e => e with { IsImage = true, DirectMediaUrl = e.ThumbnailUrl, KindBadge = "Capa do vídeo" })
                .ToList();
            return Reindex(thumbs);
        }

        var videos = result.Entries.Where(e => !e.IsImage).ToList();
        return Reindex(videos);
    }

    private static IReadOnlyList<CarouselEntry> Reindex(List<CarouselEntry> items)
    {
        var total = items.Count;
        var list = new List<CarouselEntry>(total);
        for (var i = 0; i < total; i++)
            list.Add(items[i] with { PlaylistIndex = i + 1, TotalSlides = total });
        return list;
    }

    private static bool LooksLikeAuthError(string? errorType, string? message)
    {
        var combined = $"{errorType} {message}";
        return combined.Contains("AuthenticationError", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("AuthorizationError", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("401", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("403", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("login", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("logged in", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("private", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("cookies", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractTitle(JsonElement meta)
    {
        if (meta.ValueKind != JsonValueKind.Object)
            return null;
        var candidates = new[]
        {
            GetStr(meta, "title"),
            GetStr(meta, "description"),
            GetStr(meta, "caption"),
            GetStr(meta, "content"),
            GetStr(meta, "fullname"),
            GetStr(meta, "username"),
            GetStr(meta, "filename")
        };
        foreach (var raw in candidates)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            var singleLine = Regex.Replace(raw, @"\s+", " ").Trim();
            if (singleLine.Length > 0)
                return singleLine.Length > 90 ? singleLine[..90].Trim() : singleLine;
        }
        return null;
    }

    private static string? GuessExtensionFromUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return null;
        var ext = Path.GetExtension(uri.AbsolutePath).TrimStart('.');
        return string.IsNullOrWhiteSpace(ext) ? null : ext;
    }

    private static string? GetStr(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var p))
            return null;
        return p.ValueKind switch
        {
            JsonValueKind.String => p.GetString()?.Trim(),
            JsonValueKind.Number => p.GetRawText(),
            _ => null
        };
    }

    private static int? GetInt(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var p))
            return null;
        if (p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var i))
            return i;
        if (p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out var d))
            return (int)Math.Round(d);
        return null;
    }
}

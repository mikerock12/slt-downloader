using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SLTDownloader;

internal static class ImageExtractor
{
    private static readonly Regex DirectImageExt = new(
        @"\.(?:jpe?g|png|webp|gif|bmp|avif)(?:[?#].*)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex InstagramPostPattern = new(
        @"^https?://(?:www\.|m\.)?instagram\.com/(?:p|reel|reels|tv)/([A-Za-z0-9_-]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TwitterStatusPattern = new(
        @"^https?://(?:www\.|mobile\.)?(?:x|twitter)\.com/([^/?#]+)/status/(\d+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex BlueskyPostPattern = new(
        @"^https?://(?:www\.)?bsky\.app/profile/([^/?#]+)/post/([A-Za-z0-9]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex RedditPostPattern = new(
        @"^https?://(?:www\.|old\.|m\.)?reddit\.com/r/[^/?#]+/comments/[A-Za-z0-9]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HttpClient Http = CreateClient();

    public static async Task<CarouselInspection> ExtractAsync(
        string url,
        Func<string, CancellationToken, Task<string>>? ytDlpDumpFallback,
        CancellationToken cancellationToken,
        HttpClient? client = null,
        Func<string, CancellationToken, Task<string>>? galleryDlDumpFallback = null,
        CookieStore? cookies = null)
    {
        var http = client ?? Http;
        var resolved = await UrlResolver.ResolveAsync(url, cancellationToken, client, cookies).ConfigureAwait(false);

        if (DirectImageExt.IsMatch(resolved))
        {
            var title = Path.GetFileNameWithoutExtension(new Uri(resolved).AbsolutePath);
            if (string.IsNullOrWhiteSpace(title)) title = "Imagem";
            return SingleOrMulti([
                new CarouselEntry(1, "1", title, resolved, null, null, null, 1, IsImage: true, DirectMediaUrl: resolved, KindBadge: "Imagem")
            ], title, resolved);
        }

        var ig = InstagramPostPattern.Match(resolved);
        if (ig.Success)
        {
            var code = ig.Groups[1].Value;
            var entries = await TryExtractInstagramAsync(code, http, cookies, cancellationToken).ConfigureAwait(false);
            if (entries.Count > 0)
                return SingleOrMulti(entries, entries[0].Title, resolved);
        }

        var tw = TwitterStatusPattern.Match(resolved);
        if (tw.Success)
        {
            var entries = await TryExtractTwitterAsync(tw.Groups[1].Value, tw.Groups[2].Value, http, cancellationToken).ConfigureAwait(false);
            if (entries.Count > 0)
                return SingleOrMulti(entries, entries[0].Title, resolved);
        }

        var bsky = BlueskyPostPattern.Match(resolved);
        if (bsky.Success)
        {
            var entries = await TryExtractBlueskyAsync(bsky.Groups[1].Value, bsky.Groups[2].Value, http, cancellationToken).ConfigureAwait(false);
            if (entries.Count > 0)
                return SingleOrMulti(entries, entries[0].Title, resolved);
        }

        if (RedditPostPattern.IsMatch(resolved))
        {
            var entries = await TryExtractRedditAsync(resolved, http, cancellationToken).ConfigureAwait(false);
            if (entries.Count > 0)
                return SingleOrMulti(entries, entries[0].Title, resolved);
        }

        if (UrlResolver.IsGoogleSearchUrl(resolved))
        {
            var googleEntries = ParseGoogleShareSearchUrl(resolved);
            if (googleEntries.Count > 0)
                return SingleOrMulti(googleEntries, googleEntries[0].Title, resolved);
            return new(true, null, 0, 0, [], resolved, IsImageCollection: true);
        }

        // Check gallery-dl (supports 300+ sites, private posts, stories, highlights, Facebook photos, Instagram carousels)
        var galleryDlAuthRequired = false;
        if (galleryDlDumpFallback is not null)
        {
            try
            {
                var gdlJson = await galleryDlDumpFallback(resolved, cancellationToken).ConfigureAwait(false);
                var gdlResult = GalleryDlParser.ParseDumpJson(gdlJson);
                galleryDlAuthRequired = gdlResult.RequiresAuth;
                var gdlImages = GalleryDlParser.FilterByMode(gdlResult, DownloadMode.Image);
                if (gdlImages.Count > 0)
                    return SingleOrMulti(gdlImages, gdlImages[0].Title, resolved);
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        // Check direct Content-Type: image/* or OpenGraph image from HTML (with user cookies if configured)
        var htmlResult = await TryExtractFromHttpAsync(resolved, http, cookies, cancellationToken).ConfigureAwait(false);
        if (htmlResult.Count > 0)
            return SingleOrMulti(htmlResult, htmlResult[0].Title, resolved);

        // Fallback to yt-dlp thumbnails (works for YouTube, Threads, TikTok, Facebook, etc.)
        if (ytDlpDumpFallback is not null)
        {
            try
            {
                var dump = await ytDlpDumpFallback(resolved, cancellationToken).ConfigureAwait(false);
                var thumbs = MediaCarousel.ExtractThumbnailsFromDumpJson(dump);
                if (thumbs.Count > 0)
                    return SingleOrMulti(thumbs, thumbs[0].Title, resolved);
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        if (galleryDlAuthRequired)
        {
            throw new InvalidOperationException(
                "Este post, story ou perfil exige login na rede social. Clique em Contas para conectar sua conta e tente novamente.");
        }

        return new(true, null, 0, 0, [], resolved, IsImageCollection: true);
    }

    internal static IReadOnlyList<CarouselEntry> ParseInstagramEmbedHtml(string htmlBody, string shortcode)
    {
        var match = Regex.Match(htmlBody, @"""contextJSON""\s*:\s*""((?:\\.|[^""\\])*)""");
        if (match.Success)
        {
            try
            {
                var unescaped = JsonSerializer.Deserialize<string>("\"" + match.Groups[1].Value + "\"");
                if (!string.IsNullOrWhiteSpace(unescaped))
                {
                    using var doc = JsonDocument.Parse(unescaped);
                    if (doc.RootElement.TryGetProperty("gql_data", out var gql) &&
                        gql.TryGetProperty("shortcode_media", out var media))
                    {
                        var owner = media.TryGetProperty("owner", out var own) && own.TryGetProperty("username", out var uname)
                            ? uname.GetString()
                            : null;
                        var baseTitle = !string.IsNullOrWhiteSpace(owner) ? $"Post de {owner}" : $"Instagram {shortcode}";

                        if (media.TryGetProperty("edge_sidecar_to_children", out var sidecar) &&
                            sidecar.TryGetProperty("edges", out var edges) &&
                            edges.ValueKind == JsonValueKind.Array &&
                            edges.GetArrayLength() > 0)
                        {
                            var total = edges.GetArrayLength();
                            var list = new List<CarouselEntry>();
                            for (var i = 0; i < total; i++)
                            {
                                var node = edges[i].GetProperty("node");
                                var url = GetStr(node, "display_url");
                                if (string.IsNullOrWhiteSpace(url)) continue;
                                var isVideo = node.TryGetProperty("is_video", out var iv) && iv.ValueKind == JsonValueKind.True;
                                var (w, h) = ReadDimensions(node);
                                var id = GetStr(node, "shortcode") ?? (i + 1).ToString();
                                list.Add(new CarouselEntry(
                                    i + 1, id, baseTitle, url, w, h, null, total,
                                    IsImage: true, DirectMediaUrl: url,
                                    KindBadge: isVideo ? "Capa do vídeo" : "Foto"));
                            }
                            if (list.Count > 0) return list;
                        }

                        var singleUrl = GetStr(media, "display_url");
                        if (!string.IsNullOrWhiteSpace(singleUrl))
                        {
                            var isVideo = media.TryGetProperty("is_video", out var iv) && iv.ValueKind == JsonValueKind.True;
                            var (w, h) = ReadDimensions(media);
                            return
                            [
                                new CarouselEntry(1, shortcode, baseTitle, singleUrl, w, h, null, 1,
                                    IsImage: true, DirectMediaUrl: singleUrl,
                                    KindBadge: isVideo ? "Capa do vídeo" : "Foto")
                            ];
                        }
                    }
                }
            }
            catch { }
        }

        var imgMatch = Regex.Match(htmlBody, @"<img[^>]+class=""EmbeddedMediaImage""[^>]+src=""([^""]+)""", RegexOptions.IgnoreCase);
        if (imgMatch.Success)
        {
            var url = WebUtility.HtmlDecode(imgMatch.Groups[1].Value);
            return [new CarouselEntry(1, shortcode, $"Instagram {shortcode}", url, null, null, null, 1, IsImage: true, DirectMediaUrl: url, KindBadge: "Foto")];
        }

        return [];
    }

    internal static IReadOnlyList<CarouselEntry> ParseFxTwitterJson(string jsonBody, string tweetId)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonBody);
            if (!doc.RootElement.TryGetProperty("tweet", out var tweet)) return [];
            var author = tweet.TryGetProperty("author", out var a) ? GetStr(a, "screen_name") ?? GetStr(a, "name") : null;
            var title = !string.IsNullOrWhiteSpace(author) ? $"Post de {author}" : $"X {tweetId}";
            if (!tweet.TryGetProperty("media", out var media)) return [];

            var list = new List<CarouselEntry>();
            if (media.TryGetProperty("photos", out var photos) && photos.ValueKind == JsonValueKind.Array)
            {
                var total = photos.GetArrayLength();
                for (var i = 0; i < total; i++)
                {
                    var p = photos[i];
                    var url = GetStr(p, "url");
                    if (string.IsNullOrWhiteSpace(url)) continue;
                    list.Add(new CarouselEntry(i + 1, $"{tweetId}_{i + 1}", title, url, GetInt(p, "width"), GetInt(p, "height"), null, total,
                        IsImage: true, DirectMediaUrl: url, KindBadge: "Foto"));
                }
            }
            if (list.Count == 0 && media.TryGetProperty("videos", out var videos) && videos.ValueKind == JsonValueKind.Array)
            {
                var total = videos.GetArrayLength();
                for (var i = 0; i < total; i++)
                {
                    var v = videos[i];
                    var url = GetStr(v, "thumbnail_url");
                    if (string.IsNullOrWhiteSpace(url)) continue;
                    list.Add(new CarouselEntry(i + 1, $"{tweetId}_v{i + 1}", title, url, GetInt(v, "width"), GetInt(v, "height"), null, total,
                        IsImage: true, DirectMediaUrl: url, KindBadge: "Capa do vídeo"));
                }
            }
            return list;
        }
        catch
        {
            return [];
        }
    }

    internal static IReadOnlyList<CarouselEntry> ParseBlueskyThreadJson(string jsonBody, string rkey)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonBody);
            if (!doc.RootElement.TryGetProperty("thread", out var thread) ||
                !thread.TryGetProperty("post", out var post)) return [];
            var handle = post.TryGetProperty("author", out var a) ? GetStr(a, "handle") : null;
            var title = !string.IsNullOrWhiteSpace(handle) ? $"Post de {handle}" : $"Bluesky {rkey}";
            if (!post.TryGetProperty("embed", out var embed)) return [];

            JsonElement images = default;
            if (embed.TryGetProperty("images", out var direct) && direct.ValueKind == JsonValueKind.Array)
                images = direct;
            else if (embed.TryGetProperty("media", out var media) && media.TryGetProperty("images", out var nested) && nested.ValueKind == JsonValueKind.Array)
                images = nested;

            if (images.ValueKind != JsonValueKind.Array) return [];
            var total = images.GetArrayLength();
            var list = new List<CarouselEntry>();
            for (var i = 0; i < total; i++)
            {
                var img = images[i];
                var url = GetStr(img, "fullsize") ?? GetStr(img, "thumb");
                if (string.IsNullOrWhiteSpace(url)) continue;
                int? w = null, h = null;
                if (img.TryGetProperty("aspectRatio", out var ar))
                {
                    w = GetInt(ar, "width");
                    h = GetInt(ar, "height");
                }
                list.Add(new CarouselEntry(i + 1, $"{rkey}_{i + 1}", title, url, w, h, null, total,
                    IsImage: true, DirectMediaUrl: url, KindBadge: "Foto"));
            }
            return list;
        }
        catch
        {
            return [];
        }
    }

    internal static IReadOnlyList<CarouselEntry> ParseGoogleShareSearchUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return [];

        var imgUrl = UrlResolver.ExtractQueryParam(uri.Query, "imgurl");
        var queryTitle = UrlResolver.ExtractQueryParam(uri.Query, "q") ?? "Imagem";
        if (!string.IsNullOrWhiteSpace(imgUrl) &&
            (imgUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
             imgUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            return [new CarouselEntry(1, "1", queryTitle, imgUrl, null, null, null, 1, IsImage: true, DirectMediaUrl: imgUrl, KindBadge: "Imagem")];
        }

        var shmd = UrlResolver.ExtractQueryParam(uri.Query, "shmd");
        if (string.IsNullOrWhiteSpace(shmd))
            return [];

        try
        {
            var b64 = shmd.Replace('-', '+').Replace('_', '/');
            var pad = (4 - b64.Length % 4) % 4;
            b64 += new string('=', pad);
            using var ms = new MemoryStream(Convert.FromBase64String(b64));
            using var gz = new GZipStream(ms, CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            gz.CopyTo(outMs);
            var text = Encoding.UTF8.GetString(outMs.ToArray());

            var urlMatches = Regex.Matches(text, @"https?://[^\x00-\x1F\s""'<>]+");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var results = new List<CarouselEntry>();
            foreach (Match m in urlMatches)
            {
                var found = m.Value.TrimEnd('*', '.', ',', ';');
                if (!seen.Add(found)) continue;
                results.Add(new CarouselEntry(results.Count + 1, (results.Count + 1).ToString(), queryTitle, found, null, null, null, 0,
                    IsImage: true, DirectMediaUrl: found, KindBadge: "Imagem"));
            }
            return results.Select(e => e with { TotalSlides = results.Count }).ToList();
        }
        catch
        {
            return [];
        }
    }

    internal static IReadOnlyList<CarouselEntry> ParseOpenGraphHtml(string htmlBody, string pageUrl)
    {
        var title = ExtractMeta(htmlBody, "og:title", "twitter:title");
        if (string.IsNullOrWhiteSpace(title))
        {
            var tm = Regex.Match(htmlBody, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            title = tm.Success ? WebUtility.HtmlDecode(tm.Groups[1].Value).Trim() : "Imagem";
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var urls = new List<string>();
        foreach (var meta in new[] { "og:image:secure_url", "og:image", "twitter:image:src", "twitter:image" })
        {
            foreach (Match m in Regex.Matches(htmlBody,
                $@"<meta[^>]+(?:property|name)=[""']{Regex.Escape(meta)}[""'][^>]+content=[""']([^""']+)[""']",
                RegexOptions.IgnoreCase))
            {
                var candidate = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
                if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                    seen.Add(candidate))
                {
                    urls.Add(candidate);
                }
            }
        }

        var list = new List<CarouselEntry>();
        for (var i = 0; i < urls.Count; i++)
        {
            list.Add(new CarouselEntry(i + 1, (i + 1).ToString(), title, urls[i], null, null, null, urls.Count,
                IsImage: true, DirectMediaUrl: urls[i], KindBadge: "Imagem"));
        }
        return list;
    }

    private static async Task<IReadOnlyList<CarouselEntry>> TryExtractInstagramAsync(string shortcode, HttpClient http, CookieStore? cookies, CancellationToken ct)
    {
        try
        {
            var targetUrl = $"https://www.instagram.com/p/{shortcode}/embed/captioned/";
            using var req = new HttpRequestMessage(HttpMethod.Get, targetUrl);
            req.Headers.TryAddWithoutValidation("User-Agent", "curl/8.7.1");
            AttachCookies(req, targetUrl, cookies);
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return [];
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseInstagramEmbedHtml(body, shortcode);
        }
        catch (OperationCanceledException) { throw; }
        catch { return []; }
    }

    private static async Task<IReadOnlyList<CarouselEntry>> TryExtractTwitterAsync(string user, string id, HttpClient http, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.fxtwitter.com/{user}/status/{id}");
            req.Headers.TryAddWithoutValidation("User-Agent", "SLTDownloader/1.5.0");
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return [];
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseFxTwitterJson(body, id);
        }
        catch (OperationCanceledException) { throw; }
        catch { return []; }
    }

    private static async Task<IReadOnlyList<CarouselEntry>> TryExtractBlueskyAsync(string handle, string rkey, HttpClient http, CancellationToken ct)
    {
        try
        {
            var atUri = Uri.EscapeDataString($"at://{handle}/app.bsky.feed.post/{rkey}");
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://public.api.bsky.app/xrpc/app.bsky.feed.getPostThread?uri={atUri}&depth=0");
            req.Headers.TryAddWithoutValidation("User-Agent", "SLTDownloader/1.5.0");
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return [];
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseBlueskyThreadJson(body, rkey);
        }
        catch (OperationCanceledException) { throw; }
        catch { return []; }
    }

    private static async Task<IReadOnlyList<CarouselEntry>> TryExtractRedditAsync(string url, HttpClient http, CancellationToken ct)
    {
        try
        {
            var clean = url.Split('?')[0].TrimEnd('/') + ".json?raw_json=1";
            using var req = new HttpRequestMessage(HttpMethod.Get, clean);
            req.Headers.TryAddWithoutValidation("User-Agent", "SLTDownloader/1.5.0 (personal backup)");
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return [];
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0) return [];
            var post = doc.RootElement[0].GetProperty("data").GetProperty("children")[0].GetProperty("data");
            var title = GetStr(post, "title") ?? "Reddit";
            var list = new List<CarouselEntry>();
            if (post.TryGetProperty("media_metadata", out var meta) && meta.ValueKind == JsonValueKind.Object)
            {
                var idx = 0;
                foreach (var prop in meta.EnumerateObject())
                {
                    if (!prop.Value.TryGetProperty("s", out var s)) continue;
                    var imgUrl = GetStr(s, "u");
                    if (string.IsNullOrWhiteSpace(imgUrl)) continue;
                    idx++;
                    list.Add(new CarouselEntry(idx, prop.Name, title, imgUrl, GetInt(s, "x"), GetInt(s, "y"), null, 0,
                        IsImage: true, DirectMediaUrl: imgUrl, KindBadge: "Foto"));
                }
                if (list.Count > 0)
                {
                    return list.Select(e => e with { TotalSlides = list.Count }).ToList();
                }
            }
            var direct = GetStr(post, "url_overridden_by_dest");
            if (!string.IsNullOrWhiteSpace(direct) && DirectImageExt.IsMatch(direct))
            {
                return [new CarouselEntry(1, "1", title, direct, null, null, null, 1, IsImage: true, DirectMediaUrl: direct, KindBadge: "Foto")];
            }
            return [];
        }
        catch (OperationCanceledException) { throw; }
        catch { return []; }
    }

    private static async Task<IReadOnlyList<CarouselEntry>> TryExtractFromHttpAsync(string url, HttpClient http, CookieStore? cookies, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            AttachCookies(req, url, cookies);
            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return [];
            var ctHeader = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (ctHeader.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                var name = Path.GetFileNameWithoutExtension(new Uri(url).AbsolutePath);
                if (string.IsNullOrWhiteSpace(name)) name = "Imagem";
                return [new CarouselEntry(1, "1", name, url, null, null, null, 1, IsImage: true, DirectMediaUrl: url, KindBadge: "Imagem")];
            }
            if (!ctHeader.Contains("html", StringComparison.OrdinalIgnoreCase))
                return [];
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseOpenGraphHtml(body, url);
        }
        catch (OperationCanceledException) { throw; }
        catch { return []; }
    }

    private static void AttachCookies(HttpRequestMessage req, string url, CookieStore? cookies)
    {
        if (cookies is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return;
        var header = cookies.BuildCookieHeaderForUri(uri);
        if (!string.IsNullOrWhiteSpace(header))
            req.Headers.TryAddWithoutValidation("Cookie", header);
    }

    private static CarouselInspection SingleOrMulti(IReadOnlyList<CarouselEntry> entries, string? title, string canonical) =>
        new(IsMultiItem: true, CollectionTitle: title, TotalEntries: entries.Count, SkippedNonVideoCount: 0,
            Entries: entries, CanonicalUrl: canonical, IsImageCollection: true);

    private static string ExtractMeta(string html, params string[] names)
    {
        foreach (var name in names)
        {
            var m = Regex.Match(html,
                $@"<meta[^>]+(?:property|name)=[""']{Regex.Escape(name)}[""'][^>]+content=[""']([^""']+)[""']",
                RegexOptions.IgnoreCase);
            if (m.Success) return WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
        }
        return "";
    }

    private static (int? W, int? H) ReadDimensions(JsonElement obj)
    {
        if (!obj.TryGetProperty("dimensions", out var d)) return (null, null);
        return (GetInt(d, "width"), GetInt(d, "height"));
    }

    private static string? GetStr(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString()?.Trim()
            : null;

    private static int? GetInt(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v)
            ? v
            : null;

    private static HttpClient CreateClient() =>
        new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
}

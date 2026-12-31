using System.Net;
using System.Text.RegularExpressions;

namespace SLTDownloader;

internal static class UrlResolver
{
    private static readonly Regex ShortOrSharePattern = new(
        @"^https?://(?:www\.|m\.|mobile\.)?(?:" +
        @"share\.google/|" +
        @"google\.[a-z.]+/(?:share\.google|url|imgres)\b|" +
        @"goo\.gl/|" +
        @"g\.co/|" +
        @"bit\.ly/|" +
        @"tinyurl\.com/|" +
        @"ow\.ly/|" +
        @"buff\.ly/|" +
        @"is\.gd/|" +
        @"rb\.gy/|" +
        @"shorturl\.at/|" +
        @"l\.instagram\.com/|" +
        @"(?:l|lm)\.facebook\.com/|" +
        @"instagram\.com/share/|" +
        @"instagr\.am/|" +
        @"ig\.me/|" +
        @"(?:web\.)?facebook\.com/share/|" +
        @"fb\.com/share/|" +
        @"fb\.watch/|" +
        @"fb\.me/|" +
        @"vm\.tiktok\.com/|" +
        @"vt\.tiktok\.com/|" +
        @"tiktok\.com/t/|" +
        @"t\.co/|" +
        @"(?:k|s)\.kwai\.com/|" +
        @"kw\.ai/|" +
        @"threads\.(?:net|com)/t/|" +
        @"pin\.it/|" +
        @"redd\.it/" +
        @")",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex InstagramCanonicalPattern = new(
        @"^https?://(?:www\.|m\.)?instagram\.com/(p|reel|reels|tv)/([A-Za-z0-9_-]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HttpClient RedirectClient = CreateNoRedirectClient();

    public static bool NeedsResolution(string url) =>
        !string.IsNullOrWhiteSpace(url) && ShortOrSharePattern.IsMatch(url.Trim());

    public static string UnwrapRedirectWrapper(string url)
    {
        var trimmed = url.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return trimmed;

        var host = uri.Host.ToLowerInvariant();
        var path = uri.AbsolutePath.ToLowerInvariant();

        if ((host.Contains("google.") && path == "/url") ||
            host == "l.instagram.com" ||
            host is "l.facebook.com" or "lm.facebook.com")
        {
            var target = ExtractQueryParam(uri.Query, "q")
                ?? ExtractQueryParam(uri.Query, "url")
                ?? ExtractQueryParam(uri.Query, "u");
            if (!string.IsNullOrWhiteSpace(target) &&
                (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                 target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                return target;
            }
        }

        if (host.Contains("google.") && path == "/imgres")
        {
            var img = ExtractQueryParam(uri.Query, "imgurl");
            if (!string.IsNullOrWhiteSpace(img) &&
                (img.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                 img.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                return img;
            }
        }

        return trimmed;
    }

    public static bool IsGoogleSearchUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        return uri.Host.Contains("google.", StringComparison.OrdinalIgnoreCase) &&
               uri.AbsolutePath.StartsWith("/search", StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizeCanonical(string url)
    {
        var unwrapped = UnwrapRedirectWrapper(url);
        var ig = InstagramCanonicalPattern.Match(unwrapped);
        if (ig.Success)
        {
            var kind = ig.Groups[1].Value.ToLowerInvariant();
            var code = ig.Groups[2].Value;
            return $"https://www.instagram.com/{kind}/{code}/";
        }
        return unwrapped;
    }

    public static async Task<string> ResolveAsync(
        string url,
        CancellationToken cancellationToken,
        HttpClient? client = null,
        CookieStore? cookies = null)
    {
        var current = UnwrapRedirectWrapper(url);
        if (!NeedsResolution(current))
            return NormalizeCanonical(current);

        var http = client ?? RedirectClient;
        try
        {
            for (var hop = 0; hop < 8; hop++)
            {
                current = UnwrapRedirectWrapper(current);
                if (IsGoogleSearchUrl(current))
                    return current;
                if (InstagramCanonicalPattern.IsMatch(current))
                    return NormalizeCanonical(current);

                HttpResponseMessage? response = null;
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, current);
                    var ua = current.Contains("instagram.com", StringComparison.OrdinalIgnoreCase)
                        ? "curl/8.7.1"
                        : "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
                    request.Headers.TryAddWithoutValidation("User-Agent", ua);
                    request.Headers.TryAddWithoutValidation("Accept-Language", "pt-BR,pt;q=0.9,en;q=0.8");
                    if (cookies is not null && Uri.TryCreate(current, UriKind.Absolute, out var reqUri))
                    {
                        var cookieHeader = cookies.BuildCookieHeaderForUri(reqUri);
                        if (!string.IsNullOrWhiteSpace(cookieHeader))
                            request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
                    }
                    response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                        .ConfigureAwait(false);

                    if ((int)response.StatusCode == 429 && attempt == 0)
                    {
                        var delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
                        if (delay > TimeSpan.FromSeconds(8)) delay = TimeSpan.FromSeconds(8);
                        response.Dispose();
                        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                        continue;
                    }
                    break;
                }

                if (response is null)
                    break;

                using (response)
                {
                    var status = (int)response.StatusCode;
                    if (status is >= 300 and <= 399 && response.Headers.Location is { } location)
                    {
                        var next = location.IsAbsoluteUri
                            ? location.ToString()
                            : new Uri(new Uri(current), location).ToString();

                        if (next.Contains("/accounts/login", StringComparison.OrdinalIgnoreCase) ||
                            next.Contains("/sorry/", StringComparison.OrdinalIgnoreCase))
                        {
                            break;
                        }

                        current = UnwrapRedirectWrapper(next);
                        if (IsGoogleSearchUrl(current))
                            return current;
                        if (InstagramCanonicalPattern.IsMatch(current))
                            return NormalizeCanonical(current);
                        continue;
                    }

                    if (response.RequestMessage?.RequestUri is { } finalUri &&
                        !string.Equals(finalUri.ToString(), current, StringComparison.OrdinalIgnoreCase) &&
                        !finalUri.ToString().Contains("/accounts/login", StringComparison.OrdinalIgnoreCase) &&
                        !finalUri.ToString().Contains("/sorry/", StringComparison.OrdinalIgnoreCase))
                    {
                        current = UnwrapRedirectWrapper(finalUri.ToString());
                    }
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Se falhar o redirecionamento prévio, devolve a URL atual para o motor tentar diretamente.
        }

        return NormalizeCanonical(current);
    }

    internal static string? ExtractQueryParam(string query, string name)
    {
        if (string.IsNullOrEmpty(query)) return null;
        var trimmed = query.TrimStart('?');
        foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            var key = idx >= 0 ? pair[..idx] : pair;
            if (!key.Equals(name, StringComparison.OrdinalIgnoreCase))
                continue;
            var rawVal = idx >= 0 ? pair[(idx + 1)..] : "";
            return Uri.UnescapeDataString(rawVal.Replace('+', ' '));
        }
        return null;
    }

    private static HttpClient CreateNoRedirectClient() =>
        new(new HttpClientHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
}

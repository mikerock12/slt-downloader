using System.Net;
using System.Text.RegularExpressions;

namespace SLTDownloader;

internal static class UrlResolver
{
    private static readonly Regex ShortOrSharePattern = new(
        @"^https?://(?:www\.|m\.|mobile\.)?(?:" +
        @"instagram\.com/share/|" +
        @"instagr\.am/|" +
        @"ig\.me/|" +
        @"facebook\.com/share/|" +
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

    public static string NormalizeCanonical(string url)
    {
        var trimmed = url.Trim();
        var ig = InstagramCanonicalPattern.Match(trimmed);
        if (ig.Success)
        {
            var kind = ig.Groups[1].Value.ToLowerInvariant();
            var code = ig.Groups[2].Value;
            return $"https://www.instagram.com/{kind}/{code}/";
        }
        return trimmed;
    }

    public static async Task<string> ResolveAsync(string url, CancellationToken cancellationToken, HttpClient? client = null)
    {
        var current = url.Trim();
        if (!NeedsResolution(current))
            return NormalizeCanonical(current);

        var http = client ?? RedirectClient;
        try
        {
            for (var hop = 0; hop < 6; hop++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, current);
                request.Headers.TryAddWithoutValidation("User-Agent", "curl/8.7.1");
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                var status = (int)response.StatusCode;
                if (status is >= 300 and <= 399 && response.Headers.Location is { } location)
                {
                    var next = location.IsAbsoluteUri
                        ? location.ToString()
                        : new Uri(new Uri(current), location).ToString();

                    if (next.Contains("/accounts/login", StringComparison.OrdinalIgnoreCase))
                        break;

                    current = next;
                    if (InstagramCanonicalPattern.IsMatch(current))
                        return NormalizeCanonical(current);
                    continue;
                }

                if (response.RequestMessage?.RequestUri is { } finalUri &&
                    !string.Equals(finalUri.ToString(), current, StringComparison.OrdinalIgnoreCase) &&
                    !finalUri.ToString().Contains("/accounts/login", StringComparison.OrdinalIgnoreCase))
                {
                    current = finalUri.ToString();
                }
                break;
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

    private static HttpClient CreateNoRedirectClient() =>
        new(new HttpClientHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
}

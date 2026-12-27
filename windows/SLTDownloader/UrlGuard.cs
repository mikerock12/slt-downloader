using System.Text.RegularExpressions;

namespace SLTDownloader;

internal static class UrlGuard
{
    private static readonly Regex HttpUrl = new(
        @"^https?://[^\s/$.?#].[^\s]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool TryNormalize(string? raw, out string url, out string error)
    {
        url = "";
        error = "";
        if (string.IsNullOrWhiteSpace(raw))
        {
            error = "Cole um link para continuar.";
            return false;
        }

        var trimmed = raw.Trim().Trim('"', '\'', '<', '>');
        if (trimmed.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            trimmed = "https://" + trimmed;

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            error = "Use um link http ou https válido.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(uri.Host) || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            error = "O link precisa apontar para um site público.";
            return false;
        }

        if (!HttpUrl.IsMatch(trimmed) && trimmed.Length < 12)
        {
            error = "Use um link http ou https válido.";
            return false;
        }

        url = uri.AbsoluteUri;
        return true;
    }
}

using System.Text;
using System.Text.Json;

namespace SLTDownloader;

internal sealed record AuthConfig(string Browser = "");

internal sealed record NetscapeCookie(
    string Domain,
    bool IncludeSubdomains,
    string Path,
    bool Secure,
    long Expires,
    string Name,
    string Value);

internal sealed class CookieStore
{
    public static readonly IReadOnlyList<(string Id, string Label)> SupportedBrowsers =
    [
        ("", "Nenhum (somente público ou cookies.txt)"),
        ("firefox", "Firefox"),
        ("edge", "Microsoft Edge"),
        ("chrome", "Google Chrome"),
        ("brave", "Brave"),
        ("opera", "Opera"),
        ("vivaldi", "Vivaldi")
    ];

    private static readonly HashSet<string> AllowedBrowsers =
        SupportedBrowsers.Select(b => b.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private readonly string _directory;

    public CookieStore(string? directory = null)
    {
        _directory = directory ?? DefaultDirectory;
    }

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SLTDownloader");

    public string ConfigPath => Path.Combine(_directory, "auth.json");
    public string CookiesFilePath => Path.Combine(_directory, "cookies.txt");

    public string Browser => LoadConfig().Browser;

    public bool HasCookiesFile => File.Exists(CookiesFilePath) && CountCookies() > 0;

    public bool HasActiveSession => HasCookiesFile || !string.IsNullOrWhiteSpace(Browser);

    public string StatusSummary
    {
        get
        {
            var count = CountCookies();
            var browser = Browser;
            if (count > 0 && !string.IsNullOrWhiteSpace(browser))
                return $"cookies.txt ativo ({count} cookies) · fallback {BrowserLabel(browser)}";
            if (count > 0)
                return $"cookies.txt ativo ({count} cookies)";
            if (!string.IsNullOrWhiteSpace(browser))
                return $"Sessão do navegador: {BrowserLabel(browser)}";
            return "Sem conta conectada (modo público)";
        }
    }

    public static string BrowserLabel(string id) =>
        SupportedBrowsers.FirstOrDefault(b => b.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).Label ?? id;

    public AuthConfig LoadConfig()
    {
        if (!File.Exists(ConfigPath))
            return new AuthConfig();
        try
        {
            var json = File.ReadAllText(ConfigPath, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<AuthConfig>(json);
            var browser = (parsed?.Browser ?? "").Trim().ToLowerInvariant();
            return AllowedBrowsers.Contains(browser) ? new AuthConfig(browser) : new AuthConfig();
        }
        catch
        {
            return new AuthConfig();
        }
    }

    public void SetBrowser(string browserId)
    {
        var normalized = (browserId ?? "").Trim().ToLowerInvariant();
        if (!AllowedBrowsers.Contains(normalized))
            throw new ArgumentException("Navegador não suportado.", nameof(browserId));
        Directory.CreateDirectory(_directory);
        var json = JsonSerializer.Serialize(new AuthConfig(normalized));
        File.WriteAllText(ConfigPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public int ImportCookiesFile(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            throw new FileNotFoundException("Arquivo cookies.txt não encontrado.", sourcePath);
        var text = File.ReadAllText(sourcePath, Encoding.UTF8);
        return SaveCookiesText(text);
    }

    public int SaveCookiesText(string rawText)
    {
        var cookies = ParseNetscapeCookies(rawText);
        if (cookies.Count == 0)
            throw new InvalidOperationException(
                "Nenhum cookie válido encontrado. Exporte no formato Netscape cookies.txt (7 colunas separadas por TAB).");
        Directory.CreateDirectory(_directory);
        var normalized = rawText.TrimStart('\uFEFF');
        if (!normalized.StartsWith("# Netscape HTTP Cookie File", StringComparison.OrdinalIgnoreCase) &&
            !normalized.StartsWith("# HTTP Cookie File", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "# Netscape HTTP Cookie File\n" + normalized;
        }
        File.WriteAllText(CookiesFilePath, normalized, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return cookies.Count;
    }

    public void ClearCookiesFile()
    {
        if (File.Exists(CookiesFilePath))
            File.Delete(CookiesFilePath);
    }

    public void ClearAll()
    {
        ClearCookiesFile();
        if (File.Exists(ConfigPath))
            File.Delete(ConfigPath);
    }

    public int CountCookies()
    {
        if (!File.Exists(CookiesFilePath))
            return 0;
        try
        {
            return ParseNetscapeCookies(File.ReadAllText(CookiesFilePath, Encoding.UTF8)).Count;
        }
        catch
        {
            return 0;
        }
    }

    public IReadOnlyList<string> BuildYtDlpAuthArgs()
    {
        if (HasCookiesFile)
            return ["--cookies", CookiesFilePath];
        var browser = Browser;
        if (!string.IsNullOrWhiteSpace(browser))
            return ["--cookies-from-browser", browser];
        return [];
    }

    public IReadOnlyList<string> BuildGalleryDlAuthArgs() => BuildYtDlpAuthArgs();

    public string? BuildCookieHeaderForUri(Uri uri)
    {
        if (!File.Exists(CookiesFilePath))
            return null;
        try
        {
            var cookies = ParseNetscapeCookies(File.ReadAllText(CookiesFilePath, Encoding.UTF8));
            return BuildCookieHeader(cookies, uri, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }
        catch
        {
            return null;
        }
    }

    internal static IReadOnlyList<NetscapeCookie> ParseNetscapeCookies(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];
        var list = new List<NetscapeCookie>();
        var cleaned = text.TrimStart('\uFEFF');
        foreach (var rawLine in cleaned.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line))
                continue;
            if (line.StartsWith("#HttpOnly_", StringComparison.OrdinalIgnoreCase))
                line = line["#HttpOnly_".Length..];
            else if (line.StartsWith('#'))
                continue;

            var parts = line.Split('\t');
            if (parts.Length < 7)
                continue;
            var domain = parts[0].Trim();
            var includeSub = parts[1].Trim().Equals("TRUE", StringComparison.OrdinalIgnoreCase);
            var path = string.IsNullOrEmpty(parts[2].Trim()) ? "/" : parts[2].Trim();
            var secure = parts[3].Trim().Equals("TRUE", StringComparison.OrdinalIgnoreCase);
            _ = long.TryParse(parts[4].Trim(), out var expires);
            var name = parts[5].Trim();
            var value = parts[6];
            if (string.IsNullOrWhiteSpace(domain) || string.IsNullOrWhiteSpace(name))
                continue;
            list.Add(new NetscapeCookie(domain, includeSub, path, secure, expires, name, value));
        }
        return list;
    }

    internal static string? BuildCookieHeader(IReadOnlyList<NetscapeCookie> cookies, Uri uri, long nowUnixSeconds)
    {
        var host = uri.Host.ToLowerInvariant();
        var path = string.IsNullOrEmpty(uri.AbsolutePath) ? "/" : uri.AbsolutePath;
        var isHttps = uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

        var matched = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in cookies)
        {
            if (c.Secure && !isHttps)
                continue;
            if (c.Expires > 0 && c.Expires < nowUnixSeconds)
                continue;
            if (!DomainMatches(host, c.Domain, c.IncludeSubdomains))
                continue;
            if (!PathMatches(path, c.Path))
                continue;
            matched[c.Name] = c.Value;
        }

        if (matched.Count == 0)
            return null;
        return string.Join("; ", matched.Select(kv => $"{kv.Key}={kv.Value}"));
    }

    private static bool DomainMatches(string host, string cookieDomain, bool includeSubdomains)
    {
        var domain = cookieDomain.Trim().TrimStart('.').ToLowerInvariant();
        if (string.IsNullOrEmpty(domain))
            return false;
        if (host.Equals(domain, StringComparison.OrdinalIgnoreCase))
            return true;
        if (includeSubdomains || cookieDomain.StartsWith('.'))
            return host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);
        return false;
    }

    private static bool PathMatches(string requestPath, string cookiePath)
    {
        if (cookiePath == "/")
            return true;
        if (!requestPath.StartsWith(cookiePath, StringComparison.Ordinal))
            return false;
        return requestPath.Length == cookiePath.Length ||
               cookiePath.EndsWith('/') ||
               requestPath[cookiePath.Length] == '/';
    }
}

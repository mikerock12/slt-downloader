using System.Text.Json;

namespace SLTDownloader;

internal static class AppUpdate
{
    private const string Service = "https://softwares.smellsliketech.com.br/api/releases/slt-downloader-windows";
    public const string Portal = "https://softwares.smellsliketech.com.br/apps/slt-downloader/";
    public const string Project = "https://github.com/mikerock12/slt-downloader";
    public static readonly Version Current = Version.Parse(typeof(AppUpdate).Assembly.GetName().Version!.ToString(3));
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static Version Parse(string tag)
    {
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version) || version.Build < 0 || version.Revision >= 0)
            throw new InvalidDataException("Versão inválida.");
        return version;
    }

    public static async Task<Version> LatestAsync(CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Service);
        request.Headers.UserAgent.ParseAdd($"SLTDownloader/{Current}");
        using var response = await Client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        using var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        return Parse(data.RootElement.GetProperty("version").GetString() ?? "");
    }
}

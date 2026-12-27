using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace SLTDownloader;

internal sealed class PluginManager
{
    public const string YtDlpUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
    public const string YtDlpSumsUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/SHA2-256SUMS";
    public const string FfmpegZipUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";
    public const string DenoZipUrl = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip";

    private readonly HttpClient _http;

    public PluginManager(HttpClient? http = null)
    {
        _http = http ?? CreateClient();
    }

    public static string PluginDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SLTDownloader", "plugins");

    public string YtDlpPath => Path.Combine(PluginDirectory, "yt-dlp.exe");
    public string FfmpegPath => Path.Combine(PluginDirectory, "ffmpeg.exe");
    public string FfprobePath => Path.Combine(PluginDirectory, "ffprobe.exe");
    public string DenoPath => Path.Combine(PluginDirectory, "deno.exe");

    public bool PluginsReady =>
        File.Exists(YtDlpPath) && File.Exists(FfmpegPath) && File.Exists(FfprobePath) && File.Exists(DenoPath);

    public async Task EnsureAsync(IProgress<string>? status, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(PluginDirectory);
        CopySidecarIfPresent();

        if (!File.Exists(YtDlpPath))
        {
            status?.Report("Baixando o plugin yt-dlp do GitHub...");
            await DownloadYtDlpAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!File.Exists(FfmpegPath) || !File.Exists(FfprobePath))
        {
            status?.Report("Baixando o plugin FFmpeg...");
            await DownloadFfmpegAsync(cancellationToken).ConfigureAwait(false);
        }

        if (!File.Exists(DenoPath))
        {
            status?.Report("Baixando o Deno para liberar a qualidade máxima do YouTube...");
            await DownloadDenoAsync(cancellationToken).ConfigureAwait(false);
        }

        InstallExtractorPlugins();

        if (!PluginsReady)
            throw new InvalidOperationException("Não foi possível preparar o yt-dlp, o FFmpeg e o Deno.");
    }

    public string ExtractorPluginDirectory => Path.Combine(PluginDirectory, "yt-dlp-plugins");

    private void InstallExtractorPlugins()
    {
        var destinationRoot = ExtractorPluginDirectory;
        Directory.CreateDirectory(destinationRoot);
        var sources = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "yt-dlp-plugins"),
            Path.Combine(AppContext.BaseDirectory, "plugins", "yt-dlp-plugins")
        };

        foreach (var source in sources)
        {
            if (!Directory.Exists(source))
                continue;
            CopyDirectory(source, destinationRoot);
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, directory);
            Directory.CreateDirectory(Path.Combine(destination, relative));
        }

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private void CopySidecarIfPresent()
    {
        var baseDir = AppContext.BaseDirectory;
        TryCopy(Path.Combine(baseDir, "plugins", "yt-dlp.exe"), YtDlpPath);
        TryCopy(Path.Combine(baseDir, "plugins", "ffmpeg.exe"), FfmpegPath);
        TryCopy(Path.Combine(baseDir, "plugins", "ffprobe.exe"), FfprobePath);
        TryCopy(Path.Combine(baseDir, "yt-dlp.exe"), YtDlpPath);
        TryCopy(Path.Combine(baseDir, "ffmpeg.exe"), FfmpegPath);
        TryCopy(Path.Combine(baseDir, "ffprobe.exe"), FfprobePath);
        TryCopy(Path.Combine(baseDir, "deno.exe"), DenoPath);
        TryCopy(Path.Combine(baseDir, "plugins", "deno.exe"), DenoPath);
    }

    private static void TryCopy(string source, string destination)
    {
        if (File.Exists(destination) || !File.Exists(source))
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination, overwrite: false);
    }

    private async Task DownloadYtDlpAsync(CancellationToken cancellationToken)
    {
        var temp = YtDlpPath + ".download";
        await DownloadFileAsync(YtDlpUrl, temp, cancellationToken).ConfigureAwait(false);
        var expected = await TryReadYtDlpHashAsync(cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(expected))
        {
            var actual = Sha256File(temp);
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(temp);
                throw new InvalidOperationException("O yt-dlp baixado não confere com o SHA-256 oficial.");
            }
        }

        File.Move(temp, YtDlpPath, overwrite: true);
    }

    private async Task<string?> TryReadYtDlpHashAsync(CancellationToken cancellationToken)
    {
        try
        {
            var text = await _http.GetStringAsync(YtDlpSumsUrl, cancellationToken).ConfigureAwait(false);
            foreach (var line in text.Split('\n'))
            {
                var match = Regex.Match(line.Trim(), @"^([A-Fa-f0-9]{64})\s+\*?yt-dlp\.exe$");
                if (match.Success)
                    return match.Groups[1].Value;
            }
        }
        catch
        {
            // Sem o arquivo de hashes, o plugin ainda pode ser usado; a origem continua sendo o GitHub oficial.
        }

        return null;
    }

    private async Task DownloadFfmpegAsync(CancellationToken cancellationToken)
    {
        var zipPath = Path.Combine(PluginDirectory, "ffmpeg-essentials.zip");
        await DownloadFileAsync(FfmpegZipUrl, zipPath, cancellationToken).ConfigureAwait(false);
        using (var zip = ZipFile.OpenRead(zipPath))
        {
            ExtractNamed(zip, "ffmpeg.exe", FfmpegPath);
            ExtractNamed(zip, "ffprobe.exe", FfprobePath);
        }

        File.Delete(zipPath);
        if (!File.Exists(FfmpegPath) || !File.Exists(FfprobePath))
            throw new InvalidOperationException("O pacote do FFmpeg não contém ffmpeg.exe e ffprobe.exe.");
    }

    private async Task DownloadDenoAsync(CancellationToken cancellationToken)
    {
        var zipPath = Path.Combine(PluginDirectory, "deno.zip");
        await DownloadFileAsync(DenoZipUrl, zipPath, cancellationToken).ConfigureAwait(false);
        using (var zip = ZipFile.OpenRead(zipPath))
        {
            ExtractNamed(zip, "deno.exe", DenoPath);
        }

        File.Delete(zipPath);
        if (!File.Exists(DenoPath))
            throw new InvalidOperationException("O pacote do Deno não contém deno.exe.");
    }

    private static void ExtractNamed(ZipArchive zip, string fileName, string destination)
    {
        var entry = zip.Entries.FirstOrDefault(e =>
            e.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase) &&
            e.FullName.Replace('\\', '/').Contains("/bin/", StringComparison.OrdinalIgnoreCase));
        entry ??= zip.Entries.FirstOrDefault(e => e.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
            return;
        entry.ExtractToFile(destination, overwrite: true);
    }

    private async Task DownloadFileAsync(string url, string destination, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var output = File.Create(destination);
        await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
    }

    internal static string Sha256File(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SLTDownloader", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        return client;
    }
}

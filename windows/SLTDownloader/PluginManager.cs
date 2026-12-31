using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SLTDownloader;

internal sealed record ExtractorPluginSpec(string Id, string RelativePath, string SourceUrl);

internal sealed class PluginManager
{
    public const string YtDlpLatestPageUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest";
    public const string YtDlpApiLatestUrl = "https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest";
    public const string YtDlpUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
    public const string YtDlpSumsUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/SHA2-256SUMS";

    public const string FfmpegVersionUrl = "https://www.gyan.dev/ffmpeg/builds/release-version";
    public const string FfmpegZipUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";
    public const string FfmpegSha256Url = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip.sha256";

    public const string DenoLatestPageUrl = "https://github.com/denoland/deno/releases/latest";
    public const string DenoApiLatestUrl = "https://api.github.com/repos/denoland/deno/releases/latest";
    public const string DenoZipUrl = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip";

    public const string GalleryDlLatestPageUrl = "https://github.com/gdl-org/builds/releases/latest";
    public const string GalleryDlApiLatestUrl = "https://api.github.com/repos/gdl-org/builds/releases/latest";
    public const string GalleryDlUrl = "https://github.com/gdl-org/builds/releases/latest/download/gallery-dl_windows.exe";

    public static readonly IReadOnlyList<ExtractorPluginSpec> ExtractorPlugins =
    [
        new(
            "yt-dlp-threads",
            Path.Combine("yt-dlp-threads", "yt_dlp_plugins", "extractor", "threads.py"),
            "https://raw.githubusercontent.com/tribixbite/yt-dlp-threads/main/yt_dlp_plugins/extractor/threads.py"
        ),
        new(
            "slt-kwai",
            Path.Combine("slt-kwai", "yt_dlp_plugins", "extractor", "kwai.py"),
            "https://raw.githubusercontent.com/mikerock12/slt-downloader/main/shared/yt-dlp-plugins/slt-kwai/yt_dlp_plugins/extractor/kwai.py"
        ),
        new(
            "slt-audio-streaming",
            Path.Combine("slt-audio-streaming", "yt_dlp_plugins", "extractor", "audio_streaming.py"),
            "https://raw.githubusercontent.com/mikerock12/slt-downloader/main/shared/yt-dlp-plugins/slt-audio-streaming/yt_dlp_plugins/extractor/audio_streaming.py"
        )
    ];

    private readonly HttpClient _http;
    private readonly string _pluginDirectory;
    private readonly string _bundledBaseDirectory;

    public PluginManager(HttpClient? http = null, string? pluginDirectory = null, string? bundledBaseDirectory = null)
    {
        _http = http ?? CreateClient();
        _pluginDirectory = pluginDirectory ?? DefaultPluginDirectory;
        _bundledBaseDirectory = bundledBaseDirectory ?? AppContext.BaseDirectory;
    }

    public static string DefaultPluginDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SLTDownloader", "plugins");

    public static string PluginDirectory => DefaultPluginDirectory;

    public string RootDirectory => _pluginDirectory;
    public string YtDlpPath => Path.Combine(_pluginDirectory, "yt-dlp.exe");
    public string FfmpegPath => Path.Combine(_pluginDirectory, "ffmpeg.exe");
    public string FfprobePath => Path.Combine(_pluginDirectory, "ffprobe.exe");
    public string DenoPath => Path.Combine(_pluginDirectory, "deno.exe");
    public string GalleryDlPath => Path.Combine(_pluginDirectory, "gallery-dl.exe");
    public string ExtractorPluginDirectory => Path.Combine(_pluginDirectory, "yt-dlp-plugins");

    private string YtDlpVersionPath => Path.Combine(_pluginDirectory, "yt-dlp.version");
    private string FfmpegVersionPath => Path.Combine(_pluginDirectory, "ffmpeg.version");
    private string DenoVersionPath => Path.Combine(_pluginDirectory, "deno.version");
    private string GalleryDlVersionPath => Path.Combine(_pluginDirectory, "gallery-dl.version");
    private string BundledVersionPath => Path.Combine(_pluginDirectory, "bundled.version");
    private string ExtractorEtagsPath => Path.Combine(_pluginDirectory, "extractor-etags.json");

    public bool PluginsReady =>
        File.Exists(YtDlpPath) && File.Exists(FfmpegPath) && File.Exists(FfprobePath) && File.Exists(DenoPath);

    public bool GalleryDlReady => File.Exists(GalleryDlPath);

    public async Task EnsureAsync(IProgress<string>? status, CancellationToken cancellationToken)
    {
        await EnsureAsync(status is null ? null : new Progress<UpdateProgress>(p => status.Report(p.Message)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task EnsureAsync(IProgress<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_pluginDirectory);
        CopySidecarIfPresent();
        Report(progress, 3, null, "Preparando o app...");

        InstallBundledExtractorPlugins();

        var hadOfflineFallback = false;

        if (!File.Exists(YtDlpPath))
        {
            Report(progress, 6, null, "Baixando o yt-dlp...");
            await DownloadYtDlpAsync(progress, 6, 44, null, cancellationToken).ConfigureAwait(false);
        }
        else if (!await UpdateYtDlpIfNeededAsync(progress, cancellationToken).ConfigureAwait(false))
        {
            hadOfflineFallback = true;
        }

        if (!File.Exists(FfmpegPath) || !File.Exists(FfprobePath))
        {
            Report(progress, 46, null, "Baixando o FFmpeg...");
            var latestFfmpeg = await TryGetLatestFfmpegVersionAsync(cancellationToken).ConfigureAwait(false);
            await DownloadFfmpegAsync(progress, 46, 68, latestFfmpeg, cancellationToken).ConfigureAwait(false);
        }
        else if (!await UpdateFfmpegIfNeededAsync(progress, cancellationToken).ConfigureAwait(false))
        {
            hadOfflineFallback = true;
        }

        if (!File.Exists(DenoPath))
        {
            Report(progress, 66, null, "Baixando o Deno para a qualidade máxima do YouTube...");
            var latestDeno = await TryGetLatestDenoTagAsync(cancellationToken).ConfigureAwait(false);
            await DownloadDenoAsync(progress, 66, 78, latestDeno, cancellationToken).ConfigureAwait(false);
        }
        else if (!await UpdateDenoIfNeededAsync(progress, cancellationToken).ConfigureAwait(false))
        {
            hadOfflineFallback = true;
        }

        if (!await EnsureGalleryDlAsync(progress, cancellationToken).ConfigureAwait(false))
        {
            hadOfflineFallback = true;
        }

        if (!await UpdateExtractorPluginsAsync(progress, cancellationToken).ConfigureAwait(false))
        {
            hadOfflineFallback = true;
        }

        if (!PluginsReady)
            throw new InvalidOperationException("Não foi possível preparar o yt-dlp, o FFmpeg e o Deno.");

        var doneMessage = hadOfflineFallback
            ? "Plugins prontos (sem rede para verificar todas as atualizações)."
            : "Todos os plugins atualizados. O app pode ser usado.";
        Report(progress, 100, TimeSpan.Zero, doneMessage, done: true, ok: true);
    }

    private async Task<bool> UpdateYtDlpIfNeededAsync(IProgress<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        Report(progress, 8, null, "Verificando atualização do yt-dlp...");
        var latest = await TryGetLatestYtDlpTagAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(latest))
        {
            Report(progress, 44, null, "Sem rede para atualizar o yt-dlp agora. Mantendo versão instalada.");
            return false;
        }

        var current = ReadInstalledYtDlpVersion();
        if (string.Equals(current, latest, StringComparison.OrdinalIgnoreCase))
        {
            WriteTrimmedText(YtDlpVersionPath, latest);
            Report(progress, 44, null, $"yt-dlp atualizado ({latest}).");
            return true;
        }

        Report(progress, 12, null, $"Atualizando o yt-dlp para {latest}...");
        try
        {
            await DownloadYtDlpAsync(progress, 12, 44, latest, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch when (File.Exists(YtDlpPath))
        {
            Report(progress, 44, null, "Não foi possível atualizar o yt-dlp agora. Mantendo versão instalada.");
            return false;
        }
    }

    private async Task<bool> UpdateFfmpegIfNeededAsync(IProgress<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        Report(progress, 46, null, "Verificando atualização do FFmpeg...");
        var latest = await TryGetLatestFfmpegVersionAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(latest))
        {
            Report(progress, 68, null, "Sem rede para atualizar o FFmpeg agora. Mantendo versão instalada.");
            return false;
        }

        var current = ReadInstalledFfmpegVersion();
        if (string.Equals(current, latest, StringComparison.OrdinalIgnoreCase))
        {
            WriteTrimmedText(FfmpegVersionPath, latest);
            Report(progress, 68, null, $"FFmpeg atualizado ({latest}).");
            return true;
        }

        Report(progress, 48, null, $"Atualizando o FFmpeg para {latest}...");
        try
        {
            await DownloadFfmpegAsync(progress, 48, 68, latest, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch when (File.Exists(FfmpegPath) && File.Exists(FfprobePath))
        {
            Report(progress, 68, null, "Não foi possível atualizar o FFmpeg agora. Mantendo versão instalada.");
            return false;
        }
    }

    private async Task<bool> UpdateDenoIfNeededAsync(IProgress<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        Report(progress, 70, null, "Verificando atualização do Deno...");
        var latest = await TryGetLatestDenoTagAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(latest))
        {
            Report(progress, 86, null, "Sem rede para atualizar o Deno agora. Mantendo versão instalada.");
            return false;
        }

        var current = ReadInstalledDenoVersion();
        if (NormalizeVersionTag(current).Equals(NormalizeVersionTag(latest), StringComparison.OrdinalIgnoreCase))
        {
            WriteTrimmedText(DenoVersionPath, latest);
            Report(progress, 86, null, $"Deno atualizado ({latest}).");
            return true;
        }

        Report(progress, 72, null, $"Atualizando o Deno para {latest}...");
        try
        {
            await DownloadDenoAsync(progress, 72, 78, latest, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch when (File.Exists(DenoPath))
        {
            Report(progress, 78, null, "Não foi possível atualizar o Deno agora. Mantendo versão instalada.");
            return false;
        }
    }

    private async Task<bool> EnsureGalleryDlAsync(IProgress<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        if (!File.Exists(GalleryDlPath))
        {
            Report(progress, 79, null, "Baixando o gallery-dl (galerias, stories e redes sociais)...");
            try
            {
                var latest = await TryGetLatestGalleryDlTagAsync(cancellationToken).ConfigureAwait(false);
                await DownloadGalleryDlAsync(progress, 79, 87, latest, cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                Report(progress, 87, null, "Sem rede para baixar o gallery-dl agora. Seguindo com o yt-dlp.");
                return false;
            }
        }

        Report(progress, 79, null, "Verificando atualização do gallery-dl...");
        var latestTag = await TryGetLatestGalleryDlTagAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(latestTag))
        {
            Report(progress, 87, null, "Sem rede para atualizar o gallery-dl agora. Mantendo versão instalada.");
            return false;
        }

        var current = ReadInstalledGalleryDlVersion();
        if (NormalizeVersionTag(current).Equals(NormalizeVersionTag(latestTag), StringComparison.OrdinalIgnoreCase))
        {
            WriteTrimmedText(GalleryDlVersionPath, latestTag);
            Report(progress, 87, null, $"gallery-dl atualizado ({latestTag}).");
            return true;
        }

        Report(progress, 80, null, $"Atualizando o gallery-dl para {latestTag}...");
        try
        {
            await DownloadGalleryDlAsync(progress, 80, 87, latestTag, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch when (File.Exists(GalleryDlPath))
        {
            Report(progress, 87, null, "Não foi possível atualizar o gallery-dl agora. Mantendo versão instalada.");
            return false;
        }
    }

    private async Task<bool> UpdateExtractorPluginsAsync(IProgress<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        Report(progress, 88, null, "Verificando atualização dos plugins extratores...");
        var etags = LoadEtags();
        var allChecked = true;
        var total = ExtractorPlugins.Count;

        for (var i = 0; i < total; i++)
        {
            var spec = ExtractorPlugins[i];
            var pct = 88 + (i + 1) * (10.0 / Math.Max(1, total));
            var targetPath = Path.Combine(ExtractorPluginDirectory, spec.RelativePath);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, spec.SourceUrl);
                if (File.Exists(targetPath) && etags.TryGetValue(spec.Id, out var savedEtag) && !string.IsNullOrWhiteSpace(savedEtag))
                    request.Headers.TryAddWithoutValidation("If-None-Match", savedEtag);

                using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotModified)
                {
                    Report(progress, pct, null, $"Plugin {spec.Id} já está atualizado.");
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    allChecked = false;
                    continue;
                }

                var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                if (!IsValidExtractorScript(content))
                {
                    allChecked = false;
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
                var temp = targetPath + ".download";
                await File.WriteAllTextAsync(temp, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken)
                    .ConfigureAwait(false);
                File.Move(temp, targetPath, overwrite: true);

                var newEtag = response.Headers.ETag?.ToString();
                if (!string.IsNullOrWhiteSpace(newEtag))
                    etags[spec.Id] = newEtag;

                Report(progress, pct, null, $"Plugin {spec.Id} atualizado.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                allChecked = false;
            }
        }

        SaveEtags(etags);
        return allChecked;
    }

    private async Task<string?> TryGetLatestYtDlpTagAsync(CancellationToken cancellationToken)
    {
        var redirected = await TryGetLatestReleaseTagViaRedirectAsync(YtDlpLatestPageUrl, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(redirected))
            return redirected;

        return await TryGetLatestReleaseTagViaApiAsync(YtDlpApiLatestUrl, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string?> TryGetLatestDenoTagAsync(CancellationToken cancellationToken)
    {
        var redirected = await TryGetLatestReleaseTagViaRedirectAsync(DenoLatestPageUrl, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(redirected))
            return redirected;

        return await TryGetLatestReleaseTagViaApiAsync(DenoApiLatestUrl, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string?> TryGetLatestGalleryDlTagAsync(CancellationToken cancellationToken)
    {
        var redirected = await TryGetLatestReleaseTagViaRedirectAsync(GalleryDlLatestPageUrl, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(redirected))
            return redirected;

        return await TryGetLatestReleaseTagViaApiAsync(GalleryDlApiLatestUrl, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string?> TryGetLatestFfmpegVersionAsync(CancellationToken cancellationToken)
    {
        try
        {
            var text = (await _http.GetStringAsync(FfmpegVersionUrl, cancellationToken).ConfigureAwait(false)).Trim();
            return Regex.IsMatch(text, @"^\d+(?:\.\d+)+$") ? text : null;
        }
        catch
        {
            return null;
        }
    }

    private async Task<string?> TryGetLatestReleaseTagViaRedirectAsync(string latestUrl, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, latestUrl);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            var finalUri = response.RequestMessage?.RequestUri?.ToString();
            var fromFinal = ParseTagFromReleaseUrl(finalUri);
            if (!string.IsNullOrWhiteSpace(fromFinal))
                return fromFinal;

            var location = response.Headers.Location?.ToString();
            return ParseTagFromReleaseUrl(location);
        }
        catch
        {
            return null;
        }
    }

    private async Task<string?> TryGetLatestReleaseTagViaApiAsync(string apiUrl, CancellationToken cancellationToken)
    {
        try
        {
            var json = await _http.GetStringAsync(apiUrl, cancellationToken).ConfigureAwait(false);
            var match = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
            return match.Success ? match.Groups[1].Value.Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    internal static string? ParseTagFromReleaseUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;
        var match = Regex.Match(url, @"/releases/tag/([^/?#]+)", RegexOptions.IgnoreCase);
        return match.Success ? Uri.UnescapeDataString(match.Groups[1].Value.Trim()) : null;
    }

    internal static string? ParseFfmpegVersion(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;
        var match = Regex.Match(output, @"ffmpeg\s+version\s+n?(\d+(?:\.\d+)+)", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    internal static string? ParseDenoVersion(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;
        var match = Regex.Match(output, @"\bdeno\s+v?(\d+\.\d+\.\d+)", RegexOptions.IgnoreCase);
        return match.Success ? "v" + match.Groups[1].Value.Trim() : null;
    }

    internal static bool IsValidExtractorScript(string? content)
    {
        if (string.IsNullOrWhiteSpace(content) || content.Length < 100)
            return false;
        if (content.TrimStart().StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) ||
            content.TrimStart().StartsWith("<html", StringComparison.OrdinalIgnoreCase))
            return false;
        return content.Contains("InfoExtractor", StringComparison.Ordinal);
    }

    private static string NormalizeVersionTag(string? tag) =>
        (tag ?? "").Trim().TrimStart('v', 'V');

    private string? ReadInstalledYtDlpVersion()
    {
        if (File.Exists(YtDlpVersionPath))
        {
            var stored = File.ReadAllText(YtDlpVersionPath).Trim();
            if (!string.IsNullOrWhiteSpace(stored))
                return stored;
        }
        return RunVersionCommand(YtDlpPath, "--version");
    }

    private string? ReadInstalledFfmpegVersion()
    {
        if (File.Exists(FfmpegVersionPath))
        {
            var stored = File.ReadAllText(FfmpegVersionPath).Trim();
            if (!string.IsNullOrWhiteSpace(stored))
                return stored;
        }
        var parsed = ParseFfmpegVersion(RunVersionCommand(FfmpegPath, "-version"));
        if (!string.IsNullOrWhiteSpace(parsed))
            WriteTrimmedText(FfmpegVersionPath, parsed);
        return parsed;
    }

    private string? ReadInstalledDenoVersion()
    {
        if (File.Exists(DenoVersionPath))
        {
            var stored = File.ReadAllText(DenoVersionPath).Trim();
            if (!string.IsNullOrWhiteSpace(stored))
                return stored;
        }
        var parsed = ParseDenoVersion(RunVersionCommand(DenoPath, "--version"));
        if (!string.IsNullOrWhiteSpace(parsed))
            WriteTrimmedText(DenoVersionPath, parsed);
        return parsed;
    }

    private string? ReadInstalledGalleryDlVersion()
    {
        if (File.Exists(GalleryDlVersionPath))
        {
            var stored = File.ReadAllText(GalleryDlVersionPath).Trim();
            if (!string.IsNullOrWhiteSpace(stored))
                return stored;
        }
        var raw = RunVersionCommand(GalleryDlPath, "--version");
        if (!string.IsNullOrWhiteSpace(raw))
        {
            var colon = raw.LastIndexOf(':');
            var parsed = colon >= 0 && colon + 1 < raw.Length ? raw[(colon + 1)..].Trim() : raw.Trim();
            if (!string.IsNullOrWhiteSpace(parsed))
                WriteTrimmedText(GalleryDlVersionPath, parsed);
            return parsed;
        }
        return null;
    }

    private static string? RunVersionCommand(string fileName, string arguments)
    {
        if (!File.Exists(fileName))
            return null;
        try
        {
            var start = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = Process.Start(start);
            var text = process?.StandardOutput.ReadToEnd().Trim();
            process?.WaitForExit(8000);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch
        {
            return null;
        }
    }

    private static void WriteTrimmedText(string path, string value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, value.Trim());
    }

    private static void Report(
        IProgress<UpdateProgress>? progress,
        double percent,
        TimeSpan? eta,
        string message,
        bool done = false,
        bool ok = false) =>
        progress?.Report(new UpdateProgress(percent, eta, message, done, ok));

    private void InstallBundledExtractorPlugins()
    {
        var destinationRoot = ExtractorPluginDirectory;
        Directory.CreateDirectory(destinationRoot);
        var currentAppVersion = AppUpdate.Current.ToString(3);
        var previousAppVersion = File.Exists(BundledVersionPath) ? File.ReadAllText(BundledVersionPath).Trim() : null;
        var appUpgraded = !string.Equals(previousAppVersion, currentAppVersion, StringComparison.OrdinalIgnoreCase);

        var sources = new[]
        {
            Path.Combine(_bundledBaseDirectory, "yt-dlp-plugins"),
            Path.Combine(_bundledBaseDirectory, "plugins", "yt-dlp-plugins")
        };

        var copiedAnySource = false;
        foreach (var source in sources)
        {
            if (!Directory.Exists(source))
                continue;
            copiedAnySource = true;
            CopyDirectory(source, destinationRoot, overwriteExisting: appUpgraded);
        }

        if (copiedAnySource && appUpgraded)
        {
            WriteTrimmedText(BundledVersionPath, currentAppVersion);
            if (File.Exists(ExtractorEtagsPath))
                File.Delete(ExtractorEtagsPath);
        }
    }

    private static void CopyDirectory(string source, string destination, bool overwriteExisting)
    {
        foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            if (directory.Contains("__pycache__", StringComparison.OrdinalIgnoreCase))
                continue;
            var relative = Path.GetRelativePath(source, directory);
            Directory.CreateDirectory(Path.Combine(destination, relative));
        }

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            if (file.EndsWith(".pyc", StringComparison.OrdinalIgnoreCase) ||
                file.Contains("__pycache__", StringComparison.OrdinalIgnoreCase))
                continue;
            var relative = Path.GetRelativePath(source, file);
            var target = Path.Combine(destination, relative);
            if (!overwriteExisting && File.Exists(target))
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private void CopySidecarIfPresent()
    {
        TryCopy(Path.Combine(_bundledBaseDirectory, "plugins", "yt-dlp.exe"), YtDlpPath);
        TryCopy(Path.Combine(_bundledBaseDirectory, "plugins", "ffmpeg.exe"), FfmpegPath);
        TryCopy(Path.Combine(_bundledBaseDirectory, "plugins", "ffprobe.exe"), FfprobePath);
        TryCopy(Path.Combine(_bundledBaseDirectory, "yt-dlp.exe"), YtDlpPath);
        TryCopy(Path.Combine(_bundledBaseDirectory, "ffmpeg.exe"), FfmpegPath);
        TryCopy(Path.Combine(_bundledBaseDirectory, "ffprobe.exe"), FfprobePath);
        TryCopy(Path.Combine(_bundledBaseDirectory, "deno.exe"), DenoPath);
        TryCopy(Path.Combine(_bundledBaseDirectory, "plugins", "deno.exe"), DenoPath);
        TryCopy(Path.Combine(_bundledBaseDirectory, "gallery-dl.exe"), GalleryDlPath);
        TryCopy(Path.Combine(_bundledBaseDirectory, "plugins", "gallery-dl.exe"), GalleryDlPath);
    }

    private static void TryCopy(string source, string destination)
    {
        if (File.Exists(destination) || !File.Exists(source))
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination, overwrite: false);
    }

    private async Task DownloadYtDlpAsync(
        IProgress<UpdateProgress>? progress,
        double fromPercent,
        double toPercent,
        string? expectedTag,
        CancellationToken cancellationToken)
    {
        var temp = YtDlpPath + ".download";
        await DownloadFileAsync(YtDlpUrl, temp, "Baixando yt-dlp...", cancellationToken, progress, fromPercent, toPercent)
            .ConfigureAwait(false);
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
        if (File.Exists(YtDlpVersionPath))
            File.Delete(YtDlpVersionPath);
        var version = !string.IsNullOrWhiteSpace(expectedTag) ? expectedTag : ReadInstalledYtDlpVersion();
        if (!string.IsNullOrWhiteSpace(version))
            WriteTrimmedText(YtDlpVersionPath, version);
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
            // Sem o arquivo de hashes, a origem continua sendo o GitHub oficial.
        }

        return null;
    }

    private async Task DownloadFfmpegAsync(
        IProgress<UpdateProgress>? progress,
        double fromPercent,
        double toPercent,
        string? expectedVersion,
        CancellationToken cancellationToken)
    {
        var zipPath = Path.Combine(_pluginDirectory, "ffmpeg-essentials.zip.download");
        try
        {
            await DownloadFileAsync(FfmpegZipUrl, zipPath, "Baixando FFmpeg...", cancellationToken, progress, fromPercent, toPercent)
                .ConfigureAwait(false);
            var expectedHash = await TryReadSingleHashAsync(FfmpegSha256Url, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(expectedHash))
            {
                var actual = Sha256File(zipPath);
                if (!actual.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("O FFmpeg baixado não confere com o SHA-256 oficial.");
            }

            var ffmpegTmp = FfmpegPath + ".download";
            var ffprobeTmp = FfprobePath + ".download";
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                ExtractNamed(zip, "ffmpeg.exe", ffmpegTmp);
                ExtractNamed(zip, "ffprobe.exe", ffprobeTmp);
            }

            if (!File.Exists(ffmpegTmp) || !File.Exists(ffprobeTmp))
                throw new InvalidOperationException("O pacote do FFmpeg não contém ffmpeg.exe e ffprobe.exe.");

            File.Move(ffmpegTmp, FfmpegPath, overwrite: true);
            File.Move(ffprobeTmp, FfprobePath, overwrite: true);

            var version = !string.IsNullOrWhiteSpace(expectedVersion)
                ? expectedVersion
                : ParseFfmpegVersion(RunVersionCommand(FfmpegPath, "-version"));
            if (!string.IsNullOrWhiteSpace(version))
                WriteTrimmedText(FfmpegVersionPath, version);
        }
        finally
        {
            TryDeleteFile(zipPath);
            TryDeleteFile(FfmpegPath + ".download");
            TryDeleteFile(FfprobePath + ".download");
        }
    }

    private async Task DownloadDenoAsync(
        IProgress<UpdateProgress>? progress,
        double fromPercent,
        double toPercent,
        string? expectedTag,
        CancellationToken cancellationToken)
    {
        var zipPath = Path.Combine(_pluginDirectory, "deno.zip.download");
        try
        {
            await DownloadFileAsync(DenoZipUrl, zipPath, "Baixando Deno...", cancellationToken, progress, fromPercent, toPercent)
                .ConfigureAwait(false);
            var denoTmp = DenoPath + ".download";
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                ExtractNamed(zip, "deno.exe", denoTmp);
            }

            if (!File.Exists(denoTmp))
                throw new InvalidOperationException("O pacote do Deno não contém deno.exe.");

            File.Move(denoTmp, DenoPath, overwrite: true);

            var version = !string.IsNullOrWhiteSpace(expectedTag)
                ? expectedTag
                : ParseDenoVersion(RunVersionCommand(DenoPath, "--version"));
            if (!string.IsNullOrWhiteSpace(version))
                WriteTrimmedText(DenoVersionPath, version);
        }
        finally
        {
            TryDeleteFile(zipPath);
            TryDeleteFile(DenoPath + ".download");
        }
    }

    private async Task DownloadGalleryDlAsync(
        IProgress<UpdateProgress>? progress,
        double fromPercent,
        double toPercent,
        string? expectedTag,
        CancellationToken cancellationToken)
    {
        var temp = GalleryDlPath + ".download";
        try
        {
            await DownloadFileAsync(GalleryDlUrl, temp, "Baixando gallery-dl...", cancellationToken, progress, fromPercent, toPercent)
                .ConfigureAwait(false);
            File.Move(temp, GalleryDlPath, overwrite: true);
            if (File.Exists(GalleryDlVersionPath))
                File.Delete(GalleryDlVersionPath);
            var version = !string.IsNullOrWhiteSpace(expectedTag) ? expectedTag : ReadInstalledGalleryDlVersion();
            if (!string.IsNullOrWhiteSpace(version))
                WriteTrimmedText(GalleryDlVersionPath, version);
        }
        finally
        {
            TryDeleteFile(temp);
        }
    }

    private async Task<string?> TryReadSingleHashAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            var text = (await _http.GetStringAsync(url, cancellationToken).ConfigureAwait(false)).Trim();
            var match = Regex.Match(text, @"^([A-Fa-f0-9]{64})\b");
            return match.Success ? match.Groups[1].Value : null;
        }
        catch
        {
            return null;
        }
    }

    private Dictionary<string, string> LoadEtags()
    {
        if (!File.Exists(ExtractorEtagsPath))
            return new(StringComparer.OrdinalIgnoreCase);
        try
        {
            var json = File.ReadAllText(ExtractorEtagsPath);
            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            return parsed is null
                ? new(StringComparer.OrdinalIgnoreCase)
                : new(parsed, StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    private void SaveEtags(Dictionary<string, string> etags)
    {
        try
        {
            var json = JsonSerializer.Serialize(etags);
            File.WriteAllText(ExtractorEtagsPath, json);
        }
        catch
        {
            // Persistência de ETag é otimização; falhas não impedem o uso.
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignora falha na limpeza de temporários.
        }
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

    private async Task DownloadFileAsync(
        string url,
        string destination,
        string label,
        CancellationToken cancellationToken,
        IProgress<UpdateProgress>? progress = null,
        double fromPercent = 0,
        double toPercent = 0)
    {
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? -1;
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var output = File.Create(destination);
        var buffer = new byte[32 * 1024];
        long readTotal = 0;
        var started = DateTime.UtcNow;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            readTotal += read;
            if (progress is null || total <= 0 || toPercent <= fromPercent)
                continue;
            var ratio = Math.Clamp(readTotal / (double)total, 0, 1);
            var percent = fromPercent + (toPercent - fromPercent) * ratio;
            var elapsed = (DateTime.UtcNow - started).TotalSeconds;
            TimeSpan? eta = null;
            if (elapsed > 0.4 && readTotal > 0)
            {
                var speed = readTotal / elapsed;
                eta = TimeSpan.FromSeconds(Math.Max(0, (total - readTotal) / speed));
            }
            Report(progress, percent, eta, label);
        }
    }

    internal static string Sha256File(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SLTDownloader", AppUpdate.Current.ToString(3)));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
        return client;
    }
}

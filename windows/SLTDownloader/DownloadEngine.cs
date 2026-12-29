using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SLTDownloader;

internal sealed class DownloadEngine
{
    private static readonly Regex AudioCollectionPattern = new(
        @"^https?://(?:open\.spotify\.com/(?:intl-[a-zA-Z-]+/)?(?:embed/)?(?:album|playlist)/[A-Za-z0-9]+|(?:www\.)?deezer\.com/(?:[a-zA-Z]{2}(?:-[a-zA-Z]{2})?/)?(?:album|playlist)/\d+|music\.apple\.com/[a-zA-Z]{2}/album/(?:[^/?#]+/)?\d+(?=[/?#]|$)(?!\?[^#]*\bi=\d+))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly PluginManager _plugins;

    private readonly string _directory;

    public DownloadEngine(PluginManager plugins, string? directory = null)
    {
        _plugins = plugins;
        _directory = directory ?? DefaultOutputDirectory;
    }

    public static string DefaultOutputDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "SLT Downloader");

    public static bool IsAudioCollectionUrl(string url) =>
        !string.IsNullOrWhiteSpace(url) && AudioCollectionPattern.IsMatch(url.Trim());

    public async Task<IReadOnlyList<string>> ExpandCollectionAsync(string url, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo
        {
            FileName = _plugins.YtDlpPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        string[] args =
        [
            "--ignore-config",
            "--flat-playlist",
            "--encoding", "utf-8",
            "--no-warnings",
            "--no-colors",
            "--plugin-dirs", _plugins.ExtractorPluginDirectory,
            "--print", "%(url)s",
            url
        ];
        foreach (var arg in args)
            start.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = start };
        var lines = new List<string>();
        var stderr = new StringBuilder();
        process.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                lines.Add(e.Data.Trim());
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                stderr.AppendLine(e.Data);
        };

        if (!process.Start())
            throw new InvalidOperationException("Não foi possível iniciar o yt-dlp para ler a coleção.");

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await using (cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        }))
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (process.ExitCode != 0 && lines.Count == 0)
        {
            var detail = stderr.ToString().Trim();
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(detail)
                ? "Não foi possível ler as faixas desta coleção."
                : ShortError(detail));
        }

        return lines
            .Where(l => Uri.TryCreate(l, UriKind.Absolute, out var uri) &&
                        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .ToList();
    }

    private static readonly HttpClient ImageHttp = new() { Timeout = TimeSpan.FromSeconds(30) };

    public async Task<string> DumpSingleJsonAsync(string url, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo
        {
            FileName = _plugins.YtDlpPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        string[] args =
        [
            "--ignore-config",
            "--ignore-errors",
            "--dump-single-json",
            "--encoding", "utf-8",
            "--no-warnings",
            "--no-colors",
            "--plugin-dirs", _plugins.ExtractorPluginDirectory,
            "--js-runtimes", "deno:" + _plugins.DenoPath,
            url
        ];
        foreach (var arg in args)
            start.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = start };
        var stdout = new StringBuilder();
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) stdout.AppendLine(e.Data); };
        if (!process.Start())
            return "";
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await using (cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        }))
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return stdout.ToString();
    }

    public async Task<string> DownloadImageAsync(
        DownloadTarget target,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken,
        DownloadSettings? options = null)
    {
        var settings = options ?? new();
        var sourceUrl = target.DirectMediaUrl ?? target.Url;
        Directory.CreateDirectory(_directory);
        var dir = Directory.CreateDirectory(Path.Combine(_directory, ".slt-" + Guid.NewGuid().ToString("N")[..10]));
        try
        {
            progress?.Report(new(10, "Baixando imagem…"));
            HttpResponseMessage? resp = null;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, sourceUrl);
                req.Headers.TryAddWithoutValidation("User-Agent",
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
                resp = await ImageHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
                if (((int)resp.StatusCode is 429 or 502 or 503 or 504) && attempt == 0)
                {
                    var delay = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(3);
                    if (delay > TimeSpan.FromSeconds(10)) delay = TimeSpan.FromSeconds(10);
                    resp.Dispose();
                    progress?.Report(new(10, "Servidor ocupado — tentando novamente…"));
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                    continue;
                }
                break;
            }
            using var finalResp = resp!;
            finalResp.EnsureSuccessStatusCode();
            var rawPath = Path.Combine(dir.FullName, "source.img");
            await using (var input = await finalResp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var output = File.Create(rawPath))
            {
                await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            }

            var format = settings.ImageFormat.ToLowerInvariant();
            if (format is not ("jpg" or "png" or "webp")) format = "jpg";
            var converted = Path.Combine(dir.FullName, "result." + format);
            progress?.Report(new(55, "Processando imagem…"));
            string[] convert = ["-nostdin", "-y", "-i", rawPath, .. settings.ConvertArgs(DownloadMode.Image), converted];
            await RunAsync(_plugins.FfmpegPath, convert, dir.FullName, progress, cancellationToken, "Convertendo imagem")
                .ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            var title = SiteTitle.Original(target.SuggestedTitle ?? "", "image", target.PlaylistIndex?.ToString() ?? "1");
            progress?.Report(new(100, "Salvando imagem…"));
            return SiteTitle.Save(converted, _directory, title, format);
        }
        finally
        {
            try { dir.Delete(recursive: true); } catch (IOException) { }
        }
    }

    public async Task<CarouselInspection> InspectCarouselAsync(string url, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo
        {
            FileName = _plugins.YtDlpPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        string[] args =
        [
            "--ignore-config",
            "--ignore-errors",
            "--dump-single-json",
            "--encoding", "utf-8",
            "--no-warnings",
            "--no-colors",
            "--plugin-dirs", _plugins.ExtractorPluginDirectory,
            "--js-runtimes", "deno:" + _plugins.DenoPath,
            url
        ];
        foreach (var arg in args)
            start.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = start };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
                stdout.AppendLine(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                stderr.AppendLine(e.Data);
        };

        if (!process.Start())
            throw new InvalidOperationException("Não foi possível iniciar o yt-dlp para analisar o post.");

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await using (cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        }))
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var inspection = MediaCarousel.ParseDumpJson(stdout.ToString());
        if (inspection.IsMultiItem && inspection.Entries.Count == 0)
        {
            var err = stderr.ToString().Trim();
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(err)
                ? "Nenhum vídeo encontrado neste carrossel ou story (apenas imagens)."
                : ShortError(err));
        }
        return inspection;
    }

    public async Task<string> DownloadAsync(
        string url,
        DownloadMode mode,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken,
        DownloadSettings? options = null,
        int? playlistIndex = null)
    {
        var settings = options ?? new();
        Directory.CreateDirectory(_directory);
        // A pasta isolada impede que uma conversão reutilize a saída de outra qualidade.
        var dir = Directory.CreateDirectory(Path.Combine(_directory, ".slt-" + Guid.NewGuid().ToString("N")[..10]));
        try
        {
            var args = YtDlpArgs.Build(mode, url, dir.FullName, _plugins.RootDirectory, settings, playlistIndex);
            try
            {
                await RunAsync(_plugins.YtDlpPath, args, dir.FullName, progress, cancellationToken);
            }
            catch (InvalidOperationException ex) when (IsTransientError(ex.Message))
            {
                progress?.Report(new(0, "Servidor ocupado — tentando novamente…"));
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);
                await RunAsync(_plugins.YtDlpPath, args, dir.FullName, progress, cancellationToken);
            }
            var file = dir.GetFiles().SingleOrDefault(f => MediaFiles.IsMedia(f.Name))?.FullName
                ?? throw new InvalidOperationException("O arquivo baixado não foi encontrado.");
            var metadata = await File.ReadAllTextAsync(Path.Combine(dir.FullName, "title.json"), cancellationToken);
            var fields = JsonSerializer.Deserialize<string[]>(metadata);
            var title = fields is [var text, var extractor, var id]
                ? SiteTitle.Original(text, extractor, id) : throw new InvalidDataException("Título indisponível.");
            var format = mode == DownloadMode.Audio ? settings.AudioFormat : settings.VideoFormat;
            if (mode == DownloadMode.Audio || settings.Resolution > 0)
            {
                var output = Path.Combine(dir.FullName, "result." + format);
                var stage = mode == DownloadMode.Audio && settings.Normalize ? "Normalizando áudio" : "Convertendo";
                progress?.Report(new(0, stage + "…"));
                string[] convert = ["-nostdin", "-i", file, .. settings.ConvertArgs(mode), "-progress", "pipe:1", output];
                await RunAsync(_plugins.FfmpegPath, convert, dir.FullName, progress, cancellationToken, stage);
                file = output;
            }
            cancellationToken.ThrowIfCancellationRequested();
            return SiteTitle.Save(file, _directory, title, format);
        }
        finally
        {
            try { dir.Delete(recursive: true); } catch (IOException) { }
        }
    }

    private static async Task RunAsync(string executable, IEnumerable<string> args, string directory,
        IProgress<DownloadProgress>? progress, CancellationToken cancellationToken, string? stage = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in args)
            start.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        var stderr = new StringBuilder();
        var tracker = new ProgressTracker(stage);
        process.OutputDataReceived += (_, e) => tracker.Report(e.Data, progress);
        process.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data))
                return;
            stderr.AppendLine(e.Data);
            tracker.Report(e.Data, progress);
        };

        if (!process.Start())
            throw new InvalidOperationException("Não foi possível iniciar o processo.");

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await using (cancellationToken.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch
            {
                // O processo pode ter terminado entre a checagem e o Kill.
            }
        }))
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
        }

        if (cancellationToken.IsCancellationRequested)
            throw new OperationCanceledException(cancellationToken);

        if (process.ExitCode != 0)
        {
            var detail = stderr.ToString().Trim();
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(detail)
                ? "O download falhou. Confira o link e tente de novo."
                : ShortError(detail));
        }
    }

    internal static bool IsTransientError(string detail) =>
        detail.Contains("429", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("Too Many Requests", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("limitou temporariamente", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("timed out", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("Connection reset", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("HTTP Error 502", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("HTTP Error 503", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("HTTP Error 504", StringComparison.OrdinalIgnoreCase) ||
        detail.Contains("Temporary failure", StringComparison.OrdinalIgnoreCase);

    internal static string ShortError(string detail)
    {
        if (detail.Contains("429", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("Too Many Requests", StringComparison.OrdinalIgnoreCase))
            return "O site limitou temporariamente as requisições (429). Aguarde alguns instantes e tente novamente, ou cole o link direto da mídia.";
        if (detail.Contains("No video formats found", StringComparison.OrdinalIgnoreCase))
            return "Nenhum vídeo encontrado neste link (o post ou story pode conter apenas imagens).";
        if (detail.Contains("login required", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("logged-in", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("You need to log in", StringComparison.OrdinalIgnoreCase))
            return "Este story ou post exige login na rede social ou não está público.";
        var lines = detail.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var useful = lines.LastOrDefault(l =>
            l.Contains("ERROR", StringComparison.OrdinalIgnoreCase) ||
            l.Contains("Unsupported", StringComparison.OrdinalIgnoreCase) ||
            l.Contains("Private video", StringComparison.OrdinalIgnoreCase) ||
            l.Contains("Sign in", StringComparison.OrdinalIgnoreCase)) ?? lines.Last();
        return useful.Length > 280 ? useful[..280] + "…" : useful;
    }
}

internal readonly record struct DownloadProgress(double Percent, string Message);

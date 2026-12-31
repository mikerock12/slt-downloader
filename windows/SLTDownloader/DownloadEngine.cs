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
    private readonly CookieStore? _cookies;

    public DownloadEngine(PluginManager plugins, string? directory = null, CookieStore? cookies = null)
    {
        _plugins = plugins;
        _directory = directory ?? DefaultOutputDirectory;
        _cookies = cookies;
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

        var args = new List<string> { "--ignore-config" };
        if (_cookies is not null)
            args.AddRange(_cookies.BuildYtDlpAuthArgs());
        args.AddRange([
            "--flat-playlist",
            "--encoding", "utf-8",
            "--no-warnings",
            "--no-colors",
            "--plugin-dirs", _plugins.ExtractorPluginDirectory,
            "--print", "%(url)s",
            url
        ]);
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

    private static readonly HttpClient ImageHttp = new() { Timeout = TimeSpan.FromSeconds(45) };

    public async Task<string> DumpGalleryDlJsonAsync(string url, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_plugins.GalleryDlReady)
            return "";

        var start = new ProcessStartInfo
        {
            FileName = _plugins.GalleryDlPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        var args = new List<string>
        {
            "--no-download",
            "--dump-json",
            "--range", "1-50",
            "--retries", "3"
        };
        if (_cookies is not null)
            args.AddRange(_cookies.BuildGalleryDlAuthArgs());
        args.Add(url);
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

        var args = new List<string> { "--ignore-config" };
        if (_cookies is not null)
            args.AddRange(_cookies.BuildYtDlpAuthArgs());
        args.AddRange([
            "--ignore-errors",
            "--dump-single-json",
            "--encoding", "utf-8",
            "--no-warnings",
            "--no-colors",
            "--plugin-dirs", _plugins.ExtractorPluginDirectory,
            "--js-runtimes", "deno:" + _plugins.DenoPath,
            url
        ]);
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
                AttachCookies(req, sourceUrl);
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

        var args = new List<string> { "--ignore-config" };
        if (_cookies is not null)
            args.AddRange(_cookies.BuildYtDlpAuthArgs());
        args.AddRange([
            "--ignore-errors",
            "--dump-single-json",
            "--encoding", "utf-8",
            "--no-warnings",
            "--no-colors",
            "--plugin-dirs", _plugins.ExtractorPluginDirectory,
            "--js-runtimes", "deno:" + _plugins.DenoPath,
            url
        ]);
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
        if (inspection.Entries.Count == 0 && _plugins.GalleryDlReady)
        {
            var gdlJson = await DumpGalleryDlJsonAsync(url, cancellationToken).ConfigureAwait(false);
            var gdlResult = GalleryDlParser.ParseDumpJson(gdlJson);
            var gdlVideos = GalleryDlParser.FilterByMode(gdlResult, DownloadMode.Video);
            if (gdlVideos.Count > 0)
            {
                return new CarouselInspection(
                    IsMultiItem: true,
                    CollectionTitle: gdlVideos[0].Title,
                    TotalEntries: gdlVideos.Count,
                    SkippedNonVideoCount: 0,
                    Entries: gdlVideos,
                    CanonicalUrl: url);
            }
        }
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
        int? playlistIndex = null,
        string? directMediaUrl = null,
        string? suggestedTitle = null)
    {
        var settings = options ?? new();
        Directory.CreateDirectory(_directory);
        // A pasta isolada impede que uma conversão reutilize a saída de outra qualidade.
        var dir = Directory.CreateDirectory(Path.Combine(_directory, ".slt-" + Guid.NewGuid().ToString("N")[..10]));
        try
        {
            if (!string.IsNullOrWhiteSpace(directMediaUrl))
            {
                return await DownloadDirectMediaAsync(directMediaUrl, suggestedTitle ?? "media", mode, settings, dir, progress, cancellationToken)
                    .ConfigureAwait(false);
            }

            var args = YtDlpArgs.Build(mode, url, dir.FullName, _plugins.RootDirectory, settings, playlistIndex, _cookies);
            try
            {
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
            }
            catch (InvalidOperationException) when (_plugins.GalleryDlReady && !cancellationToken.IsCancellationRequested)
            {
                progress?.Report(new(5, "Tentando extrator alternativo (gallery-dl)…"));
                var gdlJson = await DumpGalleryDlJsonAsync(url, cancellationToken).ConfigureAwait(false);
                var gdlResult = GalleryDlParser.ParseDumpJson(gdlJson);
                var gdlMedia = GalleryDlParser.FilterByMode(gdlResult, mode);
                var picked = playlistIndex is int idx && idx >= 1 && idx <= gdlMedia.Count
                    ? gdlMedia[idx - 1]
                    : gdlMedia.FirstOrDefault();
                if (picked?.DirectMediaUrl is { Length: > 0 } fallbackUrl)
                {
                    return await DownloadDirectMediaAsync(fallbackUrl, picked.Title, mode, settings, dir, progress, cancellationToken)
                        .ConfigureAwait(false);
                }
                throw;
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

    private async Task<string> DownloadDirectMediaAsync(
        string mediaUrl,
        string suggestedTitle,
        DownloadMode mode,
        DownloadSettings settings,
        DirectoryInfo dir,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(new(10, "Baixando mídia…"));
        HttpResponseMessage? resp = null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, mediaUrl);
            req.Headers.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            AttachCookies(req, mediaUrl);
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
        var rawExt = Path.GetExtension(new Uri(mediaUrl).AbsolutePath).TrimStart('.');
        if (string.IsNullOrWhiteSpace(rawExt) || rawExt.Length > 5)
            rawExt = mode == DownloadMode.Audio ? "m4a" : "mp4";
        var rawPath = Path.Combine(dir.FullName, "source." + rawExt);
        await using (var input = await finalResp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        await using (var output = File.Create(rawPath))
        {
            await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
        }

        var format = mode == DownloadMode.Audio ? settings.AudioFormat : settings.VideoFormat;
        var file = rawPath;
        if (mode == DownloadMode.Audio || settings.Resolution > 0 || !rawExt.Equals(format, StringComparison.OrdinalIgnoreCase))
        {
            var converted = Path.Combine(dir.FullName, "result." + format);
            var stage = mode == DownloadMode.Audio && settings.Normalize ? "Normalizando áudio" : "Convertendo";
            progress?.Report(new(60, stage + "…"));
            string[] convert = mode == DownloadMode.Video && settings.Resolution == 0
                ? ["-nostdin", "-y", "-i", rawPath, "-c", "copy", converted]
                : ["-nostdin", "-y", "-i", rawPath, .. settings.ConvertArgs(mode), "-progress", "pipe:1", converted];
            await RunAsync(_plugins.FfmpegPath, convert, dir.FullName, progress, cancellationToken, stage)
                .ConfigureAwait(false);
            file = converted;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var title = SiteTitle.Original(suggestedTitle, "gallery-dl", "1");
        progress?.Report(new(100, "Salvando arquivo…"));
        return SiteTitle.Save(file, _directory, title, format);
    }

    private void AttachCookies(HttpRequestMessage req, string url)
    {
        if (_cookies is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return;
        var header = _cookies.BuildCookieHeaderForUri(uri);
        if (!string.IsNullOrWhiteSpace(header))
            req.Headers.TryAddWithoutValidation("Cookie", header);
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
            detail.Contains("You need to log in", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("empty media response", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("401 Unauthorized", StringComparison.OrdinalIgnoreCase))
            return "Este post, story ou perfil exige login na rede social. Clique em Contas para conectar sua conta e tente novamente.";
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

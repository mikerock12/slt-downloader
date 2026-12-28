using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace SLTDownloader;

internal sealed class DownloadEngine
{
    private readonly PluginManager _plugins;

    private readonly string _directory;

    public DownloadEngine(PluginManager plugins, string? directory = null)
    {
        _plugins = plugins;
        _directory = directory ?? DefaultOutputDirectory;
    }

    public static string DefaultOutputDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "SLT Downloader");

    public async Task<string> DownloadAsync(
        string url,
        DownloadMode mode,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken,
        DownloadSettings? options = null)
    {
        var settings = options ?? new();
        Directory.CreateDirectory(_directory);
        // A pasta isolada impede que uma conversão reutilize a saída de outra qualidade.
        var dir = Directory.CreateDirectory(Path.Combine(_directory, ".slt-" + Guid.NewGuid().ToString("N")[..10]));
        try
        {
            var args = YtDlpArgs.Build(mode, url, dir.FullName, PluginManager.PluginDirectory, settings);
            await RunAsync(_plugins.YtDlpPath, args, dir.FullName, progress, cancellationToken);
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

    private static string ShortError(string detail)
    {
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

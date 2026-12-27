using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SLTDownloader;

internal sealed class DownloadEngine
{
    private static readonly Regex Percent = new(@"(\d{1,3}(?:\.\d+)?)%", RegexOptions.Compiled);
    private readonly PluginManager _plugins;

    public DownloadEngine(PluginManager plugins)
    {
        _plugins = plugins;
    }

    public static string DefaultOutputDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "SLT Downloader");

    public async Task<string> DownloadAsync(
        string url,
        DownloadMode mode,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(DefaultOutputDirectory);
        var before = Snapshot(DefaultOutputDirectory);

        var start = new ProcessStartInfo
        {
            FileName = _plugins.YtDlpPath,
            WorkingDirectory = DefaultOutputDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in YtDlpArgs.Build(mode, url, DefaultOutputDirectory, PluginManager.PluginDirectory))
            start.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        var stderr = new StringBuilder();
        process.OutputDataReceived += (_, e) => ReportLine(e.Data, progress);
        process.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data))
                return;
            stderr.AppendLine(e.Data);
            ReportLine(e.Data, progress);
        };

        if (!process.Start())
            throw new InvalidOperationException("Não foi possível iniciar o yt-dlp.");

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
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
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

        var created = Snapshot(DefaultOutputDirectory).Except(before, StringComparer.OrdinalIgnoreCase).ToList();
        var newest = created
            .Select(path => new FileInfo(path))
            .Where(f => f.Exists)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .FirstOrDefault();

        progress?.Report(new DownloadProgress(100, "Download concluído."));
        return newest?.FullName ?? DefaultOutputDirectory;
    }

    private static HashSet<string> Snapshot(string directory) =>
        Directory.Exists(directory)
            ? Directory.GetFiles(directory).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private static void ReportLine(string? line, IProgress<DownloadProgress>? progress)
    {
        if (string.IsNullOrWhiteSpace(line) || progress is null)
            return;

        var match = Percent.Match(line);
        if (match.Success &&
            double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            progress.Report(new DownloadProgress(Math.Clamp(value, 0, 100), line.Trim()));
            return;
        }

        if (line.Contains("[Merger]", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("[ExtractAudio]", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Destination", StringComparison.OrdinalIgnoreCase))
        {
            progress.Report(new DownloadProgress(-1, line.Trim()));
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

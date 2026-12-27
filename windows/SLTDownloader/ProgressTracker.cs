using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SLTDownloader;

internal sealed class ProgressTracker(string? stage)
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _duration;

    public void Report(string? line, IProgress<DownloadProgress>? target)
    {
        if (line is null || target is null) return;
        if (stage is null)
        {
            if (line.StartsWith("[Merger]") || line.StartsWith("[VideoRemuxer]"))
                target.Report(new(-1, "Finalizando vídeo…"));
            if (!line.StartsWith("[download]")) return;
            var match = Regex.Match(line, @"^\[download\]\s+([\d.]+)%");
            if (!double.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var percent)) return;
            var eta = Regex.Match(line, @"ETA\s+([\d:]+)");
            target.Report(new(percent, $"{percent:0.#}% · tempo restante " + (eta.Success ? eta.Groups[1].Value : "em cálculo")));
            return;
        }
        var duration = Regex.Match(line, @"Duration: (\d+:\d+:\d+\.\d+)");
        if (TimeSpan.TryParse(duration.Groups[1].Value, CultureInfo.InvariantCulture, out var time))
            _duration = time.TotalSeconds;
        if (_duration <= 0 || !line.StartsWith("out_time_us=") || !long.TryParse(line[12..], out var us) || us <= 0) return;
        var fraction = Math.Min(1, us / 1e6 / _duration);
        var seconds = Math.Ceiling(_clock.Elapsed.TotalSeconds * (1 - fraction) / fraction);
        target.Report(new(100 * fraction, $"{stage} · {fraction * 100:0}% · tempo restante {seconds:0} s"));
    }
}

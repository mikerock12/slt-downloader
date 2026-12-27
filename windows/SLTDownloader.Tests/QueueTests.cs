using SLTDownloader;
using Xunit;

namespace SLTDownloader.Tests;

public class QueueTests
{
    [Fact]
    public void ListaMantemOrdemRepeticoesEIgnoraInvalidos()
    {
        var (links, invalid) = LinkList.Parse(["\uFEFF# título", " ", "www.example.com/a ftp://a.org/",
            "https://example.com/b # nota", "www.example.com/a"]);
        Assert.Equal(["https://www.example.com/a", "https://example.com/b", "https://www.example.com/a"], links);
        Assert.Equal(1, invalid);
    }

    [Fact]
    public void AltaUsaMp3Estereo48K320ComNormalizacaoOpcional()
    {
        var settings = new DownloadSettings();
        var args = settings.ConvertArgs(DownloadMode.Audio).ToArray();
        Assert.Equal(["-vn", "-c:a", "libmp3lame", "-b:a", "320k", "-ar", "48000", "-ac", "2"], args);
        Assert.Contains("loudnorm=I=-16:TP=-1.5:LRA=11", (settings with { Normalize = true }).ConvertArgs(DownloadMode.Audio));
        Assert.DoesNotContain("-af", (settings with { Normalize = true }).ConvertArgs(DownloadMode.Video));
    }

    [Theory]
    [InlineData(360)]
    [InlineData(720)]
    public void LimitaVideoMesmoComFonteUnica(int resolution)
    {
        var settings = new DownloadSettings(VideoFormat: "mkv", Resolution: resolution);
        var args = YtDlpArgs.Build(DownloadMode.Video, "https://example.org/a", "out", "plugins", settings);
        Assert.Contains($"res:{resolution},fps,hdr,br,vbr,abr", args);
        Assert.Contains("mkv", args);
        Assert.Contains(settings.ConvertArgs(DownloadMode.Video), a => a.Contains($"min(ih,{resolution})"));
    }

    [Fact]
    public void MostraPorcentagemETempo()
    {
        var capture = new Capture();
        new ProgressTracker(null).Report("[download]  32.5% of 100MiB at 3MiB/s ETA 00:22", capture);
        Assert.Equal(32.5, capture.Last.Percent);
        Assert.Contains("00:22", capture.Last.Message);
        var converter = new ProgressTracker("Convertendo");
        converter.Report("Duration: 00:00:06.00", capture);
        converter.Report("out_time_us=3000000", capture);
        Assert.Equal(50, capture.Last.Percent);
    }

    private sealed class Capture : IProgress<DownloadProgress>
    {
        public DownloadProgress Last { get; private set; }
        public void Report(DownloadProgress value) => Last = value;
    }
}

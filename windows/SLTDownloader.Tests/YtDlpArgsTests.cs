using SLTDownloader;
using Xunit;

namespace SLTDownloader.Tests;

public class YtDlpArgsTests
{
    [Fact]
    public void VideoPedeMelhorQualidadeEJuntaEmMp4()
    {
        var args = YtDlpArgs.Build(DownloadMode.Video, "https://example.com/v", @"C:\Downloads", @"C:\plugins");
        Assert.Contains("-f", args);
        Assert.Contains("bv*+ba/b", args);
        Assert.Contains("-S", args);
        Assert.Contains("res,fps,hdr,br,vbr,abr", args);
        Assert.Contains("--merge-output-format", args);
        Assert.Contains("mp4", args);
        Assert.Contains("--remux-video", args);
        Assert.Contains("--no-playlist", args);
        Assert.Contains("--plugin-dirs", args);
        Assert.Contains(@"C:\plugins\yt-dlp-plugins", args);
        Assert.Contains("--js-runtimes", args);
        Assert.Contains(@"deno:C:\plugins\deno.exe", args);
        Assert.Equal("https://example.com/v", args[^1]);
    }

    [Fact]
    public void AudioExtraiAMelhorFaixaSemRecodificarParaQualidadeBaixa()
    {
        var args = YtDlpArgs.Build(DownloadMode.Audio, "https://example.com/v", @"C:\Downloads", @"C:\plugins");
        Assert.Contains("ba/b", args);
        Assert.Contains("abr,asr,br", args);
        Assert.Contains("-x", args);
        Assert.Contains("--audio-quality", args);
        Assert.Contains("0", args);
        Assert.DoesNotContain("--merge-output-format", args);
        Assert.DoesNotContain("--audio-format", args);
    }
}

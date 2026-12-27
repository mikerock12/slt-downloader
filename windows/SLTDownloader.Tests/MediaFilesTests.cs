using SLTDownloader;
using Xunit;

namespace SLTDownloader.Tests;

public class MediaFilesTests
{
    [Fact]
    public void ReconheceVideoEAudioBaixados()
    {
        Assert.True(MediaFiles.IsMedia(@"C:\Downloads\clipe.mp4"));
        Assert.True(MediaFiles.IsMedia(@"C:\Downloads\faixa.m4a"));
        Assert.False(MediaFiles.IsMedia(@"C:\Downloads\SLT Downloader"));
        Assert.False(MediaFiles.IsMedia(@"C:\Downloads\video.mp4.part"));
    }
}

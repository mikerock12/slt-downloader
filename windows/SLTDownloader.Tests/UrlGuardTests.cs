using SLTDownloader;
using Xunit;

namespace SLTDownloader.Tests;

public class UrlGuardTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=jNQXAC9IVRw")]
    [InlineData("https://www.instagram.com/reel/AAAAAAAAAAA/")]
    [InlineData("https://www.facebook.com/watch/?v=123")]
    [InlineData("https://x.com/user/status/1")]
    [InlineData("https://www.threads.net/@user/post/abc")]
    [InlineData("https://www.tiktok.com/@user/video/1")]
    [InlineData("https://www.kwai.com/")]
    [InlineData("www.youtube.com/watch?v=abc")]
    public void AceitaLinksPublicos(string raw)
    {
        Assert.True(UrlGuard.TryNormalize(raw, out var url, out var error), error);
        Assert.StartsWith("https://", url);
    }

    [Theory]
    [InlineData("")]
    [InlineData("não é um link")]
    [InlineData("ftp://example.com/video")]
    [InlineData("http://localhost/video")]
    public void RecusaLinksInvalidos(string raw)
    {
        Assert.False(UrlGuard.TryNormalize(raw, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}

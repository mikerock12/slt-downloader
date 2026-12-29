using System.Net;
using System.Text.Json;
using SLTDownloader;
using Xunit;

namespace SLTDownloader.Tests;

public class ShareAndImageTests
{
    [Theory]
    [InlineData("https://www.instagram.com/share/Fd3DBMUit", true)]
    [InlineData("https://share.google/UYDpBMBMJKxJBatpJ", true)]
    [InlineData("https://www.google.com/url?q=https%3A%2F%2Fyoutu.be%2FdQw4w9WgXcQ", true)]
    [InlineData("https://l.instagram.com/?u=https%3A%2F%2Fexample.com%2Fv", true)]
    [InlineData("https://instagr.am/p/DhhHVi0gl2E/", true)]
    [InlineData("https://vm.tiktok.com/ZM123456/", true)]
    [InlineData("https://fb.watch/abc123/", true)]
    [InlineData("https://www.instagram.com/p/DhhHVi0gl2E/", false)]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", false)]
    public void IdentificaLinksShareECurtosParaResolucao(string url, bool expected)
    {
        Assert.Equal(expected, UrlResolver.NeedsResolution(url));
    }

    [Fact]
    public async Task ResolveShareGoogleSemFazerGetNaBuscaDoGoogle()
    {
        var searchRequested = false;
        var handler = new FakeRedirectHandler(req =>
        {
            var u = req.RequestUri!.ToString();
            if (u == "https://share.google/UYDpBMBMJKxJBatpJ")
            {
                var r = new HttpResponseMessage(HttpStatusCode.Found);
                r.Headers.Location = new Uri("https://www.google.com/share.google?q=UYDpBMBMJKxJBatpJ");
                return r;
            }
            if (u == "https://www.google.com/share.google?q=UYDpBMBMJKxJBatpJ")
            {
                var r = new HttpResponseMessage(HttpStatusCode.MovedPermanently);
                r.Headers.Location = new Uri("https://www.google.com/search?q=barao+vermelho&ibp=video&shmd=abc");
                return r;
            }
            if (u.Contains("/search"))
                searchRequested = true;
            return new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        });

        using var client = new HttpClient(handler);
        var resolved = await UrlResolver.ResolveAsync("https://share.google/UYDpBMBMJKxJBatpJ", CancellationToken.None, client);
        Assert.False(searchRequested);
        Assert.Equal("https://www.google.com/search?q=barao+vermelho&ibp=video&shmd=abc", resolved);
    }

    [Fact]
    public void DesembrulhaLinksGoogleUrlImgresELInstagram()
    {
        Assert.Equal(
            "https://youtu.be/dQw4w9WgXcQ",
            UrlResolver.UnwrapRedirectWrapper("https://www.google.com/url?q=https%3A%2F%2Fyoutu.be%2FdQw4w9WgXcQ&sa=U"));
        Assert.Equal(
            "https://cdn.example.com/foto.jpg",
            UrlResolver.UnwrapRedirectWrapper("https://www.google.com/imgres?imgurl=https%3A%2F%2Fcdn.example.com%2Ffoto.jpg&imgrefurl=https%3A%2F%2Fexample.com"));
        Assert.Equal(
            "https://example.com/post",
            UrlResolver.UnwrapRedirectWrapper("https://l.instagram.com/?u=https%3A%2F%2Fexample.com%2Fpost"));
    }

    [Fact]
    public void TraduzEDetectaErro429ComoTransitorio()
    {
        const string err = "ERROR: [generic] UYDp: Unable to download webpage: HTTP Error 429: Too Many Requests";
        Assert.True(DownloadEngine.IsTransientError(err));
        Assert.Contains("429", DownloadEngine.ShortError(err));
        Assert.Contains("limitou temporariamente", DownloadEngine.ShortError(err));

        var args = YtDlpArgs.Build(DownloadMode.Video, "https://example.com/v", @"C:\Out", @"C:\Plugins");
        Assert.Contains("--retries", args);
        Assert.Contains("--retry-sleep", args);
    }

    [Fact]
    public async Task ConverteLinkShareDoInstagramParaPostCanonico()
    {
        var handler = new FakeRedirectHandler(req =>
        {
            if (req.RequestUri!.ToString() == "https://www.instagram.com/share/Fd3DBMUit")
            {
                var r = new HttpResponseMessage(HttpStatusCode.Found);
                r.Headers.Location = new Uri("https://www.instagram.com/p/DhhHVi0gl2E/?img_index=3&bqrl=xyz");
                return r;
            }
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        using var client = new HttpClient(handler);
        var resolved = await UrlResolver.ResolveAsync("https://www.instagram.com/share/Fd3DBMUit", CancellationToken.None, client);
        Assert.Equal("https://www.instagram.com/p/DhhHVi0gl2E/", resolved);
    }

    [Fact]
    public void ExtraiImagensDeCarrosselDoEmbedInstagram()
    {
        var inner = JsonSerializer.Serialize(new
        {
            gql_data = new
            {
                shortcode_media = new
                {
                    owner = new { username = "nbabrasil" },
                    edge_sidecar_to_children = new
                    {
                        edges = new object[]
                        {
                            new { node = new { shortcode = "DhhHShFggcO", is_video = false, display_url = "https://cdn.example/1.jpg", dimensions = new { width = 1080, height = 1350 } } },
                            new { node = new { shortcode = "DhhHSgnA_DE", is_video = true, display_url = "https://cdn.example/2.jpg", dimensions = new { width = 720, height = 900 } } }
                        }
                    }
                }
            }
        });
        var encoded = JsonSerializer.Serialize(inner);
        var html = $"<html><script>{{\"contextJSON\":{encoded}}}</script></html>";

        var items = ImageExtractor.ParseInstagramEmbedHtml(html, "DhhHVi0gl2E");

        Assert.Equal(2, items.Count);
        Assert.True(items[0].IsImage);
        Assert.Equal("https://cdn.example/1.jpg", items[0].DirectMediaUrl);
        Assert.Equal("Foto · Item 1 de 2 · 1080×1350", items[0].Summary);
        Assert.Equal("Capa do vídeo · Item 2 de 2 · 720×900", items[1].Summary);
    }

    [Fact]
    public void ExtraiImagensDeFxTwitterEBluesky()
    {
        const string fx = """{"tweet":{"author":{"screen_name":"nasa"},"media":{"photos":[{"url":"https://pbs.twimg.com/a.jpg","width":1920,"height":1080}]}}}""";
        var tw = ImageExtractor.ParseFxTwitterJson(fx, "123");
        Assert.Single(tw);
        Assert.Equal("https://pbs.twimg.com/a.jpg", tw[0].DirectMediaUrl);
        Assert.Equal("Post de nasa", tw[0].Title);

        const string bsky = """{"thread":{"post":{"author":{"handle":"user.bsky.social"},"embed":{"images":[{"fullsize":"https://cdn.bsky.app/1.jpeg","aspectRatio":{"width":1200,"height":800}}]}}}}""";
        var bs = ImageExtractor.ParseBlueskyThreadJson(bsky, "abc");
        Assert.Single(bs);
        Assert.Equal("https://cdn.bsky.app/1.jpeg", bs[0].DirectMediaUrl);
    }

    [Fact]
    public void GeraArgumentosDeConversaoParaJpgPngEWebp()
    {
        var jpg = new DownloadSettings(ImageFormat: "jpg", ImageResolution: 1080, ImageQuality: 92).ConvertArgs(DownloadMode.Image).ToList();
        Assert.Contains("-vf", jpg);
        Assert.Contains("mjpeg", jpg);
        Assert.Contains("-q:v", jpg);
        Assert.Contains("2", jpg);

        var png = new DownloadSettings(ImageFormat: "png", ImageResolution: 0, ImageQuality: 100).ConvertArgs(DownloadMode.Image).ToList();
        Assert.DoesNotContain("-vf", png);
        Assert.Contains("png", png);

        var webp = new DownloadSettings(ImageFormat: "webp", ImageResolution: 720, ImageQuality: 85).ConvertArgs(DownloadMode.Image).ToList();
        Assert.Contains("libwebp", webp);
        Assert.Contains("85", webp);
    }

    [Theory]
    [InlineData("foto.jpg", true)]
    [InlineData("foto.png", true)]
    [InlineData("foto.webp", true)]
    public void ReconheceFormatosDeImagemEmMediaFiles(string fileName, bool expected)
    {
        Assert.Equal(expected, MediaFiles.IsMedia(fileName));
    }

    private sealed class FakeRedirectHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}

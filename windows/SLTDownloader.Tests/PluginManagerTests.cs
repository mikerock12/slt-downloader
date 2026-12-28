using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using SLTDownloader;
using Xunit;

namespace SLTDownloader.Tests;

public class PluginManagerTests
{
    [Theory]
    [InlineData("https://github.com/yt-dlp/yt-dlp/releases/tag/2026.12.12", "2026.12.12")]
    [InlineData("https://github.com/denoland/deno/releases/tag/v2.9.10", "v2.9.10")]
    [InlineData("https://github.com/yt-dlp/yt-dlp/releases/latest", null)]
    public void ExtraiTagDaUrlDeRelease(string url, string? expected)
    {
        Assert.Equal(expected, PluginManager.ParseTagFromReleaseUrl(url));
    }

    [Theory]
    [InlineData("ffmpeg version 9.1-essentials_build-www.gyan.dev Copyright (c) 2000-2026", "9.1")]
    [InlineData("ffmpeg version n8.0.1-12-gabc", "8.0.1")]
    [InlineData("invalid output", null)]
    public void ExtraiVersaoDoFfmpeg(string output, string? expected)
    {
        Assert.Equal(expected, PluginManager.ParseFfmpegVersion(output));
    }

    [Theory]
    [InlineData("deno 2.9.10 (stable, release, x86_64-pc-windows-msvc)", "v2.9.10")]
    [InlineData("deno v2.5.0", "v2.5.0")]
    [InlineData("not deno", null)]
    public void ExtraiVersaoDoDeno(string output, string? expected)
    {
        Assert.Equal(expected, PluginManager.ParseDenoVersion(output));
    }

    [Fact]
    public void ValidaScriptDeExtratorERejeitaHtml()
    {
        var valid = "from yt_dlp.extractor.common import InfoExtractor\n" +
                    "class DemoIE(InfoExtractor):\n    _VALID_URL = r'https?://example\\.com/(?P<id>\\d+)'\n    pass\n";
        Assert.True(PluginManager.IsValidExtractorScript(valid));
        Assert.False(PluginManager.IsValidExtractorScript("<!DOCTYPE html><html><body>InfoExtractor error</body></html>"));
        Assert.False(PluginManager.IsValidExtractorScript("short"));
    }

    [Theory]
    [InlineData("https://open.spotify.com/playlist/37i9dQZF1DXcBWIGoYBM5M", true)]
    [InlineData("https://open.spotify.com/intl-pt/album/2noRn2Aes5aoNVsU6iWThc", true)]
    [InlineData("https://www.deezer.com/br/album/302127", true)]
    [InlineData("https://www.deezer.com/playlist/908622995", true)]
    [InlineData("https://music.apple.com/us/album/discovery/697194953", true)]
    [InlineData("https://music.apple.com/us/album/discovery/697194953?i=697195787", false)]
    [InlineData("https://open.spotify.com/track/4cOdK2wGLETKBW3PvgPWqT", false)]
    [InlineData("https://www.deezer.com/track/3135556", false)]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", false)]
    public void IdentificaColecoesDeStreamingDeAudio(string url, bool expected)
    {
        Assert.Equal(expected, DownloadEngine.IsAudioCollectionUrl(url));
    }

    [Fact]
    public async Task AtualizaTodosOsPluginsEUsaEtagNaSegundaAbertura()
    {
        var root = Path.Combine(Path.GetTempPath(), "slt-plugin-test-" + Guid.NewGuid().ToString("N")[..8]);
        var pluginDir = Path.Combine(root, "plugins");
        var bundledDir = Path.Combine(root, "bundled");
        Directory.CreateDirectory(pluginDir);
        Directory.CreateDirectory(bundledDir);
        try
        {
            var ytdlpBytes = Encoding.UTF8.GetBytes("yt-dlp-v2-binary");
            var ytdlpHash = Convert.ToHexString(SHA256.HashData(ytdlpBytes)).ToLowerInvariant();
            var ffmpegZip = CreateZip(("ffmpeg-9.2/bin/ffmpeg.exe", "ffmpeg-v9.2"), ("ffmpeg-9.2/bin/ffprobe.exe", "ffprobe-v9.2"));
            var ffmpegHash = Convert.ToHexString(SHA256.HashData(ffmpegZip)).ToLowerInvariant();
            var denoZip = CreateZip(("deno.exe", "deno-v2.9.11"));
            var pluginScript = "from yt_dlp.extractor.common import InfoExtractor\n" +
                               "class UpdatedIE(InfoExtractor):\n    IE_NAME = 'updated'\n" +
                               "    _VALID_URL = r'https?://example\\.com/(?P<id>\\d+)'\n" +
                               "    def _real_extract(self, url): return {}\n";

            // Pre-populate older installed versions
            File.WriteAllText(Path.Combine(pluginDir, "yt-dlp.exe"), "old-ytdlp");
            File.WriteAllText(Path.Combine(pluginDir, "yt-dlp.version"), "2026.11.01");
            File.WriteAllText(Path.Combine(pluginDir, "ffmpeg.exe"), "old-ffmpeg");
            File.WriteAllText(Path.Combine(pluginDir, "ffprobe.exe"), "old-ffprobe");
            File.WriteAllText(Path.Combine(pluginDir, "ffmpeg.version"), "9.1");
            File.WriteAllText(Path.Combine(pluginDir, "deno.exe"), "old-deno");
            File.WriteAllText(Path.Combine(pluginDir, "deno.version"), "v2.9.10");

            var downloads = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var handler = new FakeHandler(req =>
            {
                var uri = req.RequestUri!.ToString();
                if (uri == PluginManager.YtDlpLatestPageUrl)
                    return RedirectTo("https://github.com/yt-dlp/yt-dlp/releases/tag/2026.12.28");
                if (uri == PluginManager.YtDlpUrl)
                {
                    downloads["yt-dlp"] = downloads.GetValueOrDefault("yt-dlp") + 1;
                    return BytesResponse(ytdlpBytes);
                }
                if (uri == PluginManager.YtDlpSumsUrl)
                    return TextResponse($"{ytdlpHash}  yt-dlp.exe\n");
                if (uri == PluginManager.FfmpegVersionUrl)
                    return TextResponse("9.2\n");
                if (uri == PluginManager.FfmpegZipUrl)
                {
                    downloads["ffmpeg"] = downloads.GetValueOrDefault("ffmpeg") + 1;
                    return BytesResponse(ffmpegZip);
                }
                if (uri == PluginManager.FfmpegSha256Url)
                    return TextResponse(ffmpegHash + "\n");
                if (uri == PluginManager.DenoLatestPageUrl)
                    return RedirectTo("https://github.com/denoland/deno/releases/tag/v2.9.11");
                if (uri == PluginManager.DenoZipUrl)
                {
                    downloads["deno"] = downloads.GetValueOrDefault("deno") + 1;
                    return BytesResponse(denoZip);
                }
                if (uri.StartsWith("https://raw.githubusercontent.com/", StringComparison.OrdinalIgnoreCase))
                {
                    var etag = "\"sha256-updated-v1\"";
                    if (req.Headers.TryGetValues("If-None-Match", out var vals) && vals.Contains(etag))
                        return new HttpResponseMessage(HttpStatusCode.NotModified);

                    downloads[uri] = downloads.GetValueOrDefault(uri) + 1;
                    var resp = TextResponse(pluginScript);
                    resp.Headers.ETag = EntityTagHeaderValue.Parse(etag);
                    return resp;
                }
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });

            using var http = new HttpClient(handler);
            var manager = new PluginManager(http, pluginDir, bundledDir);

            await manager.EnsureAsync((IProgress<UpdateProgress>?)null, CancellationToken.None);

            Assert.Equal("yt-dlp-v2-binary", File.ReadAllText(manager.YtDlpPath));
            Assert.Equal("ffmpeg-v9.2", File.ReadAllText(manager.FfmpegPath));
            Assert.Equal("ffprobe-v9.2", File.ReadAllText(manager.FfprobePath));
            Assert.Equal("deno-v2.9.11", File.ReadAllText(manager.DenoPath));
            Assert.Equal("2026.12.28", File.ReadAllText(Path.Combine(pluginDir, "yt-dlp.version")).Trim());
            Assert.Equal("9.2", File.ReadAllText(Path.Combine(pluginDir, "ffmpeg.version")).Trim());
            Assert.Equal("v2.9.11", File.ReadAllText(Path.Combine(pluginDir, "deno.version")).Trim());
            foreach (var spec in PluginManager.ExtractorPlugins)
            {
                var path = Path.Combine(manager.ExtractorPluginDirectory, spec.RelativePath);
                Assert.True(File.Exists(path));
                Assert.Contains("UpdatedIE", File.ReadAllText(path));
            }

            // Second run must hit version matches and 304 Not Modified without re-downloading anything
            await manager.EnsureAsync((IProgress<UpdateProgress>?)null, CancellationToken.None);

            Assert.Equal(1, downloads["yt-dlp"]);
            Assert.Equal(1, downloads["ffmpeg"]);
            Assert.Equal(1, downloads["deno"]);
            foreach (var spec in PluginManager.ExtractorPlugins)
                Assert.Equal(1, downloads[spec.SourceUrl]);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task MantemPluginsInstaladosQuandoOffline()
    {
        var root = Path.Combine(Path.GetTempPath(), "slt-plugin-offline-" + Guid.NewGuid().ToString("N")[..8]);
        var pluginDir = Path.Combine(root, "plugins");
        var bundledDir = Path.Combine(root, "bundled");
        Directory.CreateDirectory(pluginDir);
        Directory.CreateDirectory(bundledDir);
        try
        {
            File.WriteAllText(Path.Combine(pluginDir, "yt-dlp.exe"), "local-ytdlp");
            File.WriteAllText(Path.Combine(pluginDir, "ffmpeg.exe"), "local-ffmpeg");
            File.WriteAllText(Path.Combine(pluginDir, "ffprobe.exe"), "local-ffprobe");
            File.WriteAllText(Path.Combine(pluginDir, "deno.exe"), "local-deno");

            var handler = new FakeHandler(_ => throw new HttpRequestException("Sem rede"));
            using var http = new HttpClient(handler);
            var manager = new PluginManager(http, pluginDir, bundledDir);

            await manager.EnsureAsync((IProgress<UpdateProgress>?)null, CancellationToken.None);

            Assert.True(manager.PluginsReady);
            Assert.Equal("local-ytdlp", File.ReadAllText(manager.YtDlpPath));
            Assert.Equal("local-ffmpeg", File.ReadAllText(manager.FfmpegPath));
            Assert.Equal("local-deno", File.ReadAllText(manager.DenoPath));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static byte[] CreateZip(params (string Name, string Content)[] entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = zip.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
                writer.Write(content);
            }
        }
        return ms.ToArray();
    }

    private static HttpResponseMessage RedirectTo(string targetUrl)
    {
        var resp = new HttpResponseMessage(HttpStatusCode.OK)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Head, targetUrl)
        };
        return resp;
    }

    private static HttpResponseMessage BytesResponse(byte[] data) =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };

    private static HttpResponseMessage TextResponse(string text) =>
        new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "text/plain") };

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}

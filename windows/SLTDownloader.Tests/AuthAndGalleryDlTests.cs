using Xunit;

namespace SLTDownloader.Tests;

public sealed class AuthAndGalleryDlTests
{
    private const string SampleCookies = """
        # Netscape HTTP Cookie File
        .instagram.com	TRUE	/	TRUE	4102444800	sessionid	abc123session
        #HttpOnly_.instagram.com	TRUE	/	TRUE	4102444800	csrftoken	csrf999
        .instagram.com	TRUE	/	TRUE	1000	expired_cookie	oldval
        .facebook.com	TRUE	/	TRUE	4102444800	c_user	100012345
        """;

    [Fact]
    public void ParseNetscapeCookies_HandlesHttpOnlyAndSkipsComments()
    {
        var cookies = CookieStore.ParseNetscapeCookies(SampleCookies);
        Assert.Equal(4, cookies.Count);
        Assert.Contains(cookies, c => c.Name == "sessionid" && c.Value == "abc123session");
        Assert.Contains(cookies, c => c.Name == "csrftoken" && c.Domain == ".instagram.com");
    }

    [Fact]
    public void BuildCookieHeader_MatchesSubdomainFiltersExpiredAndEnforcesSecure()
    {
        var cookies = CookieStore.ParseNetscapeCookies(SampleCookies);
        var now = 1_800_000_000L;

        var igHttps = CookieStore.BuildCookieHeader(cookies, new Uri("https://www.instagram.com/reel/DhkQtKjsCWM/"), now);
        Assert.NotNull(igHttps);
        Assert.Contains("sessionid=abc123session", igHttps);
        Assert.Contains("csrftoken=csrf999", igHttps);
        Assert.DoesNotContain("expired_cookie", igHttps);
        Assert.DoesNotContain("c_user", igHttps);

        // Secure cookies must not be sent over plain HTTP
        var igHttp = CookieStore.BuildCookieHeader(cookies, new Uri("http://www.instagram.com/reel/DhkQtKjsCWM/"), now);
        Assert.Null(igHttp);

        var fbHttps = CookieStore.BuildCookieHeader(cookies, new Uri("https://m.facebook.com/photo?fbid=123"), now);
        Assert.Equal("c_user=100012345", fbHttps);
    }

    [Fact]
    public void CookieStore_PersistsBrowserAndCookiesFileWithPrecedence()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slt-cookie-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new CookieStore(tempDir);
            Assert.False(store.HasActiveSession);
            Assert.Empty(store.BuildYtDlpAuthArgs());

            store.SetBrowser("firefox");
            Assert.True(store.HasActiveSession);
            Assert.Equal(["--cookies-from-browser", "firefox"], store.BuildYtDlpAuthArgs());

            var count = store.SaveCookiesText(SampleCookies);
            Assert.Equal(4, count);
            Assert.Equal(["--cookies", store.CookiesFilePath], store.BuildYtDlpAuthArgs());
            Assert.Contains("cookies.txt ativo", store.StatusSummary);

            var ytArgs = YtDlpArgs.Build(DownloadMode.Video, "https://www.instagram.com/reel/DhkQtKjsCWM/", tempDir, tempDir, cookies: store);
            Assert.Contains("--cookies", ytArgs);
            Assert.Contains(store.CookiesFilePath, ytArgs);

            store.ClearAll();
            Assert.False(store.HasActiveSession);
            Assert.Empty(store.BuildYtDlpAuthArgs());
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void CookieStore_RejectsInvalidCookiesText()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slt-cookie-bad-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new CookieStore(tempDir);
            Assert.Throws<InvalidOperationException>(() => store.SaveCookiesText("https://instagram.com/p/123\nnot a cookie file"));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void GalleryDlParser_ParsesImagesVideosYtdlWrapperAndAuthError()
    {
        var mixedJson = """
            [
              [2, {"username": "maicon", "description": "Meu backup pessoal"}],
              [3, "https://cdn.example.com/photo1.jpg", {"extension": "jpg", "width": 1080, "height": 1350, "media_id": "m1"}],
              [3, "ytdl:https://cdn.example.com/clip2.mp4", {"extension": "mp4", "width": 720, "height": 1280, "duration": 18, "display_url": "https://cdn.example.com/clip2_thumb.jpg", "media_id": "m2"}]
            ]
            """;

        var result = GalleryDlParser.ParseDumpJson(mixedJson);
        Assert.False(result.RequiresAuth);
        Assert.Equal(2, result.Entries.Count);

        var images = GalleryDlParser.FilterByMode(result, DownloadMode.Image);
        Assert.Single(images);
        Assert.True(images[0].IsImage);
        Assert.Equal("https://cdn.example.com/photo1.jpg", images[0].DirectMediaUrl);
        Assert.Equal("Meu backup pessoal", images[0].Title);

        var videos = GalleryDlParser.FilterByMode(result, DownloadMode.Video);
        Assert.Single(videos);
        Assert.False(videos[0].IsImage);
        Assert.Equal("https://cdn.example.com/clip2.mp4", videos[0].DirectMediaUrl);
        Assert.Equal("https://cdn.example.com/clip2_thumb.jpg", videos[0].ThumbnailUrl);
        Assert.Equal(18, videos[0].DurationSeconds);

        var authErrorJson = """
            [
              [-1, {"error": "HttpError", "message": "'401 Unauthorized' for 'https://www.instagram.com/api/v1/media/123/info/'"}]
            ]
            """;
        var err = GalleryDlParser.ParseDumpJson(authErrorJson);
        Assert.True(err.RequiresAuth);
        Assert.Empty(err.Entries);
    }

    [Fact]
    public async Task ImageExtractor_UsesGalleryDlFallbackAndSurfacesAuthMessage()
    {
        var gdlJson = """
            [
              [2, {"title": "Foto privada do Facebook"}],
              [3, "https://scontent.example.net/photo_full.jpg", {"extension": "jpg", "width": 1440, "height": 1080}]
            ]
            """;

        var ok = await ImageExtractor.ExtractAsync(
            "https://www.facebook.com/photo/?fbid=622610831_1918524209",
            ytDlpDumpFallback: null,
            CancellationToken.None,
            galleryDlDumpFallback: (_, _) => Task.FromResult(gdlJson));

        Assert.Single(ok.Entries);
        Assert.Equal("https://scontent.example.net/photo_full.jpg", ok.Entries[0].DirectMediaUrl);
        Assert.Equal("Foto privada do Facebook", ok.Entries[0].Title);

        var authJson = """[[-1, {"error": "AuthenticationError", "message": "Login required"}]]""";
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ImageExtractor.ExtractAsync(
                "https://www.facebook.com/stories/12345/67890/",
                ytDlpDumpFallback: null,
                CancellationToken.None,
                galleryDlDumpFallback: (_, _) => Task.FromResult(authJson)));
        Assert.Contains("Contas", ex.Message);
    }

    [Fact]
    public void ShortError_GuidesToAccountsOnEmptyMediaResponseOr401()
    {
        var msg = DownloadEngine.ShortError("ERROR: [Instagram] DhkQtKjsCWM: Instagram sent an empty media response.");
        Assert.Contains("Contas", msg);
    }
}

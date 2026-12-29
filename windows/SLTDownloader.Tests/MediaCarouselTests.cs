using SLTDownloader;
using Xunit;

namespace SLTDownloader.Tests;

public class MediaCarouselTests
{
    [Theory]
    [InlineData("https://www.instagram.com/p/DhhHVi0gl2E/?utm_source=ig_web_copy_link", true)]
    [InlineData("https://www.instagram.com/stories/nbabrasil/1234567890/", true)]
    [InlineData("https://www.threads.net/@user/post/C12345", true)]
    [InlineData("https://www.threads.com/@user/post/C12345", true)]
    [InlineData("https://x.com/user/status/123456789", true)]
    [InlineData("https://www.facebook.com/stories/123456/", true)]
    [InlineData("https://www.snapchat.com/stories/user", true)]
    [InlineData("https://bsky.app/profile/user.bsky.social/post/3abc", true)]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", false)]
    [InlineData("https://open.spotify.com/track/4cOdK2wGLETKBW3PvgPWqT", false)]
    public void IdentificaLinksQuePodemTerCarrosselOuStories(string url, bool expected)
    {
        Assert.Equal(expected, MediaCarousel.MayContainMultipleVideos(url));
    }

    [Fact]
    public void AnalisaCarrosselMistoComImagemEVideos()
    {
        const string json = """
            ERROR: [Instagram] DhhHShFggcO: No video formats found!
            {"_type":"playlist","id":"DhhHVi0gl2E","title":"Post by nbabrasil","entries":[null,{"id":"DhhHSgnA_DE","title":"Video by nbabrasil","playlist_index":2,"width":720,"height":900,"thumbnail":"https://img.example/2.jpg","formats":[{"format_id":"1"}]},{"id":"DhhHSh8AiOs","title":"Video by nbabrasil","playlist_index":3,"width":864,"height":1080,"duration":18,"thumbnail":"https://img.example/3.jpg","formats":[{"format_id":"2"}]}]}
            """;

        var result = MediaCarousel.ParseDumpJson(json);

        Assert.True(result.IsMultiItem);
        Assert.Equal("Post by nbabrasil", result.CollectionTitle);
        Assert.Equal(3, result.TotalEntries);
        Assert.Equal(1, result.SkippedNonVideoCount);
        Assert.Equal(2, result.Entries.Count);

        Assert.Equal(2, result.Entries[0].PlaylistIndex);
        Assert.Equal("https://img.example/2.jpg", result.Entries[0].ThumbnailUrl);
        Assert.Equal("Item 2 de 3 · 720×900", result.Entries[0].Summary);

        Assert.Equal(3, result.Entries[1].PlaylistIndex);
        Assert.Equal("Item 3 de 3 · 864×1080 · 0:18", result.Entries[1].Summary);
    }

    [Fact]
    public void IdentificaVideoUnicoSemCarrossel()
    {
        const string json = """{"id":"abc","title":"Reel único","formats":[{"format_id":"1"}]}""";
        var result = MediaCarousel.ParseDumpJson(json);
        Assert.False(result.IsMultiItem);
        Assert.Empty(result.Entries);
    }

    [Fact]
    public void ArgumentosComPlaylistIndexIgnoramErrosESelecionamItemExato()
    {
        var args = YtDlpArgs.Build(
            DownloadMode.Video,
            "https://www.instagram.com/p/DhhHVi0gl2E/",
            @"C:\Downloads",
            @"C:\plugins",
            playlistIndex: 2);

        Assert.DoesNotContain("--no-playlist", args);
        Assert.Contains("--ignore-errors", args);
        Assert.Contains("--playlist-items", args);
        Assert.Contains("2", args);
    }

    [Fact]
    public void TraduzErroDePostSemVideoELoginDeStory()
    {
        Assert.Contains("apenas imagens", DownloadEngine.ShortError("ERROR: [Instagram] X: No video formats found!"));
        Assert.Contains("exige login", DownloadEngine.ShortError("ERROR: [Instagram:story] You need to log in to access this content."));
    }
}

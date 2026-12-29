package br.com.smellsliketech.downloader

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class MediaCarouselTest {
    @Test
    fun identificaLinksDeCarrosselEStories() {
        assertTrue(MediaCarousel.mayContainMultipleVideos("https://www.instagram.com/p/DhhHVi0gl2E/?utm_source=ig_web_copy_link"))
        assertTrue(MediaCarousel.mayContainMultipleVideos("https://www.instagram.com/stories/nbabrasil/1234567890/"))
        assertTrue(MediaCarousel.mayContainMultipleVideos("https://www.threads.net/@user/post/C12345"))
        assertTrue(MediaCarousel.mayContainMultipleVideos("https://x.com/user/status/123456789"))
        assertTrue(MediaCarousel.mayContainMultipleVideos("https://www.facebook.com/stories/123456/"))
        assertTrue(MediaCarousel.mayContainMultipleVideos("https://www.snapchat.com/stories/user"))
        assertFalse(MediaCarousel.mayContainMultipleVideos("https://www.youtube.com/watch?v=dQw4w9WgXcQ"))
        assertFalse(MediaCarousel.mayContainMultipleVideos("https://open.spotify.com/track/4cOdK2wGLETKBW3PvgPWqT"))
    }

    @Test
    fun analisaCarrosselMistoPulandoImagens() {
        val raw = """
            ERROR: [Instagram] DhhHShFggcO: No video formats found!
            {"_type":"playlist","id":"DhhHVi0gl2E","title":"Post by nbabrasil","entries":[null,{"id":"DhhHSgnA_DE","title":"Video by nbabrasil","playlist_index":2,"width":720,"height":900,"thumbnail":"https://img.example/2.jpg","formats":[{"format_id":"1"}]},{"id":"DhhHSh8AiOs","title":"Video by nbabrasil","playlist_index":3,"width":864,"height":1080,"duration":18,"thumbnail":"https://img.example/3.jpg","formats":[{"format_id":"2"}]}]}
        """.trimIndent()

        val result = MediaCarousel.parseDumpJson(raw)
        assertTrue(result.isMultiItem)
        assertEquals(3, result.totalEntries)
        assertEquals(1, result.skippedNonVideoCount)
        assertEquals(2, result.entries.size)
        assertEquals(2, result.entries[0].playlistIndex)
        assertEquals("Item 2 de 3 · 720×900", result.entries[0].summary)
        assertEquals("https://img.example/2.jpg", result.entries[0].thumbnailUrl)
        assertEquals(3, result.entries[1].playlistIndex)
        assertEquals("Item 3 de 3 · 864×1080 · 0:18", result.entries[1].summary)
    }

    @Test
    fun opcoesComPlaylistIndexSelecionamItemSemNoPlaylist() {
        val options = YtDlpOptions.apply(
            DownloadMode.VIDEO,
            "/tmp/source.%(ext)s",
            pluginDir = "/plugins",
            playlistIndex = 2
        )
        assertFalse(options.any { it.first == "--no-playlist" })
        assertTrue(options.contains("--ignore-errors" to null))
        assertTrue(options.contains("--playlist-items" to "2"))
    }
}

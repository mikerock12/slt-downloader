package br.com.smellsliketech.downloader

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class UrlGuardTest {
    @Test
    fun aceitaLinksPublicos() {
        val links = listOf(
            "https://www.youtube.com/watch?v=jNQXAC9IVRw",
            "https://www.instagram.com/reel/AAAAAAAAAAA/",
            "https://x.com/user/status/1",
            "https://www.tiktok.com/@user/video/1",
            "www.youtube.com/watch?v=abc"
        )
        for (link in links) {
            val result = UrlGuard.normalize(link)
            assertTrue(link, result.ok)
            assertTrue(result.url.startsWith("https://"))
        }
    }

    @Test
    fun recusaLinksInvalidos() {
        assertFalse(UrlGuard.normalize("").ok)
        assertFalse(UrlGuard.normalize("não é um link").ok)
        assertFalse(UrlGuard.normalize("ftp://example.com/video").ok)
        assertFalse(UrlGuard.normalize("http://localhost/video").ok)
    }
}

package br.com.smellsliketech.downloader

import org.json.JSONArray
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class ShareAndImageTest {
    @Test
    fun identificaENormalizaLinksShareECurtos() {
        assertTrue(UrlResolver.needsResolution("https://www.instagram.com/share/Fd3DBMUit"))
        assertTrue(UrlResolver.needsResolution("https://share.google/UYDpBMBMJKxJBatpJ"))
        assertTrue(UrlResolver.needsResolution("https://www.google.com/url?q=https%3A%2F%2Fyoutu.be%2FdQw4w9WgXcQ"))
        assertTrue(UrlResolver.needsResolution("https://l.instagram.com/?u=https%3A%2F%2Fexample.com%2Fv"))
        assertTrue(UrlResolver.needsResolution("https://vm.tiktok.com/ZM123456/"))
        assertTrue(UrlResolver.needsResolution("https://fb.watch/abc123/"))
        assertFalse(UrlResolver.needsResolution("https://www.instagram.com/p/DhhHVi0gl2E/"))
        assertEquals(
            "https://www.instagram.com/p/DhhHVi0gl2E/",
            UrlResolver.normalizeCanonical("https://www.instagram.com/p/DhhHVi0gl2E/?img_index=3&bqrl=xyz")
        )
        assertEquals(
            "https://youtu.be/dQw4w9WgXcQ",
            UrlResolver.unwrapRedirectWrapper("https://www.google.com/url?q=https%3A%2F%2Fyoutu.be%2FdQw4w9WgXcQ&sa=U")
        )
        assertEquals(
            "https://cdn.example.com/foto.jpg",
            UrlResolver.unwrapRedirectWrapper("https://www.google.com/imgres?imgurl=https%3A%2F%2Fcdn.example.com%2Ffoto.jpg")
        )
        assertTrue(MediaCarousel.mayContainMultipleVideos("https://www.instagram.com/share/Fd3DBMUit"))
        assertTrue(DownloadEngine.isTransientError("HTTP Error 429: Too Many Requests"))
        val opts = YtDlpOptions.apply(DownloadMode.VIDEO, "/tmp/out.%(ext)s")
        assertTrue(opts.contains("--retries" to "5"))
        assertTrue(opts.contains("--retry-sleep" to "http:exp=2:20"))
    }

    @Test
    fun extraiImagensDeCarrosselDoEmbedInstagram() {
        val inner = JSONObject().put(
            "gql_data",
            JSONObject().put(
                "shortcode_media",
                JSONObject()
                    .put("owner", JSONObject().put("username", "nbabrasil"))
                    .put(
                        "edge_sidecar_to_children",
                        JSONObject().put(
                            "edges",
                            JSONArray()
                                .put(
                                    JSONObject().put(
                                        "node",
                                        JSONObject()
                                            .put("shortcode", "DhhHShFggcO")
                                            .put("is_video", false)
                                            .put("display_url", "https://cdn.example/1.jpg")
                                            .put("dimensions", JSONObject().put("width", 1080).put("height", 1350))
                                    )
                                )
                                .put(
                                    JSONObject().put(
                                        "node",
                                        JSONObject()
                                            .put("shortcode", "DhhHSgnA_DE")
                                            .put("is_video", true)
                                            .put("display_url", "https://cdn.example/2.jpg")
                                            .put("dimensions", JSONObject().put("width", 720).put("height", 900))
                                    )
                                )
                        )
                    )
            )
        ).toString()
        val encoded = JSONObject.quote(inner)
        val html = """<html><script>{"contextJSON":$encoded}</script></html>"""

        val items = ImageExtractor.parseInstagramEmbedHtml(html, "DhhHVi0gl2E")
        assertEquals(2, items.size)
        assertTrue(items[0].isImage)
        assertEquals("https://cdn.example/1.jpg", items[0].directMediaUrl)
        assertEquals("Foto · Item 1 de 2 · 1080×1350", items[0].summary)
        assertEquals("Capa do vídeo · Item 2 de 2 · 720×900", items[1].summary)
    }

    @Test
    fun extraiImagensDeFxTwitterEBluesky() {
        val fx = """{"tweet":{"author":{"screen_name":"nasa"},"media":{"photos":[{"url":"https://pbs.twimg.com/a.jpg","width":1920,"height":1080}]}}}"""
        val tw = ImageExtractor.parseFxTwitterJson(fx, "123")
        assertEquals(1, tw.size)
        assertEquals("https://pbs.twimg.com/a.jpg", tw[0].directMediaUrl)

        val bsky = """{"thread":{"post":{"author":{"handle":"user.bsky.social"},"embed":{"images":[{"fullsize":"https://cdn.bsky.app/1.jpeg","aspectRatio":{"width":1200,"height":800}}]}}}}"""
        val bs = ImageExtractor.parseBlueskyThreadJson(bsky, "abc")
        assertEquals(1, bs.size)
        assertEquals("https://cdn.bsky.app/1.jpeg", bs[0].directMediaUrl)
    }

    @Test
    fun reconheceMimesDeImagens() {
        assertEquals("image/jpeg", MediaFiles.concreteMime(File("foto.jpg")))
        assertEquals("image/png", MediaFiles.concreteMime(File("foto.png")))
        assertEquals("image/webp", MediaFiles.concreteMime(File("foto.webp")))
        assertEquals("image/*", MediaFiles.mime(File("foto.jpg")))
    }
}

package br.com.smellsliketech.downloader

import org.junit.Assert.*
import org.junit.Test

class AuthAndGalleryDlTest {
    private val sampleCookies = """
        # Netscape HTTP Cookie File
        .instagram.com	TRUE	/	TRUE	4102444800	sessionid	abc123session
        #HttpOnly_.instagram.com	TRUE	/	TRUE	4102444800	csrftoken	csrf999
        .instagram.com	TRUE	/	TRUE	1000	expired_cookie	oldval
        .facebook.com	TRUE	/	TRUE	4102444800	c_user	100012345
    """.trimIndent()

    @Test
    fun parseNetscapeCookiesAndBuildHeader() {
        val cookies = CookieStore.parseNetscapeCookies(sampleCookies)
        assertEquals(4, cookies.size)

        val now = 1_800_000_000L
        val igHttps = CookieStore.buildCookieHeader(cookies, "https://www.instagram.com/reel/DhkQtKjsCWM/", now)
        assertNotNull(igHttps)
        assertTrue(igHttps!!.contains("sessionid=abc123session"))
        assertTrue(igHttps.contains("csrftoken=csrf999"))
        assertFalse(igHttps.contains("expired_cookie"))
        assertFalse(igHttps.contains("c_user"))

        // Secure cookies must not be sent over HTTP
        assertNull(CookieStore.buildCookieHeader(cookies, "http://www.instagram.com/reel/DhkQtKjsCWM/", now))

        assertEquals(
            "c_user=100012345",
            CookieStore.buildCookieHeader(cookies, "https://m.facebook.com/photo?fbid=123", now)
        )
    }

    @Test
    fun mergeWebViewCookiesRoundTripsThroughNetscapeFormat() {
        val existing = CookieStore.parseNetscapeCookies(sampleCookies)
        val merged = CookieStore.mergeWebViewCookies(
            existing = existing,
            domainHeaders = listOf(".instagram.com" to "sessionid=new_session; ds_user_id=98765"),
            expirySeconds = 4102444800L
        )
        val text = CookieStore.formatNetscapeFile(merged)
        assertTrue(text.startsWith("# Netscape HTTP Cookie File"))
        val reparsed = CookieStore.parseNetscapeCookies(text)
        assertTrue(reparsed.any { it.name == "sessionid" && it.value == "new_session" })
        assertTrue(reparsed.any { it.name == "ds_user_id" && it.value == "98765" })
        assertTrue(reparsed.any { it.name == "c_user" && it.value == "100012345" })
    }

    @Test
    fun ytDlpOptionsInjectsCookiesFlagWhenProvided() {
        val opts = YtDlpOptions.apply(
            mode = DownloadMode.VIDEO,
            outputTemplate = "/tmp/source.%(ext)s",
            cookieFilePath = "/data/cookies.txt"
        )
        assertTrue(opts.any { it.first == "--cookies" && it.second == "/data/cookies.txt" })
    }

    @Test
    fun galleryDlParserExtractsImagesVideosAndAuthErrors() {
        val mixedJson = """
            [
              [2, {"username": "maicon", "description": "Meu backup pessoal"}],
              [3, "https://cdn.example.com/photo1.jpg", {"extension": "jpg", "width": 1080, "height": 1350, "media_id": "m1"}],
              [3, "ytdl:https://cdn.example.com/clip2.mp4", {"extension": "mp4", "width": 720, "height": 1280, "duration": 18, "display_url": "https://cdn.example.com/clip2_thumb.jpg", "media_id": "m2"}]
            ]
        """.trimIndent()

        val result = GalleryDlParser.parseDumpJson(mixedJson)
        assertFalse(result.requiresAuth)
        assertEquals(2, result.entries.size)

        val images = GalleryDlParser.filterByMode(result, DownloadMode.IMAGE)
        assertEquals(1, images.size)
        assertTrue(images[0].isImage)
        assertEquals("https://cdn.example.com/photo1.jpg", images[0].directMediaUrl)

        val videos = GalleryDlParser.filterByMode(result, DownloadMode.VIDEO)
        assertEquals(1, videos.size)
        assertFalse(videos[0].isImage)
        assertEquals("https://cdn.example.com/clip2.mp4", videos[0].directMediaUrl)
        assertEquals(18, videos[0].durationSeconds)

        val authJson = """[[-1, {"error": "HttpError", "message": "'401 Unauthorized'"}]]"""
        val err = GalleryDlParser.parseDumpJson(authJson)
        assertTrue(err.requiresAuth)
        assertTrue(err.entries.isEmpty())
    }

    @Test
    fun parsePypiWheelJsonFindsPurePythonWheelAndSha256() {
        val samplePypi = """
            {
              "info": {"version": "1.32.23"},
              "urls": [
                {"packagetype": "sdist", "filename": "gallery_dl-1.32.23.tar.gz", "url": "https://files.pythonhosted.org/sdist.tar.gz"},
                {"packagetype": "bdist_wheel", "filename": "gallery_dl-1.32.23-py3-none-any.whl", "url": "https://files.pythonhosted.org/gdl.whl", "digests": {"sha256": "deadbeef"}}
              ]
            }
        """.trimIndent()
        val wheel = YtDlpUpdater.parsePypiWheelJson("gallery-dl", samplePypi)
        assertEquals("1.32.23", wheel.version)
        assertEquals("https://files.pythonhosted.org/gdl.whl", wheel.url)
        assertEquals("deadbeef", wheel.sha256)
    }

    @Test
    fun imageExtractorUsesGalleryDlFallback() {
        val gdlJson = """
            [
              [2, {"title": "Foto privada do Facebook"}],
              [3, "https://scontent.example.net/photo_full.jpg", {"extension": "jpg", "width": 1440, "height": 1080}]
            ]
        """.trimIndent()
        val inspection = ImageExtractor.extract(
            url = "https://www.facebook.com/photo/?fbid=622610831_1918524209",
            galleryDlDumpFallback = { gdlJson }
        )
        assertEquals(1, inspection.entries.size)
        assertEquals("https://scontent.example.net/photo_full.jpg", inspection.entries[0].directMediaUrl)
        assertEquals("Foto privada do Facebook", inspection.entries[0].title)
    }
}

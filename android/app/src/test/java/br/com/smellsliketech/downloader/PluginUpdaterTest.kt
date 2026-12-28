package br.com.smellsliketech.downloader

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PluginUpdaterTest {
    @Test
    fun extraiTagDaUrlDeRelease() {
        assertEquals(
            "2026.12.28",
            YtDlpUpdater.parseTagFromReleaseUrl("https://github.com/yt-dlp/yt-dlp/releases/tag/2026.12.28")
        )
        assertNull(YtDlpUpdater.parseTagFromReleaseUrl("https://github.com/yt-dlp/yt-dlp/releases/latest"))
    }

    @Test
    fun extraiSha256DoManifestoOficial() {
        val hash = "a".repeat(64)
        val sums = """
            ${"b".repeat(64)}  yt-dlp.exe
            $hash  yt-dlp
        """.trimIndent()
        assertEquals(hash, YtDlpUpdater.parseSha256ForAsset(sums, "yt-dlp"))
        assertNull(YtDlpUpdater.parseSha256ForAsset(sums, "outro"))
    }

    @Test
    fun validaScriptDeExtratorERejeitaHtml() {
        val valid = "from yt_dlp.extractor.common import InfoExtractor\n" +
            "class DemoIE(InfoExtractor):\n    _VALID_URL = r'https?://example\\.com/(?P<id>\\d+)'\n    pass\n"
        assertTrue(YtDlpUpdater.isValidExtractorScript(valid))
        assertFalse(YtDlpUpdater.isValidExtractorScript("<!DOCTYPE html><html>InfoExtractor</html>"))
        assertFalse(YtDlpUpdater.isValidExtractorScript("curto"))
    }

    @Test
    fun incluiTodosOsPluginsExtratoresParaAtualizacao() {
        val ids = YtDlpUpdater.extractorPlugins.map { it.id }
        assertTrue(ids.contains("yt-dlp-threads"))
        assertTrue(ids.contains("slt-kwai"))
        assertTrue(ids.contains("slt-audio-streaming"))
    }

    @Test
    fun identificaColecoesDeStreamingDeAudio() {
        assertTrue(DownloadEngine.isAudioCollectionUrl("https://open.spotify.com/playlist/37i9dQZF1DXcBWIGoYBM5M"))
        assertTrue(DownloadEngine.isAudioCollectionUrl("https://open.spotify.com/intl-pt/album/2noRn2Aes5aoNVsU6iWThc"))
        assertTrue(DownloadEngine.isAudioCollectionUrl("https://www.deezer.com/br/album/302127"))
        assertTrue(DownloadEngine.isAudioCollectionUrl("https://www.deezer.com/playlist/908622995"))
        assertTrue(DownloadEngine.isAudioCollectionUrl("https://music.apple.com/us/album/discovery/697194953"))
        assertFalse(DownloadEngine.isAudioCollectionUrl("https://music.apple.com/us/album/discovery/697194953?i=697195787"))
        assertFalse(DownloadEngine.isAudioCollectionUrl("https://open.spotify.com/track/4cOdK2wGLETKBW3PvgPWqT"))
        assertFalse(DownloadEngine.isAudioCollectionUrl("https://www.deezer.com/track/3135556"))
    }
}

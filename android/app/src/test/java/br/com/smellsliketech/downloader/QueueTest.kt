package br.com.smellsliketech.downloader

import org.junit.Assert.*
import org.junit.Test

class QueueTest {
    @Test fun listaPreservaOrdemERepeticoes() {
        val list = LinkList.parse(sequenceOf("\uFEFF# título", " ", "www.example.com/a ftp://a.org/",
            "https://example.com/b # nota", "www.example.com/a"))
        assertEquals(listOf("https://www.example.com/a", "https://example.com/b", "https://www.example.com/a"), list.links)
        assertEquals(1, list.invalid)
    }

    @Test fun altaUsaMp3EstereoComNormalizacaoOpcional() {
        val settings = DownloadSettings()
        assertEquals(listOf("-vn", "-c:a", "libmp3lame", "-b:a", "320k", "-ar", "48000", "-ac", "2"),
            settings.convertArgs(DownloadMode.AUDIO))
        val normalized = settings.copy(normalize = true)
        assertTrue("loudnorm=I=-16:TP=-1.5:LRA=11" in normalized.convertArgs(DownloadMode.AUDIO))
        assertFalse("-af" in normalized.convertArgs(DownloadMode.VIDEO))
    }

    @Test fun limiteDeVideoEFormatoPersonalizados() {
        for (height in listOf(360, 720)) {
            val settings = DownloadSettings(videoFormat = "mkv", resolution = height)
            val options = YtDlpOptions.apply(DownloadMode.VIDEO, "output", settings = settings)
            assertTrue(options.contains("-S" to "res:$height,fps,hdr,br,vbr,abr"))
            assertTrue(options.contains("--remux-video" to "mkv"))
            assertTrue(settings.convertArgs(DownloadMode.VIDEO).any { "min(ih,$height)" in it })
        }
    }
}

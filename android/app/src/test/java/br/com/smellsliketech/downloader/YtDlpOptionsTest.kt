package br.com.smellsliketech.downloader

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class YtDlpOptionsTest {
    @Test
    fun videoPedeMelhorQualidade() {
        val options = YtDlpOptions.apply(DownloadMode.VIDEO, "/sdcard/Download/%(title)s.%(ext)s", "/plugins")
        assertTrue(options.contains("--plugin-dirs" to "/plugins"))
        assertTrue(options.contains("-f" to "bv*+ba/b"))
        assertTrue(options.contains("-S" to "res,fps,hdr,br,vbr,abr"))
        assertTrue(options.contains("--merge-output-format" to "mp4"))
        assertTrue(options.contains("--remux-video" to "mp4"))
    }

    @Test
    fun audioExtraiMelhorFaixa() {
        val options = YtDlpOptions.apply(DownloadMode.AUDIO, "/sdcard/Download/%(title)s.%(ext)s")
        assertTrue(options.contains("-f" to "ba/b"))
        assertTrue(options.contains("-S" to "abr,asr,br"))
        assertTrue(options.contains("-x" to null))
        assertEquals("0", options.first { it.first == "--audio-quality" }.second)
        assertTrue(options.none { it.first == "--audio-format" })
    }
}

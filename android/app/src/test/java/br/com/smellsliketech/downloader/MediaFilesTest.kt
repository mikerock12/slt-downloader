package br.com.smellsliketech.downloader

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class MediaFilesTest {
    @Test
    fun reconheceVideoEAudio() {
        val video = File.createTempFile("clipe", ".mp4")
        val audio = File.createTempFile("faixa", ".m4a")
        val folder = File.createTempFile("pasta", "")
        try {
            assertTrue(MediaFiles.isMedia(video))
            assertTrue(MediaFiles.isMedia(audio))
            assertFalse(MediaFiles.isMedia(folder))
            assertEquals("video/*", MediaFiles.mime(video))
            assertEquals("audio/*", MediaFiles.mime(audio))
        } finally {
            video.delete()
            audio.delete()
            folder.delete()
        }
    }
}

package br.com.smellsliketech.downloader

import org.junit.Assert.*
import org.junit.Test

class SiteTitleTest {
    @Test fun preservaTituloSemAdicionarId() {
        val title = "Canção de Verão — Você & Eu (Ao Vivo) 🎵 _ #1"
        assertEquals(title, SiteTitle.original("$title (1)", "html5", "index-1"))
        assertEquals("$title (1)", SiteTitle.original("$title (1)", "youtube", "index-1"))
        assertEquals("$title (1)", SiteTitle.original("$title (1) (1)", "html5", "index-1"))
        assertEquals("$title.mp3", SiteTitle.fileName(title, "mp3"))
        assertEquals("$title (2).mp4", SiteTitle.fileName(title, "mp4", 2))
        assertEquals("A： B／C？.m4a", SiteTitle.fileName("A: B/C?", "m4a"))
    }

    @Test fun respeitaLimiteSemCortarEmoji() {
        val name = SiteTitle.fileName("😀".repeat(100), "mp3")
        assertTrue(name.toByteArray().size <= 255)
        assertEquals("😀".repeat(62) + ".mp3", name)
        assertFalse('/' in SiteTitle.fileName("../../faixa", "mp3"))
    }

    @Test fun comparaVersoesPorNumero() {
        assertTrue(AppUpdate.newer("v1.10.0", "1.9.9"))
        assertFalse(AppUpdate.newer("v1.1.9", "1.2.0"))
        assertFalse(AppUpdate.newer("v1.2.0", "1.2.0"))
        assertThrows(IllegalArgumentException::class.java) { AppUpdate.newer("1.2.0-beta", "1.1.1") }
    }
}

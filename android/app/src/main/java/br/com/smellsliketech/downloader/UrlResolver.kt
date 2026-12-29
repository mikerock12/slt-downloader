package br.com.smellsliketech.downloader

import java.net.HttpURLConnection
import java.net.URL

object UrlResolver {
    private val shortOrSharePattern = Regex(
        """^https?://(?:www\.|m\.|mobile\.)?(?:instagram\.com/share/|instagr\.am/|ig\.me/|facebook\.com/share/|fb\.watch/|fb\.me/|vm\.tiktok\.com/|vt\.tiktok\.com/|tiktok\.com/t/|t\.co/|(?:k|s)\.kwai\.com/|kw\.ai/|threads\.(?:net|com)/t/|pin\.it/|redd\.it/)""",
        RegexOption.IGNORE_CASE
    )

    private val instagramCanonicalPattern = Regex(
        """^https?://(?:www\.|m\.)?instagram\.com/(p|reel|reels|tv)/([A-Za-z0-9_-]+)""",
        RegexOption.IGNORE_CASE
    )

    fun needsResolution(url: String): Boolean =
        url.trim().isNotEmpty() && shortOrSharePattern.containsMatchIn(url.trim())

    fun normalizeCanonical(url: String): String {
        val trimmed = url.trim()
        val match = instagramCanonicalPattern.find(trimmed)
        if (match != null) {
            val kind = match.groupValues[1].lowercase()
            val code = match.groupValues[2]
            return "https://www.instagram.com/$kind/$code/"
        }
        return trimmed
    }

    fun resolve(url: String): String {
        var current = url.trim()
        if (!needsResolution(current)) return normalizeCanonical(current)

        try {
            repeat(6) {
                val connection = URL(current).openConnection() as HttpURLConnection
                try {
                    connection.instanceFollowRedirects = false
                    connection.connectTimeout = 10000
                    connection.readTimeout = 12000
                    connection.setRequestProperty("User-Agent", "curl/8.7.1")
                    connection.connect()
                    val code = connection.responseCode
                    if (code in 300..399) {
                        val location = connection.getHeaderField("Location") ?: return normalizeCanonical(current)
                        val next = if (location.startsWith("http", ignoreCase = true)) {
                            location
                        } else {
                            URL(URL(current), location).toString()
                        }
                        if (next.contains("/accounts/login", ignoreCase = true)) {
                            return normalizeCanonical(current)
                        }
                        current = next
                        if (instagramCanonicalPattern.containsMatchIn(current)) {
                            return normalizeCanonical(current)
                        }
                        return@repeat
                    }
                    return normalizeCanonical(current)
                } finally {
                    connection.disconnect()
                }
            }
        } catch (_: Exception) {
            // Mantém a URL atual se não for possível resolver previamente.
        }
        return normalizeCanonical(current)
    }
}

package br.com.smellsliketech.downloader

import java.net.HttpURLConnection
import java.net.URL
import java.net.URLDecoder

object UrlResolver {
    private val shortOrSharePattern = Regex(
        """^https?://(?:www\.|m\.|mobile\.)?(?:share\.google/|google\.[a-z.]+/(?:share\.google|url|imgres)\b|goo\.gl/|g\.co/|bit\.ly/|tinyurl\.com/|ow\.ly/|buff\.ly/|is\.gd/|rb\.gy/|shorturl\.at/|l\.instagram\.com/|(?:l|lm)\.facebook\.com/|instagram\.com/share/|instagr\.am/|ig\.me/|(?:web\.)?facebook\.com/share/|fb\.com/share/|fb\.watch/|fb\.me/|vm\.tiktok\.com/|vt\.tiktok\.com/|tiktok\.com/t/|t\.co/|(?:k|s)\.kwai\.com/|kw\.ai/|threads\.(?:net|com)/t/|pin\.it/|redd\.it/)""",
        RegexOption.IGNORE_CASE
    )

    private val instagramCanonicalPattern = Regex(
        """^https?://(?:www\.|m\.)?instagram\.com/(p|reel|reels|tv)/([A-Za-z0-9_-]+)""",
        RegexOption.IGNORE_CASE
    )

    fun needsResolution(url: String): Boolean =
        url.trim().isNotEmpty() && shortOrSharePattern.containsMatchIn(url.trim())

    fun unwrapRedirectWrapper(url: String): String {
        val trimmed = url.trim()
        val parsed = try { URL(trimmed) } catch (_: Exception) { return trimmed }
        val host = parsed.host.lowercase()
        val path = parsed.path.lowercase()
        val query = parsed.query.orEmpty()

        if ((host.contains("google.") && path == "/url") ||
            host == "l.instagram.com" ||
            host == "l.facebook.com" ||
            host == "lm.facebook.com"
        ) {
            val target = extractQueryParam(query, "q")
                ?: extractQueryParam(query, "url")
                ?: extractQueryParam(query, "u")
            if (!target.isNullOrBlank() &&
                (target.startsWith("http://", ignoreCase = true) || target.startsWith("https://", ignoreCase = true))
            ) {
                return target
            }
        }

        if (host.contains("google.") && path == "/imgres") {
            val img = extractQueryParam(query, "imgurl")
            if (!img.isNullOrBlank() &&
                (img.startsWith("http://", ignoreCase = true) || img.startsWith("https://", ignoreCase = true))
            ) {
                return img
            }
        }

        return trimmed
    }

    fun isGoogleSearchUrl(url: String): Boolean {
        val parsed = try { URL(url) } catch (_: Exception) { return false }
        return parsed.host.contains("google.", ignoreCase = true) &&
            parsed.path.startsWith("/search", ignoreCase = true)
    }

    fun normalizeCanonical(url: String): String {
        val unwrapped = unwrapRedirectWrapper(url)
        val match = instagramCanonicalPattern.find(unwrapped)
        if (match != null) {
            val kind = match.groupValues[1].lowercase()
            val code = match.groupValues[2]
            return "https://www.instagram.com/$kind/$code/"
        }
        return unwrapped
    }

    fun resolve(url: String, cookieHeaderProvider: ((String) -> String?)? = null): String {
        var current = unwrapRedirectWrapper(url)
        if (!needsResolution(current)) return normalizeCanonical(current)

        try {
            repeat(8) {
                current = unwrapRedirectWrapper(current)
                if (isGoogleSearchUrl(current)) return current
                if (instagramCanonicalPattern.containsMatchIn(current)) return normalizeCanonical(current)

                var nextUrl: String? = null
                var done = false
                for (attempt in 0..1) {
                    val connection = URL(current).openConnection() as HttpURLConnection
                    try {
                        connection.instanceFollowRedirects = false
                        connection.connectTimeout = 10000
                        connection.readTimeout = 12000
                        val ua = if (current.contains("instagram.com", ignoreCase = true)) {
                            "curl/8.7.1"
                        } else {
                            "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36"
                        }
                        connection.setRequestProperty("User-Agent", ua)
                        connection.setRequestProperty("Accept-Language", "pt-BR,pt;q=0.9,en;q=0.8")
                        val cookieHeader = cookieHeaderProvider?.invoke(current)
                        if (!cookieHeader.isNullOrBlank()) {
                            connection.setRequestProperty("Cookie", cookieHeader)
                        }
                        connection.connect()
                        val code = connection.responseCode
                        if (code == 429 && attempt == 0) {
                            val retryAfter = connection.getHeaderField("Retry-After")?.toLongOrNull()?.coerceIn(1L, 8L) ?: 2L
                            Thread.sleep(retryAfter * 1000L)
                            continue
                        }
                        if (code in 300..399) {
                            val location = connection.getHeaderField("Location")
                            if (location != null) {
                                val resolved = if (location.startsWith("http", ignoreCase = true)) {
                                    location
                                } else {
                                    URL(URL(current), location).toString()
                                }
                                if (resolved.contains("/accounts/login", ignoreCase = true) ||
                                    resolved.contains("/sorry/", ignoreCase = true)
                                ) {
                                    done = true
                                } else {
                                    nextUrl = unwrapRedirectWrapper(resolved)
                                }
                            } else {
                                done = true
                            }
                        } else {
                            done = true
                        }
                        break
                    } finally {
                        connection.disconnect()
                    }
                }

                if (done || nextUrl == null) return normalizeCanonical(current)
                current = nextUrl
                if (isGoogleSearchUrl(current)) return current
                if (instagramCanonicalPattern.containsMatchIn(current)) return normalizeCanonical(current)
            }
        } catch (_: Exception) {
            // Mantém a URL atual se não for possível resolver previamente.
        }
        return normalizeCanonical(current)
    }

    internal fun extractQueryParam(query: String, name: String): String? {
        if (query.isBlank()) return null
        for (pair in query.trimStart('?').split('&')) {
            if (pair.isEmpty()) continue
            val idx = pair.indexOf('=')
            val key = if (idx >= 0) pair.substring(0, idx) else pair
            if (!key.equals(name, ignoreCase = true)) continue
            val raw = if (idx >= 0) pair.substring(idx + 1) else ""
            return try {
                URLDecoder.decode(raw, "UTF-8")
            } catch (_: Exception) {
                raw
            }
        }
        return null
    }
}

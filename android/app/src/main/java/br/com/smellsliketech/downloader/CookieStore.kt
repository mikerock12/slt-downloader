package br.com.smellsliketech.downloader

import android.content.Context
import android.webkit.CookieManager
import java.io.File
import java.net.URL

data class NetscapeCookie(
    val domain: String,
    val includeSubdomains: Boolean,
    val path: String,
    val secure: Boolean,
    val expires: Long,
    val name: String,
    val value: String
)

object CookieStore {
    private const val FILE_NAME = "cookies.txt"

    val defaultSocialDomains: List<Pair<String, String>> = listOf(
        "https://www.instagram.com" to ".instagram.com",
        "https://i.instagram.com" to ".instagram.com",
        "https://www.facebook.com" to ".facebook.com",
        "https://m.facebook.com" to ".facebook.com",
        "https://x.com" to ".x.com",
        "https://twitter.com" to ".twitter.com",
        "https://www.tiktok.com" to ".tiktok.com",
        "https://www.threads.net" to ".threads.net",
        "https://www.threads.com" to ".threads.com",
        "https://www.youtube.com" to ".youtube.com",
        "https://accounts.google.com" to ".google.com"
    )

    fun cookiesFile(context: Context): File = File(context.noBackupFilesDir, FILE_NAME)

    fun cookieFileIfActive(context: Context): File? {
        val file = cookiesFile(context)
        return if (file.exists() && countCookies(context) > 0) file else null
    }

    fun hasActiveSession(context: Context): Boolean = countCookies(context) > 0

    fun countCookies(context: Context): Int {
        val file = cookiesFile(context)
        if (!file.exists()) return 0
        return try {
            parseNetscapeCookies(file.readText(Charsets.UTF_8)).size
        } catch (_: Exception) {
            0
        }
    }

    fun statusSummary(context: Context): String {
        val count = countCookies(context)
        return if (count > 0) {
            "Sessão ativa ($count cookies salvos no aparelho)"
        } else {
            "Sem conta conectada (modo público)"
        }
    }

    fun importCookiesText(context: Context, rawText: String): Int {
        val parsed = parseNetscapeCookies(rawText)
        require(parsed.isNotEmpty()) {
            "Nenhum cookie válido encontrado. Exporte no formato Netscape cookies.txt (7 colunas separadas por TAB)."
        }
        val cleaned = rawText.trimStart('\uFEFF')
        val output = if (cleaned.startsWith("# Netscape HTTP Cookie File", ignoreCase = true) ||
            cleaned.startsWith("# HTTP Cookie File", ignoreCase = true)
        ) {
            cleaned
        } else {
            "# Netscape HTTP Cookie File\n$cleaned"
        }
        val file = cookiesFile(context)
        file.parentFile?.mkdirs()
        file.writeText(output, Charsets.UTF_8)
        return parsed.size
    }

    fun saveFromWebViewCookieManager(context: Context, extraUrls: List<String> = emptyList()): Int {
        val manager = CookieManager.getInstance()
        manager.flush()

        val existing = try {
            val file = cookiesFile(context)
            if (file.exists()) parseNetscapeCookies(file.readText(Charsets.UTF_8)) else emptyList()
        } catch (_: Exception) {
            emptyList()
        }

        val captured = mutableListOf<Pair<String, String>>()
        val targets = defaultSocialDomains.toMutableList()
        for (extra in extraUrls) {
            val host = try { URL(extra).host.lowercase() } catch (_: Exception) { "" }
            if (host.isNotBlank()) {
                val baseDomain = rootCookieDomain(host)
                targets += extra to baseDomain
            }
        }

        for ((url, domain) in targets) {
            val header = try { manager.getCookie(url) } catch (_: Exception) { null }
            if (!header.isNullOrBlank()) {
                captured += domain to header
            }
        }

        val merged = mergeWebViewCookies(existing, captured)
        require(merged.isNotEmpty()) {
            "Nenhum cookie de sessão foi encontrado. Conclua o login na página antes de tocar em Salvar sessão."
        }
        val file = cookiesFile(context)
        file.parentFile?.mkdirs()
        file.writeText(formatNetscapeFile(merged), Charsets.UTF_8)
        return merged.size
    }

    fun clearAll(context: Context) {
        val file = cookiesFile(context)
        if (file.exists()) file.delete()
        try {
            val manager = CookieManager.getInstance()
            manager.removeAllCookies(null)
            manager.flush()
        } catch (_: Exception) {
        }
    }

    fun buildCookieHeaderForUrl(context: Context, url: String): String? {
        val file = cookiesFile(context)
        if (!file.exists()) return null
        return try {
            val cookies = parseNetscapeCookies(file.readText(Charsets.UTF_8))
            buildCookieHeader(cookies, url, System.currentTimeMillis() / 1000L)
        } catch (_: Exception) {
            null
        }
    }

    internal fun rootCookieDomain(host: String): String {
        val clean = host.trim().lowercase().removePrefix("www.").removePrefix("m.").removePrefix("mobile.")
        val parts = clean.split('.')
        return if (parts.size >= 2) ".${parts.takeLast(2).joinToString(".")}" else ".$clean"
    }

    internal fun mergeWebViewCookies(
        existing: List<NetscapeCookie>,
        domainHeaders: List<Pair<String, String>>,
        expirySeconds: Long = (System.currentTimeMillis() / 1000L) + 180L * 24L * 3600L
    ): List<NetscapeCookie> {
        val map = LinkedHashMap<String, NetscapeCookie>()
        for (c in existing) {
            map["${c.domain.lowercase()}|${c.path}|${c.name}"] = c
        }
        for ((domain, header) in domainHeaders) {
            val normDomain = if (domain.startsWith(".")) domain.lowercase() else ".${domain.lowercase()}"
            for (part in header.split(';')) {
                val trimmed = part.trim()
                val eq = trimmed.indexOf('=')
                if (eq <= 0) continue
                val name = trimmed.substring(0, eq).trim()
                val value = trimmed.substring(eq + 1).trim()
                if (name.isEmpty()) continue
                val cookie = NetscapeCookie(
                    domain = normDomain,
                    includeSubdomains = true,
                    path = "/",
                    secure = true,
                    expires = expirySeconds,
                    name = name,
                    value = value
                )
                map["$normDomain|/|$name"] = cookie
            }
        }
        return map.values.toList()
    }

    internal fun formatNetscapeFile(cookies: List<NetscapeCookie>): String {
        val sb = StringBuilder()
        sb.appendLine("# Netscape HTTP Cookie File")
        sb.appendLine("# Gerado localmente pelo SLT Downloader")
        for (c in cookies) {
            sb.append(c.domain).append('\t')
                .append(if (c.includeSubdomains) "TRUE" else "FALSE").append('\t')
                .append(c.path).append('\t')
                .append(if (c.secure) "TRUE" else "FALSE").append('\t')
                .append(c.expires).append('\t')
                .append(c.name).append('\t')
                .append(c.value).append('\n')
        }
        return sb.toString()
    }

    internal fun parseNetscapeCookies(text: String): List<NetscapeCookie> {
        if (text.isBlank()) return emptyList()
        val list = mutableListOf<NetscapeCookie>()
        val cleaned = text.trimStart('\uFEFF')
        for (rawLine in cleaned.lineSequence()) {
            var line = rawLine.trimEnd('\r')
            if (line.isBlank()) continue
            if (line.startsWith("#HttpOnly_", ignoreCase = true)) {
                line = line.substring("#HttpOnly_".length)
            } else if (line.startsWith("#")) {
                continue
            }
            val parts = line.split('\t')
            if (parts.size < 7) continue
            val domain = parts[0].trim()
            val includeSub = parts[1].trim().equals("TRUE", ignoreCase = true)
            val path = parts[2].trim().ifEmpty { "/" }
            val secure = parts[3].trim().equals("TRUE", ignoreCase = true)
            val expires = parts[4].trim().toLongOrNull() ?: 0L
            val name = parts[5].trim()
            val value = parts[6]
            if (domain.isBlank() || name.isBlank()) continue
            list += NetscapeCookie(domain, includeSub, path, secure, expires, name, value)
        }
        return list
    }

    internal fun buildCookieHeader(
        cookies: List<NetscapeCookie>,
        url: String,
        nowUnixSeconds: Long
    ): String? {
        val parsed = try { URL(url) } catch (_: Exception) { return null }
        val host = parsed.host.lowercase()
        val path = parsed.path.ifEmpty { "/" }
        val isHttps = parsed.protocol.equals("https", ignoreCase = true)

        val matched = LinkedHashMap<String, String>()
        for (c in cookies) {
            if (c.secure && !isHttps) continue
            if (c.expires > 0L && c.expires < nowUnixSeconds) continue
            if (!domainMatches(host, c.domain, c.includeSubdomains)) continue
            if (!pathMatches(path, c.path)) continue
            matched[c.name] = c.value
        }
        if (matched.isEmpty()) return null
        return matched.entries.joinToString("; ") { "${it.key}=${it.value}" }
    }

    private fun domainMatches(host: String, cookieDomain: String, includeSubdomains: Boolean): Boolean {
        val domain = cookieDomain.trim().trimStart('.').lowercase()
        if (domain.isEmpty()) return false
        if (host.equals(domain, ignoreCase = true)) return true
        if (includeSubdomains || cookieDomain.startsWith(".")) {
            return host.endsWith(".$domain", ignoreCase = true)
        }
        return false
    }

    private fun pathMatches(requestPath: String, cookiePath: String): Boolean {
        if (cookiePath == "/") return true
        if (!requestPath.startsWith(cookiePath)) return false
        return requestPath.length == cookiePath.length ||
            cookiePath.endsWith("/") ||
            requestPath[cookiePath.length] == '/'
    }
}

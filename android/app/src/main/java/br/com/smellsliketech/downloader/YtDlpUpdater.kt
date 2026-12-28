package br.com.smellsliketech.downloader

import android.content.Context
import com.yausername.youtubedl_android.YoutubeDL
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest

data class UpdateProgress(
    val percent: Float,
    val etaSeconds: Long?,
    val message: String,
    val done: Boolean = false,
    val ok: Boolean = false
)

data class ExtractorPluginSpec(
    val id: String,
    val relativePath: String,
    val sourceUrl: String
)

object YtDlpUpdater {
    private const val PREFS = "slt_downloader"
    private const val VERSION_KEY = "ytdlp_version"
    private const val LATEST_PAGE = "https://github.com/yt-dlp/yt-dlp/releases/latest"
    private const val LATEST_API = "https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest"

    val extractorPlugins: List<ExtractorPluginSpec> = listOf(
        ExtractorPluginSpec(
            id = "yt-dlp-threads",
            relativePath = "yt-dlp-threads/yt_dlp_plugins/extractor/threads.py",
            sourceUrl = "https://raw.githubusercontent.com/tribixbite/yt-dlp-threads/main/yt_dlp_plugins/extractor/threads.py"
        ),
        ExtractorPluginSpec(
            id = "slt-kwai",
            relativePath = "slt-kwai/yt_dlp_plugins/extractor/kwai.py",
            sourceUrl = "https://raw.githubusercontent.com/mikerock12/slt-downloader/main/shared/yt-dlp-plugins/slt-kwai/yt_dlp_plugins/extractor/kwai.py"
        ),
        ExtractorPluginSpec(
            id = "slt-audio-streaming",
            relativePath = "slt-audio-streaming/yt_dlp_plugins/extractor/audio_streaming.py",
            sourceUrl = "https://raw.githubusercontent.com/mikerock12/slt-downloader/main/shared/yt-dlp-plugins/slt-audio-streaming/yt_dlp_plugins/extractor/audio_streaming.py"
        )
    )

    fun installedVersion(context: Context): String? {
        val stored = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString(VERSION_KEY, null)
        if (!stored.isNullOrBlank()) return stored
        return YoutubeDL.version(context)
    }

    fun update(context: Context, onProgress: (UpdateProgress) -> Unit) {
        onProgress(UpdateProgress(2f, null, "Preparando plugins…"))
        val pluginRoot = PluginInstaller.install(context)
        var hadOfflineFallback = false

        try {
            updateYtDlp(context, onProgress)
        } catch (_: Exception) {
            hadOfflineFallback = true
            onProgress(UpdateProgress(74f, null, "Sem rede para atualizar o yt-dlp. Mantendo versão instalada."))
        }

        if (!updateExtractorPlugins(context, pluginRoot, onProgress)) {
            hadOfflineFallback = true
        }

        val finalMessage = if (hadOfflineFallback) {
            "Plugins prontos (sem rede para verificar todas as atualizações)."
        } else {
            "yt-dlp e plugins atualizados."
        }
        onProgress(UpdateProgress(100f, 0, finalMessage, done = true, ok = true))
    }

    private fun updateYtDlp(context: Context, onProgress: (UpdateProgress) -> Unit) {
        onProgress(UpdateProgress(6f, null, "Verificando atualização do yt-dlp…"))
        val latest = fetchLatest()
        val current = installedVersion(context)
        if (current == latest.tag) {
            onProgress(UpdateProgress(74f, null, "yt-dlp já está atualizado (${latest.tag})."))
            return
        }

        onProgress(UpdateProgress(10f, null, "Atualizando yt-dlp para ${latest.tag}…"))
        val temp = File(context.cacheDir, "yt-dlp-update.bin")
        try {
            download(latest.url, temp, 10f, 70f, onProgress)
            val expectedHash = tryFetchSha256(latest.sumsUrl, "yt-dlp")
            if (!expectedHash.isNullOrBlank()) {
                val actual = sha256File(temp)
                if (!actual.equals(expectedHash, ignoreCase = true)) {
                    error("O yt-dlp baixado não confere com o SHA-256 oficial.")
                }
            }
            val targetDir = File(File(context.noBackupFilesDir, YoutubeDL.baseName), YoutubeDL.ytdlpDirName)
            if (!targetDir.exists()) targetDir.mkdirs()
            val target = File(targetDir, YoutubeDL.ytdlpBin)
            temp.copyTo(target, overwrite = true)
            context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().putString(VERSION_KEY, latest.tag).apply()
            onProgress(UpdateProgress(74f, null, "yt-dlp atualizado (${latest.tag})."))
        } finally {
            if (temp.exists()) temp.delete()
        }
    }

    private fun updateExtractorPlugins(
        context: Context,
        pluginRoot: File,
        onProgress: (UpdateProgress) -> Unit
    ): Boolean {
        val prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        var allChecked = true
        val total = extractorPlugins.size.coerceAtLeast(1)

        extractorPlugins.forEachIndexed { index, spec ->
            val pct = 76f + ((index + 1).toFloat() / total.toFloat()) * 22f
            onProgress(UpdateProgress(pct - 4f, null, "Verificando plugin ${spec.id}…"))
            val target = File(pluginRoot, spec.relativePath)
            val etagKey = "plugin_etag_${spec.id}"
            val savedEtag = if (target.exists()) prefs.getString(etagKey, null) else null
            try {
                val result = fetchConditional(spec.sourceUrl, savedEtag)
                if (result.notModified) {
                    onProgress(UpdateProgress(pct, null, "Plugin ${spec.id} já está atualizado."))
                    return@forEachIndexed
                }
                val body = result.body
                if (!isValidExtractorScript(body)) {
                    allChecked = false
                    return@forEachIndexed
                }
                target.parentFile?.mkdirs()
                val tmp = File(target.parentFile, "${target.name}.download")
                tmp.writeText(body!!, Charsets.UTF_8)
                if (!tmp.renameTo(target)) {
                    tmp.copyTo(target, overwrite = true)
                    tmp.delete()
                }
                if (!result.etag.isNullOrBlank()) {
                    prefs.edit().putString(etagKey, result.etag).apply()
                }
                onProgress(UpdateProgress(pct, null, "Plugin ${spec.id} atualizado."))
            } catch (_: Exception) {
                allChecked = false
            }
        }
        return allChecked
    }

    private data class Latest(val tag: String, val url: String, val sumsUrl: String)

    private data class ConditionalResponse(val notModified: Boolean, val body: String?, val etag: String?)

    private fun fetchLatest(): Latest {
        val redirectedTag = tryFetchLatestTagViaRedirect()
        if (!redirectedTag.isNullOrBlank()) {
            val base = "https://github.com/yt-dlp/yt-dlp/releases/download/$redirectedTag"
            return Latest(redirectedTag, "$base/yt-dlp", "$base/SHA2-256SUMS")
        }

        val json = JSONObject(readText(LATEST_API))
        val tag = json.getString("tag_name")
        val assets = json.getJSONArray("assets")
        var binUrl: String? = null
        var sumsUrl = "https://github.com/yt-dlp/yt-dlp/releases/download/$tag/SHA2-256SUMS"
        for (i in 0 until assets.length()) {
            val asset = assets.getJSONObject(i)
            when (asset.getString("name")) {
                "yt-dlp" -> binUrl = asset.getString("browser_download_url")
                "SHA2-256SUMS" -> sumsUrl = asset.getString("browser_download_url")
            }
        }
        return Latest(tag, binUrl ?: error("A release do yt-dlp não trouxe o arquivo yt-dlp."), sumsUrl)
    }

    private fun tryFetchLatestTagViaRedirect(): String? {
        return try {
            val connection = URL(LATEST_PAGE).openConnection() as HttpURLConnection
            try {
                connection.requestMethod = "HEAD"
                connection.instanceFollowRedirects = false
                connection.connectTimeout = 10000
                connection.readTimeout = 15000
                connection.setRequestProperty("User-Agent", "SLTDownloader/${BuildConfig.VERSION_NAME}")
                connection.connect()
                val location = connection.getHeaderField("Location")
                parseTagFromReleaseUrl(location)
            } finally {
                connection.disconnect()
            }
        } catch (_: Exception) {
            null
        }
    }

    private fun tryFetchSha256(sumsUrl: String, assetName: String): String? {
        return try {
            parseSha256ForAsset(readText(sumsUrl), assetName)
        } catch (_: Exception) {
            null
        }
    }

    internal fun parseTagFromReleaseUrl(url: String?): String? {
        if (url.isNullOrBlank()) return null
        val match = Regex("""/releases/tag/([^/?#]+)""", RegexOption.IGNORE_CASE).find(url)
        return match?.groupValues?.get(1)?.trim()?.takeIf { it.isNotEmpty() }
    }

    internal fun parseSha256ForAsset(sumsText: String, assetName: String): String? {
        val pattern = Regex("""^([A-Fa-f0-9]{64})\s+\*?${Regex.escape(assetName)}$""")
        for (line in sumsText.lineSequence()) {
            val match = pattern.matchEntire(line.trim())
            if (match != null) return match.groupValues[1]
        }
        return null
    }

    internal fun isValidExtractorScript(content: String?): Boolean {
        if (content.isNullOrBlank() || content.length < 100) return false
        val trimmed = content.trimStart()
        if (trimmed.startsWith("<!DOCTYPE", ignoreCase = true) || trimmed.startsWith("<html", ignoreCase = true)) {
            return false
        }
        return content.contains("InfoExtractor")
    }

    private fun sha256File(file: File): String {
        val digest = MessageDigest.getInstance("SHA-256")
        file.inputStream().use { input ->
            val buf = ByteArray(32 * 1024)
            while (true) {
                val read = input.read(buf)
                if (read <= 0) break
                digest.update(buf, 0, read)
            }
        }
        return digest.digest().joinToString("") { "%02x".format(it) }
    }

    private fun fetchConditional(url: String, etag: String?): ConditionalResponse {
        val connection = open(url, ifNoneMatch = etag, accept = "*/*")
        try {
            if (connection.responseCode == HttpURLConnection.HTTP_NOT_MODIFIED) {
                return ConditionalResponse(notModified = true, body = null, etag = etag)
            }
            val body = connection.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
            val newEtag = connection.getHeaderField("ETag")
            return ConditionalResponse(notModified = false, body = body, etag = newEtag)
        } finally {
            connection.disconnect()
        }
    }

    private fun readText(url: String): String {
        val connection = open(url)
        try {
            return connection.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
        } finally {
            connection.disconnect()
        }
    }

    private fun download(
        url: String,
        dest: File,
        fromPercent: Float,
        toPercent: Float,
        onProgress: (UpdateProgress) -> Unit
    ) {
        val connection = open(url, accept = "*/*")
        try {
            val total = connection.contentLengthLong
            val started = System.currentTimeMillis()
            connection.inputStream.use { input ->
                dest.outputStream().use { output ->
                    val buffer = ByteArray(32 * 1024)
                    var readTotal = 0L
                    while (true) {
                        val read = input.read(buffer)
                        if (read <= 0) break
                        output.write(buffer, 0, read)
                        readTotal += read
                        val elapsed = (System.currentTimeMillis() - started).coerceAtLeast(1L)
                        val speed = readTotal * 1000.0 / elapsed
                        val known = total > 0
                        val percent = if (known) {
                            fromPercent + (readTotal.toFloat() / total.toFloat()) * (toPercent - fromPercent)
                        } else {
                            (fromPercent + toPercent) / 2f
                        }
                        val remaining = if (known && speed > 1) ((total - readTotal) / speed).toLong() else null
                        onProgress(
                            UpdateProgress(
                                percent.coerceIn(fromPercent, toPercent),
                                remaining,
                                "Baixando atualização do yt-dlp…"
                            )
                        )
                    }
                }
            }
        } finally {
            connection.disconnect()
        }
    }

    private fun open(
        url: String,
        ifNoneMatch: String? = null,
        accept: String = "application/vnd.github+json"
    ): HttpURLConnection {
        var current = url
        repeat(5) {
            val connection = URL(current).openConnection() as HttpURLConnection
            connection.instanceFollowRedirects = false
            connection.connectTimeout = 15000
            connection.readTimeout = 30000
            connection.setRequestProperty("User-Agent", "SLTDownloader/${BuildConfig.VERSION_NAME}")
            connection.setRequestProperty("Accept", accept)
            if (!ifNoneMatch.isNullOrBlank()) {
                connection.setRequestProperty("If-None-Match", ifNoneMatch)
            }
            connection.connect()
            val code = connection.responseCode
            if (code == HttpURLConnection.HTTP_NOT_MODIFIED) {
                return connection
            }
            if (code in 300..399) {
                val next = connection.getHeaderField("Location") ?: error("Redirecionamento sem destino.")
                connection.disconnect()
                current = if (next.startsWith("http")) next else URL(URL(current), next).toString()
                return@repeat
            }
            if (code !in 200..299) {
                connection.disconnect()
                error("Não foi possível consultar a atualização ($code).")
            }
            return connection
        }
        error("Muitos redirecionamentos ao atualizar plugins.")
    }
}

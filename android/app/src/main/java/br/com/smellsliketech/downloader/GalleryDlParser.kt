package br.com.smellsliketech.downloader

import org.json.JSONArray
import org.json.JSONObject
import java.net.URL
import kotlin.math.roundToInt

data class GalleryDlResult(
    val entries: List<CarouselEntry>,
    val errorType: String? = null,
    val errorMessage: String? = null,
    val requiresAuth: Boolean = false
)

object GalleryDlParser {
    private val imageExtensions = setOf("jpg", "jpeg", "png", "webp", "gif", "bmp", "avif", "heic", "heif")
    private val videoExtensions = setOf("mp4", "mkv", "webm", "mov", "m4v", "ts", "m3u8", "flv", "avi")
    private val audioExtensions = setOf("mp3", "m4a", "ogg", "opus", "flac", "wav", "aac")

    fun parseDumpJson(output: String): GalleryDlResult {
        if (output.isBlank()) return GalleryDlResult(emptyList())
        val start = output.indexOf('[')
        val end = output.lastIndexOf(']')
        if (start < 0 || end <= start) return GalleryDlResult(emptyList())

        val jsonSlice = output.substring(start, end + 1)
        return try {
            val root = JSONArray(jsonSlice)
            val entries = mutableListOf<CarouselEntry>()
            val seenUrls = HashSet<String>()
            var fallbackTitle: String? = null
            var errorType: String? = null
            var errorMessage: String? = null
            var requiresAuth = false

            for (i in 0 until root.length()) {
                val item = root.optJSONArray(i) ?: continue
                if (item.length() < 2) continue
                val code = item.optInt(0, Int.MIN_VALUE)
                if (code == Int.MIN_VALUE) continue

                if (code == -1) {
                    val errObj = item.optJSONObject(1) ?: continue
                    errorType = optCleanString(errObj, "error")
                    errorMessage = optCleanString(errObj, "message")
                    if (looksLikeAuthError(errorType, errorMessage)) requiresAuth = true
                    continue
                }

                if (code == 2) {
                    val metaObj = item.optJSONObject(1)
                    if (fallbackTitle == null && metaObj != null) {
                        fallbackTitle = extractTitle(metaObj)
                    }
                    continue
                }

                if (code == 3 && item.length() >= 3) {
                    val rawUrl = item.optString(1, "").trim()
                    if (rawUrl.isEmpty()) continue
                    val isYtdlWrapped = rawUrl.startsWith("ytdl:", ignoreCase = true)
                    val mediaUrl = if (isYtdlWrapped) rawUrl.substring("ytdl:".length).trim() else rawUrl
                    if (!mediaUrl.startsWith("http://", ignoreCase = true) &&
                        !mediaUrl.startsWith("https://", ignoreCase = true)
                    ) continue
                    if (!seenUrls.add(mediaUrl.lowercase())) continue

                    val meta = item.optJSONObject(2)
                    val ext = (meta?.let { optCleanString(it, "extension") } ?: guessExtensionFromUrl(mediaUrl) ?: "").lowercase()
                    var isImage = !isYtdlWrapped && ext in imageExtensions
                    val isVideo = isYtdlWrapped || ext in videoExtensions || ext in audioExtensions
                    if (!isImage && !isVideo) {
                        val typeHint = meta?.let { optCleanString(it, "type") ?: optCleanString(it, "typename") }.orEmpty()
                        isImage = !typeHint.contains("video", ignoreCase = true)
                    }

                    val title = meta?.let { extractTitle(it) } ?: fallbackTitle ?: "Mídia"
                    val id = meta?.let {
                        optCleanString(it, "media_id")
                            ?: optCleanString(it, "post_id")
                            ?: optCleanString(it, "id")
                            ?: optCleanString(it, "filename")
                    } ?: (entries.size + 1).toString()
                    val width = meta?.let { optPositiveInt(it, "width") }
                    val height = meta?.let { optPositiveInt(it, "height") }
                    val duration = meta?.let { optPositiveInt(it, "duration") }
                    val thumb = if (isImage) {
                        mediaUrl
                    } else {
                        meta?.let {
                            optCleanString(it, "display_url")
                                ?: optCleanString(it, "thumbnail")
                                ?: optCleanString(it, "preview_url")
                        }
                    }

                    entries += CarouselEntry(
                        playlistIndex = entries.size + 1,
                        id = id,
                        title = title,
                        thumbnailUrl = thumb,
                        width = width,
                        height = height,
                        durationSeconds = duration,
                        totalSlides = 0,
                        isImage = isImage,
                        directMediaUrl = mediaUrl,
                        kindBadge = if (isImage) "Foto" else "Vídeo"
                    )
                }
            }

            val total = entries.size
            GalleryDlResult(
                entries = entries.map { it.copy(totalSlides = total) },
                errorType = errorType,
                errorMessage = errorMessage,
                requiresAuth = requiresAuth
            )
        } catch (_: Exception) {
            GalleryDlResult(emptyList())
        }
    }

    fun filterByMode(result: GalleryDlResult, mode: DownloadMode): List<CarouselEntry> {
        if (result.entries.isEmpty()) return emptyList()
        if (mode == DownloadMode.IMAGE) {
            val images = result.entries.filter { it.isImage }
            if (images.isNotEmpty()) return reindex(images)
            val thumbs = result.entries
                .filter { !it.thumbnailUrl.isNullOrBlank() }
                .map { it.copy(isImage = true, directMediaUrl = it.thumbnailUrl, kindBadge = "Capa do vídeo") }
            return reindex(thumbs)
        }
        return reindex(result.entries.filter { !it.isImage })
    }

    private fun reindex(items: List<CarouselEntry>): List<CarouselEntry> {
        val total = items.size
        return items.mapIndexed { idx, item -> item.copy(playlistIndex = idx + 1, totalSlides = total) }
    }

    private fun looksLikeAuthError(errorType: String?, message: String?): Boolean {
        val combined = "${errorType.orEmpty()} ${message.orEmpty()}"
        return combined.contains("AuthenticationError", ignoreCase = true) ||
            combined.contains("AuthorizationError", ignoreCase = true) ||
            combined.contains("401", ignoreCase = true) ||
            combined.contains("403", ignoreCase = true) ||
            combined.contains("login", ignoreCase = true) ||
            combined.contains("logged in", ignoreCase = true) ||
            combined.contains("private", ignoreCase = true) ||
            combined.contains("cookies", ignoreCase = true)
    }

    private fun extractTitle(meta: JSONObject): String? {
        val candidates = listOf(
            optCleanString(meta, "title"),
            optCleanString(meta, "description"),
            optCleanString(meta, "caption"),
            optCleanString(meta, "content"),
            optCleanString(meta, "fullname"),
            optCleanString(meta, "username"),
            optCleanString(meta, "filename")
        )
        for (raw in candidates) {
            if (raw.isNullOrBlank()) continue
            val single = raw.replace(Regex("""\s+"""), " ").trim()
            if (single.isNotEmpty()) return if (single.length > 90) single.substring(0, 90).trim() else single
        }
        return null
    }

    private fun guessExtensionFromUrl(url: String): String? {
        return try {
            val path = URL(url).path
            val dot = path.lastIndexOf('.')
            if (dot in 0 until path.length - 1) path.substring(dot + 1) else null
        } catch (_: Exception) {
            null
        }
    }

    private fun optCleanString(obj: JSONObject, key: String): String? {
        if (!obj.has(key) || obj.isNull(key)) return null
        val v = obj.optString(key, "").trim()
        return if (v.isEmpty() || v.equals("null", ignoreCase = true)) null else v
    }

    private fun optPositiveInt(obj: JSONObject, key: String): Int? {
        if (!obj.has(key) || obj.isNull(key)) return null
        val v = obj.optDouble(key, Double.NaN)
        if (v.isNaN() || v <= 0.0) return null
        return v.roundToInt()
    }
}

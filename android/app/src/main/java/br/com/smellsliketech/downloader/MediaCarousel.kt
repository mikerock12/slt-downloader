package br.com.smellsliketech.downloader

import org.json.JSONObject
import kotlin.math.roundToInt

data class DownloadTarget(
    val url: String,
    val playlistIndex: Int? = null,
    val displayLabel: String? = null,
    val directMediaUrl: String? = null,
    val suggestedTitle: String? = null
) {
    val queueText: String get() = displayLabel?.takeIf { it.isNotBlank() } ?: url
}

data class CarouselEntry(
    val playlistIndex: Int,
    val id: String,
    val title: String,
    val thumbnailUrl: String?,
    val width: Int?,
    val height: Int?,
    val durationSeconds: Int?,
    val totalSlides: Int,
    val isImage: Boolean = false,
    val directMediaUrl: String? = null,
    val kindBadge: String? = null
) {
    val summary: String
        get() {
            val parts = mutableListOf<String>()
            if (!kindBadge.isNullOrBlank()) parts += kindBadge
            parts += if (totalSlides > 1) "Item $playlistIndex de $totalSlides" else "Item $playlistIndex"
            if (width != null && width > 0 && height != null && height > 0) {
                parts += "${width}×${height}"
            }
            if (durationSeconds != null && durationSeconds > 0) {
                val h = durationSeconds / 3600
                val m = (durationSeconds % 3600) / 60
                val s = durationSeconds % 60
                parts += if (h > 0) "%d:%02d:%02d".format(h, m, s) else "%d:%02d".format(m, s)
            }
            return parts.joinToString(" · ")
        }
}

data class CarouselInspection(
    val isMultiItem: Boolean,
    val collectionTitle: String?,
    val totalEntries: Int,
    val skippedNonVideoCount: Int,
    val entries: List<CarouselEntry>,
    val canonicalUrl: String? = null,
    val isImageCollection: Boolean = false
)

object MediaCarousel {
    private val socialMultiMediaPattern = Regex(
        """^https?://(?:www\.|m\.|mobile\.)?(?:instagram\.com/(?:p|reel|reels|stories|highlights|share)/|instagr\.am/|ig\.me/|threads\.(?:net|com)/|(?:x|twitter)\.com/[^/?#]+/status/|t\.co/|(?:web\.)?facebook\.com/(?:stories|posts|share|reel|watch|photo|story\.php|permalink\.php)|fb\.watch/|snapchat\.com/(?:stories|spotlight|add)/|bsky\.app/profile/[^/?#]+/post/|tiktok\.com/(?:@[^/?#]+/(?:photo|video)/|t/)|(?:vm|vt)\.tiktok\.com/|reddit\.com/r/[^/?#]+/comments/)""",
        RegexOption.IGNORE_CASE
    )

    fun mayContainMultipleVideos(url: String): Boolean =
        url.trim().isNotEmpty() && socialMultiMediaPattern.containsMatchIn(url.trim())

    fun parseDumpJson(output: String): CarouselInspection {
        val jsonLine = output.lineSequence()
            .map { it.trim() }
            .lastOrNull { it.startsWith("{") && it.endsWith("}") }
            ?: return CarouselInspection(false, null, 0, 0, emptyList())

        val root = try {
            JSONObject(jsonLine)
        } catch (_: Exception) {
            return CarouselInspection(false, null, 0, 0, emptyList())
        }

        val canonical = root.optString("webpage_url", "").trim().ifEmpty { null }
        val type = root.optString("_type", "")
        val collectionTitle = root.optString("title", "").trim().ifEmpty { null }
        if (!type.equals("playlist", ignoreCase = true) && !type.equals("multi_video", ignoreCase = true)) {
            return CarouselInspection(false, collectionTitle, 1, 0, emptyList(), canonical)
        }

        val entriesArray = root.optJSONArray("entries")
            ?: return CarouselInspection(false, collectionTitle, 0, 0, emptyList(), canonical)

        val total = entriesArray.length()
        val entries = mutableListOf<CarouselEntry>()
        var skipped = 0

        for (i in 0 until total) {
            if (entriesArray.isNull(i)) {
                skipped++
                continue
            }
            val item = entriesArray.optJSONObject(i)
            if (item == null || !hasDownloadableMedia(item)) {
                skipped++
                continue
            }

            val playlistIndex = optPositiveInt(item, "playlist_index") ?: (i + 1)
            val id = item.optString("id", "").trim().ifEmpty { playlistIndex.toString() }
            val title = item.optString("title", "").trim().ifEmpty { collectionTitle ?: "Vídeo $playlistIndex" }
            val thumbnail = pickThumbnail(item)
            val width = optPositiveInt(item, "width")
            val height = optPositiveInt(item, "height")
            val duration = optPositiveInt(item, "duration")

            entries += CarouselEntry(
                playlistIndex = playlistIndex,
                id = id,
                title = title,
                thumbnailUrl = thumbnail,
                width = width,
                height = height,
                durationSeconds = duration,
                totalSlides = total
            )
        }

        return CarouselInspection(
            isMultiItem = true,
            collectionTitle = collectionTitle,
            totalEntries = total,
            skippedNonVideoCount = skipped,
            entries = entries,
            canonicalUrl = canonical
        )
    }

    fun extractThumbnailsFromDumpJson(output: String): List<CarouselEntry> {
        val jsonLine = output.lineSequence()
            .map { it.trim() }
            .lastOrNull { it.startsWith("{") && it.endsWith("}") }
            ?: return emptyList()

        val root = try {
            JSONObject(jsonLine)
        } catch (_: Exception) {
            return emptyList()
        }

        val rootTitle = root.optString("title", "").trim().ifEmpty { "Imagem" }
        val entriesArray = root.optJSONArray("entries")
        if (entriesArray != null && entriesArray.length() > 0) {
            val total = entriesArray.length()
            val results = mutableListOf<CarouselEntry>()
            for (i in 0 until total) {
                val item = entriesArray.optJSONObject(i) ?: continue
                val thumb = pickThumbnail(item) ?: continue
                val idx = optPositiveInt(item, "playlist_index") ?: (i + 1)
                val id = item.optString("id", "").trim().ifEmpty { idx.toString() }
                val title = item.optString("title", "").trim().ifEmpty { rootTitle }
                results += CarouselEntry(
                    playlistIndex = idx,
                    id = id,
                    title = title,
                    thumbnailUrl = thumb,
                    width = optPositiveInt(item, "width"),
                    height = optPositiveInt(item, "height"),
                    durationSeconds = null,
                    totalSlides = total,
                    isImage = true,
                    directMediaUrl = thumb,
                    kindBadge = "Capa"
                )
            }
            if (results.isNotEmpty()) return results
        }

        val singleThumb = pickThumbnail(root) ?: return emptyList()
        return listOf(
            CarouselEntry(
                playlistIndex = 1,
                id = root.optString("id", "").trim().ifEmpty { "1" },
                title = rootTitle,
                thumbnailUrl = singleThumb,
                width = optPositiveInt(root, "width"),
                height = optPositiveInt(root, "height"),
                durationSeconds = null,
                totalSlides = 1,
                isImage = true,
                directMediaUrl = singleThumb,
                kindBadge = "Imagem"
            )
        )
    }

    private fun hasDownloadableMedia(item: JSONObject): Boolean {
        val formats = item.optJSONArray("formats")
        if (formats != null && formats.length() > 0) return true
        return item.optString("url", "").trim().isNotEmpty()
    }

    private fun pickThumbnail(item: JSONObject): String? {
        val direct = item.optString("thumbnail", "").trim()
        if (direct.isNotEmpty() && !direct.equals("null", ignoreCase = true)) return direct
        val thumbs = item.optJSONArray("thumbnails") ?: return null
        for (i in thumbs.length() - 1 downTo 0) {
            val url = thumbs.optJSONObject(i)?.optString("url", "")?.trim()
            if (!url.isNullOrEmpty()) return url
        }
        return null
    }

    private fun optPositiveInt(obj: JSONObject, key: String): Int? {
        if (!obj.has(key) || obj.isNull(key)) return null
        val value = obj.optDouble(key, Double.NaN)
        if (value.isNaN() || value <= 0.0) return null
        return value.roundToInt()
    }
}

package br.com.smellsliketech.downloader

import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayInputStream
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder
import java.util.Base64
import java.util.zip.GZIPInputStream

object ImageExtractor {
    private val directImageExt = Regex("""\.(?:jpe?g|png|webp|gif|bmp|avif)(?:[?#].*)?$""", RegexOption.IGNORE_CASE)
    private val instagramPostPattern = Regex("""^https?://(?:www\.|m\.)?instagram\.com/(?:p|reel|reels|tv)/([A-Za-z0-9_-]+)""", RegexOption.IGNORE_CASE)
    private val twitterStatusPattern = Regex("""^https?://(?:www\.|mobile\.)?(?:x|twitter)\.com/([^/?#]+)/status/(\d+)""", RegexOption.IGNORE_CASE)
    private val blueskyPostPattern = Regex("""^https?://(?:www\.)?bsky\.app/profile/([^/?#]+)/post/([A-Za-z0-9]+)""", RegexOption.IGNORE_CASE)
    private val redditPostPattern = Regex("""^https?://(?:www\.|old\.|m\.)?reddit\.com/r/[^/?#]+/comments/[A-Za-z0-9]+""", RegexOption.IGNORE_CASE)

    fun extract(
        url: String,
        ytDlpDumpFallback: ((String) -> String)? = null,
        galleryDlDumpFallback: ((String) -> String)? = null,
        cookieHeaderProvider: ((String) -> String?)? = null
    ): CarouselInspection {
        val resolved = UrlResolver.resolve(url, cookieHeaderProvider)

        if (directImageExt.containsMatchIn(resolved)) {
            val name = URL(resolved).path.substringAfterLast('/').substringBeforeLast('.').ifBlank { "Imagem" }
            val entry = CarouselEntry(1, "1", name, resolved, null, null, null, 1, true, resolved, "Imagem")
            return wrap(listOf(entry), name, resolved)
        }

        instagramPostPattern.find(resolved)?.let { match ->
            val code = match.groupValues[1]
            val entries = tryExtractInstagram(code, cookieHeaderProvider)
            if (entries.isNotEmpty()) return wrap(entries, entries.first().title, resolved)
        }

        twitterStatusPattern.find(resolved)?.let { match ->
            val entries = tryExtractTwitter(match.groupValues[1], match.groupValues[2])
            if (entries.isNotEmpty()) return wrap(entries, entries.first().title, resolved)
        }

        blueskyPostPattern.find(resolved)?.let { match ->
            val entries = tryExtractBluesky(match.groupValues[1], match.groupValues[2])
            if (entries.isNotEmpty()) return wrap(entries, entries.first().title, resolved)
        }

        if (redditPostPattern.containsMatchIn(resolved)) {
            val entries = tryExtractReddit(resolved)
            if (entries.isNotEmpty()) return wrap(entries, entries.first().title, resolved)
        }

        if (UrlResolver.isGoogleSearchUrl(resolved)) {
            val googleEntries = parseGoogleShareSearchUrl(resolved)
            if (googleEntries.isNotEmpty()) return wrap(googleEntries, googleEntries.first().title, resolved)
            return CarouselInspection(true, null, 0, 0, emptyList(), resolved, isImageCollection = true)
        }

        var galleryDlAuthRequired = false
        if (galleryDlDumpFallback != null) {
            try {
                val gdlJson = galleryDlDumpFallback(resolved)
                val gdlResult = GalleryDlParser.parseDumpJson(gdlJson)
                galleryDlAuthRequired = gdlResult.requiresAuth
                val gdlImages = GalleryDlParser.filterByMode(gdlResult, DownloadMode.IMAGE)
                if (gdlImages.isNotEmpty()) return wrap(gdlImages, gdlImages.first().title, resolved)
            } catch (_: Exception) {
            }
        }

        val httpEntries = tryExtractFromHttp(resolved, cookieHeaderProvider)
        if (httpEntries.isNotEmpty()) return wrap(httpEntries, httpEntries.first().title, resolved)

        if (ytDlpDumpFallback != null) {
            try {
                val dump = ytDlpDumpFallback(resolved)
                val thumbs = MediaCarousel.extractThumbnailsFromDumpJson(dump)
                if (thumbs.isNotEmpty()) return wrap(thumbs, thumbs.first().title, resolved)
            } catch (_: Exception) {
            }
        }

        if (galleryDlAuthRequired) {
            error("Este post, story ou perfil exige login na rede social. Toque em Contas para entrar na sua conta e tente novamente.")
        }

        return CarouselInspection(true, null, 0, 0, emptyList(), resolved, isImageCollection = true)
    }

    internal fun parseInstagramEmbedHtml(htmlBody: String, shortcode: String): List<CarouselEntry> {
        val match = Regex(""""contextJSON"\s*:\s*"((?:\\.|[^"\\])*)"""").find(htmlBody)
        if (match != null) {
            try {
                val unescaped = JSONObject("""{"v":"${match.groupValues[1]}"}""").getString("v")
                val ctx = JSONObject(unescaped)
                val media = ctx.optJSONObject("gql_data")?.optJSONObject("shortcode_media")
                if (media != null) {
                    val owner = media.optJSONObject("owner")?.optString("username", "")?.trim().orEmpty()
                    val baseTitle = if (owner.isNotEmpty()) "Post de $owner" else "Instagram $shortcode"
                    val edges = media.optJSONObject("edge_sidecar_to_children")?.optJSONArray("edges")
                    if (edges != null && edges.length() > 0) {
                        val total = edges.length()
                        val list = mutableListOf<CarouselEntry>()
                        for (i in 0 until total) {
                            val node = edges.optJSONObject(i)?.optJSONObject("node") ?: continue
                            val url = node.optString("display_url", "").trim()
                            if (url.isEmpty()) continue
                            val isVideo = node.optBoolean("is_video", false)
                            val dim = node.optJSONObject("dimensions")
                            val w = dim?.optInt("width", 0)?.takeIf { it > 0 }
                            val h = dim?.optInt("height", 0)?.takeIf { it > 0 }
                            val id = node.optString("shortcode", "").trim().ifEmpty { (i + 1).toString() }
                            list += CarouselEntry(
                                playlistIndex = i + 1,
                                id = id,
                                title = baseTitle,
                                thumbnailUrl = url,
                                width = w,
                                height = h,
                                durationSeconds = null,
                                totalSlides = total,
                                isImage = true,
                                directMediaUrl = url,
                                kindBadge = if (isVideo) "Capa do vídeo" else "Foto"
                            )
                        }
                        if (list.isNotEmpty()) return list
                    }
                    val singleUrl = media.optString("display_url", "").trim()
                    if (singleUrl.isNotEmpty()) {
                        val isVideo = media.optBoolean("is_video", false)
                        val dim = media.optJSONObject("dimensions")
                        return listOf(
                            CarouselEntry(
                                playlistIndex = 1,
                                id = shortcode,
                                title = baseTitle,
                                thumbnailUrl = singleUrl,
                                width = dim?.optInt("width", 0)?.takeIf { it > 0 },
                                height = dim?.optInt("height", 0)?.takeIf { it > 0 },
                                durationSeconds = null,
                                totalSlides = 1,
                                isImage = true,
                                directMediaUrl = singleUrl,
                                kindBadge = if (isVideo) "Capa do vídeo" else "Foto"
                            )
                        )
                    }
                }
            } catch (_: Exception) {
            }
        }

        val imgMatch = Regex("""<img[^>]+class="EmbeddedMediaImage"[^>]+src="([^"]+)"""", RegexOption.IGNORE_CASE).find(htmlBody)
        if (imgMatch != null) {
            val url = decodeHtml(imgMatch.groupValues[1])
            return listOf(CarouselEntry(1, shortcode, "Instagram $shortcode", url, null, null, null, 1, true, url, "Foto"))
        }
        return emptyList()
    }

    internal fun parseFxTwitterJson(jsonBody: String, tweetId: String): List<CarouselEntry> {
        return try {
            val tweet = JSONObject(jsonBody).optJSONObject("tweet") ?: return emptyList()
            val author = tweet.optJSONObject("author")?.let {
                it.optString("screen_name", "").ifBlank { it.optString("name", "") }
            }.orEmpty().trim()
            val title = if (author.isNotEmpty()) "Post de $author" else "X $tweetId"
            val media = tweet.optJSONObject("media") ?: return emptyList()
            val list = mutableListOf<CarouselEntry>()
            val photos = media.optJSONArray("photos")
            if (photos != null) {
                val total = photos.length()
                for (i in 0 until total) {
                    val p = photos.optJSONObject(i) ?: continue
                    val url = p.optString("url", "").trim()
                    if (url.isEmpty()) continue
                    list += CarouselEntry(
                        i + 1, "${tweetId}_${i + 1}", title, url,
                        p.optInt("width", 0).takeIf { it > 0 },
                        p.optInt("height", 0).takeIf { it > 0 },
                        null, total, true, url, "Foto"
                    )
                }
            }
            if (list.isEmpty()) {
                val videos = media.optJSONArray("videos")
                if (videos != null) {
                    val total = videos.length()
                    for (i in 0 until total) {
                        val v = videos.optJSONObject(i) ?: continue
                        val url = v.optString("thumbnail_url", "").trim()
                        if (url.isEmpty()) continue
                        list += CarouselEntry(
                            i + 1, "${tweetId}_v${i + 1}", title, url,
                            v.optInt("width", 0).takeIf { it > 0 },
                            v.optInt("height", 0).takeIf { it > 0 },
                            null, total, true, url, "Capa do vídeo"
                        )
                    }
                }
            }
            list
        } catch (_: Exception) {
            emptyList()
        }
    }

    internal fun parseBlueskyThreadJson(jsonBody: String, rkey: String): List<CarouselEntry> {
        return try {
            val post = JSONObject(jsonBody).optJSONObject("thread")?.optJSONObject("post") ?: return emptyList()
            val handle = post.optJSONObject("author")?.optString("handle", "")?.trim().orEmpty()
            val title = if (handle.isNotEmpty()) "Post de $handle" else "Bluesky $rkey"
            val embed = post.optJSONObject("embed") ?: return emptyList()
            val images = embed.optJSONArray("images")
                ?: embed.optJSONObject("media")?.optJSONArray("images")
                ?: return emptyList()
            val total = images.length()
            val list = mutableListOf<CarouselEntry>()
            for (i in 0 until total) {
                val img = images.optJSONObject(i) ?: continue
                val url = img.optString("fullsize", "").ifBlank { img.optString("thumb", "") }.trim()
                if (url.isEmpty()) continue
                val ar = img.optJSONObject("aspectRatio")
                list += CarouselEntry(
                    i + 1, "${rkey}_${i + 1}", title, url,
                    ar?.optInt("width", 0)?.takeIf { it > 0 },
                    ar?.optInt("height", 0)?.takeIf { it > 0 },
                    null, total, true, url, "Foto"
                )
            }
            list
        } catch (_: Exception) {
            emptyList()
        }
    }

    internal fun parseGoogleShareSearchUrl(url: String): List<CarouselEntry> {
        val parsed = try { URL(url) } catch (_: Exception) { return emptyList() }
        val query = parsed.query.orEmpty()
        val imgUrl = UrlResolver.extractQueryParam(query, "imgurl")
        val queryTitle = UrlResolver.extractQueryParam(query, "q")?.ifBlank { null } ?: "Imagem"
        if (!imgUrl.isNullOrBlank() &&
            (imgUrl.startsWith("http://", ignoreCase = true) || imgUrl.startsWith("https://", ignoreCase = true))
        ) {
            return listOf(CarouselEntry(1, "1", queryTitle, imgUrl, null, null, null, 1, true, imgUrl, "Imagem"))
        }

        val shmd = UrlResolver.extractQueryParam(query, "shmd") ?: return emptyList()
        return try {
            val pad = (4 - shmd.length % 4) % 4
            val padded = shmd + "=".repeat(pad)
            val compressed = Base64.getUrlDecoder().decode(padded)
            val text = GZIPInputStream(ByteArrayInputStream(compressed)).bufferedReader(Charsets.UTF_8).use { it.readText() }
            val seen = linkedSetOf<String>()
            val pattern = Regex("""https?://[^\u0000-\u001F\s"'<>]+""")
            for (m in pattern.findAll(text)) {
                val found = m.value.trimEnd('*', '.', ',', ';')
                seen.add(found)
            }
            val list = seen.toList()
            list.mapIndexed { idx, found ->
                CarouselEntry(idx + 1, (idx + 1).toString(), queryTitle, found, null, null, null, list.size, true, found, "Imagem")
            }
        } catch (_: Exception) {
            emptyList()
        }
    }

    internal fun parseOpenGraphHtml(htmlBody: String): List<CarouselEntry> {
        val title = extractMeta(htmlBody, "og:title", "twitter:title").ifBlank {
            Regex("""<title[^>]*>(.*?)</title>""", setOf(RegexOption.IGNORE_CASE, RegexOption.DOT_MATCHES_ALL))
                .find(htmlBody)?.groupValues?.get(1)?.let { decodeHtml(it).trim() }.orEmpty().ifBlank { "Imagem" }
        }
        val seen = linkedSetOf<String>()
        for (meta in listOf("og:image:secure_url", "og:image", "twitter:image:src", "twitter:image")) {
            val pattern = Regex(
                """<meta[^>]+(?:property|name)=["']${Regex.escape(meta)}["'][^>]+content=["']([^"']+)["']""",
                RegexOption.IGNORE_CASE
            )
            for (m in pattern.findAll(htmlBody)) {
                val candidate = decodeHtml(m.groupValues[1]).trim()
                if (candidate.startsWith("http://", ignoreCase = true) || candidate.startsWith("https://", ignoreCase = true)) {
                    seen.add(candidate)
                }
            }
        }
        val urls = seen.toList()
        return urls.mapIndexed { i, u ->
            CarouselEntry(i + 1, (i + 1).toString(), title, u, null, null, null, urls.size, true, u, "Imagem")
        }
    }

    private fun tryExtractInstagram(shortcode: String, cookieHeaderProvider: ((String) -> String?)?): List<CarouselEntry> {
        val url = "https://www.instagram.com/p/$shortcode/embed/captioned/"
        return fetchText(url, "curl/8.7.1", cookieHeaderProvider?.invoke(url))
            ?.let { parseInstagramEmbedHtml(it, shortcode) }.orEmpty()
    }

    private fun tryExtractTwitter(user: String, id: String): List<CarouselEntry> =
        fetchText("https://api.fxtwitter.com/$user/status/$id", "SLTDownloader/1.5.0")
            ?.let { parseFxTwitterJson(it, id) }.orEmpty()

    private fun tryExtractBluesky(handle: String, rkey: String): List<CarouselEntry> {
        val encoded = URLEncoder.encode("at://$handle/app.bsky.feed.post/$rkey", "UTF-8")
        return fetchText("https://public.api.bsky.app/xrpc/app.bsky.feed.getPostThread?uri=$encoded&depth=0", "SLTDownloader/1.5.0")
            ?.let { parseBlueskyThreadJson(it, rkey) }.orEmpty()
    }

    private fun tryExtractReddit(url: String): List<CarouselEntry> {
        val clean = url.substringBefore('?').trimEnd('/') + ".json?raw_json=1"
        val body = fetchText(clean, "SLTDownloader/1.5.0 (personal backup)") ?: return emptyList()
        return try {
            val arr = JSONArray(body)
            val post = arr.getJSONObject(0).getJSONObject("data").getJSONArray("children").getJSONObject(0).getJSONObject("data")
            val title = post.optString("title", "").trim().ifEmpty { "Reddit" }
            val meta = post.optJSONObject("media_metadata")
            if (meta != null && meta.length() > 0) {
                val raw = mutableListOf<CarouselEntry>()
                val keys = meta.keys()
                var idx = 0
                while (keys.hasNext()) {
                    val key = keys.next()
                    val s = meta.optJSONObject(key)?.optJSONObject("s") ?: continue
                    val u = s.optString("u", "").trim()
                    if (u.isEmpty()) continue
                    idx++
                    raw += CarouselEntry(
                        idx, key, title, u,
                        s.optInt("x", 0).takeIf { it > 0 },
                        s.optInt("y", 0).takeIf { it > 0 },
                        null, 0, true, u, "Foto"
                    )
                }
                if (raw.isNotEmpty()) return raw.map { it.copy(totalSlides = raw.size) }
            }
            val direct = post.optString("url_overridden_by_dest", "").trim()
            if (direct.isNotEmpty() && directImageExt.containsMatchIn(direct)) {
                return listOf(CarouselEntry(1, "1", title, direct, null, null, null, 1, true, direct, "Foto"))
            }
            emptyList()
        } catch (_: Exception) {
            emptyList()
        }
    }

    private fun tryExtractFromHttp(url: String, cookieHeaderProvider: ((String) -> String?)?): List<CarouselEntry> {
        return try {
            val connection = URL(url).openConnection() as HttpURLConnection
            try {
                connection.connectTimeout = 10000
                connection.readTimeout = 15000
                connection.instanceFollowRedirects = true
                connection.setRequestProperty(
                    "User-Agent",
                    "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36"
                )
                val cookie = cookieHeaderProvider?.invoke(url)
                if (!cookie.isNullOrBlank()) {
                    connection.setRequestProperty("Cookie", cookie)
                }
                if (connection.responseCode !in 200..299) return emptyList()
                val contentType = connection.contentType.orEmpty()
                if (contentType.startsWith("image/", ignoreCase = true)) {
                    val name = URL(url).path.substringAfterLast('/').substringBeforeLast('.').ifBlank { "Imagem" }
                    return listOf(CarouselEntry(1, "1", name, url, null, null, null, 1, true, url, "Imagem"))
                }
                if (!contentType.contains("html", ignoreCase = true)) return emptyList()
                val body = connection.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
                parseOpenGraphHtml(body)
            } finally {
                connection.disconnect()
            }
        } catch (_: Exception) {
            emptyList()
        }
    }

    private fun fetchText(url: String, userAgent: String, cookieHeader: String? = null): String? {
        return try {
            val connection = URL(url).openConnection() as HttpURLConnection
            try {
                connection.connectTimeout = 10000
                connection.readTimeout = 15000
                connection.instanceFollowRedirects = true
                connection.setRequestProperty("User-Agent", userAgent)
                if (!cookieHeader.isNullOrBlank()) {
                    connection.setRequestProperty("Cookie", cookieHeader)
                }
                if (connection.responseCode !in 200..299) return null
                connection.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
            } finally {
                connection.disconnect()
            }
        } catch (_: Exception) {
            null
        }
    }

    private fun extractMeta(html: String, vararg names: String): String {
        for (name in names) {
            val m = Regex(
                """<meta[^>]+(?:property|name)=["']${Regex.escape(name)}["'][^>]+content=["']([^"']+)["']""",
                RegexOption.IGNORE_CASE
            ).find(html)
            if (m != null) return decodeHtml(m.groupValues[1]).trim()
        }
        return ""
    }

    private fun decodeHtml(text: String): String = text
        .replace("&amp;", "&")
        .replace("&quot;", "\"")
        .replace("&#39;", "'")
        .replace("&lt;", "<")
        .replace("&gt;", ">")

    private fun wrap(entries: List<CarouselEntry>, title: String?, canonical: String) =
        CarouselInspection(true, title, entries.size, 0, entries, canonical, isImageCollection = true)
}

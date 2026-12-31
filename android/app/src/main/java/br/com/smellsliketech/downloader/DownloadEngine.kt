package br.com.smellsliketech.downloader

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.os.Build
import android.os.SystemClock
import com.yausername.youtubedl_android.YoutubeDL
import com.yausername.youtubedl_android.YoutubeDLRequest
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import org.json.JSONArray
import java.util.UUID
import kotlin.math.ceil
import kotlin.math.min
import kotlin.math.roundToInt

class DownloadEngine(private val context: Context, private val folder: DownloadFolder? = null) {
    private val id = UUID.randomUUID().toString()
    @Volatile private var converter: Process? = null
    @Volatile private var galleryProcess: Process? = null
    @Volatile var cancelled = false
        private set

    fun cancel() {
        cancelled = true
        converter?.destroy()
        galleryProcess?.destroy()
        YoutubeDL.getInstance().destroyProcessById(id)
    }

    private fun activeCookiePath(): String? = CookieStore.cookieFileIfActive(context)?.absolutePath

    fun dumpGalleryDlJson(url: String): String {
        if (!YtDlpUpdater.isGalleryDlReady(context)) return ""
        val pythonBin = File(context.applicationInfo.nativeLibraryDir, "libpython.so")
        if (!pythonBin.exists()) return ""
        val packages = File(context.noBackupFilesDir, "${YoutubeDL.baseName}/packages")
        val pythonPkg = File(packages, "python")
        val certFile = File(pythonPkg, "usr/etc/tls/cert.pem").absolutePath
        val galleryPkgs = YtDlpUpdater.galleryDlPackagesDir(context).absolutePath

        val args = mutableListOf(
            pythonBin.path,
            "-m", "gallery_dl",
            "--no-download",
            "--dump-json",
            "--range", "1-50",
            "--retries", "3"
        )
        activeCookiePath()?.let {
            args += "--cookies"
            args += it
        }
        args += url

        val process = ProcessBuilder(args).apply {
            environment()["LD_LIBRARY_PATH"] = "${pythonPkg.absolutePath}/usr/lib:${packages.absolutePath}/ffmpeg/usr/lib"
            environment()["PYTHONHOME"] = "${pythonPkg.absolutePath}/usr"
            environment()["HOME"] = "${pythonPkg.absolutePath}/usr"
            environment()["SSL_CERT_FILE"] = certFile
            environment()["REQUESTS_CA_BUNDLE"] = certFile
            environment()["PYTHONPATH"] = galleryPkgs
            environment()["TMPDIR"] = context.cacheDir.absolutePath
        }.start()
        galleryProcess = process
        return try {
            check(!cancelled)
            val output = process.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
            process.waitFor()
            output
        } catch (_: Exception) {
            ""
        } finally {
            galleryProcess = null
            process.destroy()
        }
    }

    fun expandCollection(url: String): List<String> {
        val request = YoutubeDLRequest(url)
        val plugins = PluginInstaller.install(context).absolutePath
        val cmds = mutableListOf(
            "--flat-playlist",
            "--no-warnings",
            "--plugin-dirs", plugins,
            "--print", "%(url)s"
        )
        activeCookiePath()?.let { cmds.addAll(0, listOf("--cookies", it)) }
        request.addCommands(cmds)
        check(!cancelled)
        val response = YoutubeDL.getInstance().execute(request, id)
        check(!cancelled)
        return response.out.lineSequence()
            .map { it.trim() }
            .filter { it.startsWith("http://", ignoreCase = true) || it.startsWith("https://", ignoreCase = true) }
            .toList()
    }

    fun dumpSingleJson(url: String): String {
        val request = YoutubeDLRequest(url)
        val plugins = PluginInstaller.install(context).absolutePath
        val cmds = mutableListOf(
            "--ignore-errors",
            "--dump-single-json",
            "--no-warnings",
            "--plugin-dirs", plugins
        )
        activeCookiePath()?.let { cmds.addAll(0, listOf("--cookies", it)) }
        request.addCommands(cmds)
        check(!cancelled)
        val captured = StringBuilder()
        return try {
            val response = YoutubeDL.getInstance().execute(request, id) { _, _, line ->
                if (!line.isNullOrBlank()) {
                    synchronized(captured) { captured.appendLine(line) }
                }
            }
            response.out.ifBlank { synchronized(captured) { captured.toString() } }
        } catch (_: Exception) {
            synchronized(captured) { captured.toString() }
        }
    }

    fun downloadImage(
        target: DownloadTarget,
        settings: DownloadSettings,
        report: (Float, String) -> Unit
    ): PublishedMedia {
        val sourceUrl = target.directMediaUrl ?: target.url
        val dir = File(context.cacheDir, UUID.randomUUID().toString())
        check(dir.mkdir())
        try {
            report(15f, "Baixando imagem…")
            check(!cancelled)
            var bytes: ByteArray? = null
            for (attempt in 0..1) {
                val connection = URL(sourceUrl).openConnection() as HttpURLConnection
                try {
                    connection.connectTimeout = 15000
                    connection.readTimeout = 25000
                    connection.instanceFollowRedirects = true
                    connection.setRequestProperty(
                        "User-Agent",
                        "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36"
                    )
                    val cookieHeader = CookieStore.buildCookieHeaderForUrl(context, sourceUrl)
                    if (!cookieHeader.isNullOrBlank()) {
                        connection.setRequestProperty("Cookie", cookieHeader)
                    }
                    val code = connection.responseCode
                    if ((code == 429 || code == 502 || code == 503 || code == 504) && attempt == 0) {
                        val waitSec = connection.getHeaderField("Retry-After")?.toLongOrNull()?.coerceIn(1L, 10L) ?: 3L
                        report(15f, "Servidor ocupado — tentando novamente…")
                        Thread.sleep(waitSec * 1000L)
                        continue
                    }
                    check(code in 200..299) { "Falha ao baixar imagem ($code)." }
                    bytes = connection.inputStream.use { it.readBytes() }
                    break
                } finally {
                    connection.disconnect()
                }
            }
            val imageBytes = bytes ?: error("Não foi possível baixar a imagem.")
            check(!cancelled)
            report(60f, "Processando imagem…")
            val decoded = BitmapFactory.decodeByteArray(imageBytes, 0, imageBytes.size)
                ?: error("Não foi possível decodificar a imagem baixada.")
            val processed = try {
                val maxSide = settings.imageResolution
                if (maxSide > 0 && (decoded.width > maxSide || decoded.height > maxSide)) {
                    val scale = min(maxSide.toFloat() / decoded.width, maxSide.toFloat() / decoded.height)
                    val targetW = (decoded.width * scale).roundToInt().coerceAtLeast(1)
                    val targetH = (decoded.height * scale).roundToInt().coerceAtLeast(1)
                    Bitmap.createScaledBitmap(decoded, targetW, targetH, true).also {
                        if (it !== decoded) decoded.recycle()
                    }
                } else {
                    decoded
                }
            } catch (e: Exception) {
                decoded.recycle()
                throw e
            }

            val ext = when (settings.imageFormat.lowercase()) {
                "png" -> "png"
                "webp" -> "webp"
                else -> "jpg"
            }
            val title = SiteTitle.original(target.suggestedTitle.orEmpty(), "image", target.playlistIndex?.toString() ?: "1")
            val destination = File(dir, "publish").also { check(it.mkdir()) }
            val named = File(destination, SiteTitle.fileName(title, ext))
            try {
                named.outputStream().use { out ->
                    val quality = settings.imageQuality.coerceIn(10, 100)
                    val compressFormat = when (ext) {
                        "png" -> Bitmap.CompressFormat.PNG
                        "webp" -> if (Build.VERSION.SDK_INT >= 30) {
                            Bitmap.CompressFormat.WEBP_LOSSY
                        } else {
                            @Suppress("DEPRECATION")
                            Bitmap.CompressFormat.WEBP
                        }
                        else -> Bitmap.CompressFormat.JPEG
                    }
                    check(processed.compress(compressFormat, quality, out)) { "Falha ao salvar a imagem." }
                }
            } finally {
                processed.recycle()
            }
            check(!cancelled)
            report(100f, "Salvando imagem…")
            return GalleryPublisher.publish(context, named, DownloadMode.IMAGE, folder)
        } finally {
            dir.deleteRecursively()
        }
    }

    fun inspectCarousel(url: String): CarouselInspection {
        val request = YoutubeDLRequest(url)
        val plugins = PluginInstaller.install(context).absolutePath
        val cmds = mutableListOf(
            "--ignore-errors",
            "--dump-single-json",
            "--no-warnings",
            "--plugin-dirs", plugins
        )
        activeCookiePath()?.let { cmds.addAll(0, listOf("--cookies", it)) }
        request.addCommands(cmds)
        check(!cancelled)
        val captured = StringBuilder()
        var execError: Exception? = null
        val output = try {
            val response = YoutubeDL.getInstance().execute(request, id) { _, _, line ->
                if (!line.isNullOrBlank()) {
                    synchronized(captured) { captured.appendLine(line) }
                }
            }
            response.out.ifBlank { synchronized(captured) { captured.toString() } }
        } catch (error: Exception) {
            execError = error
            synchronized(captured) { captured.toString() }
        }
        check(!cancelled)
        val inspection = MediaCarousel.parseDumpJson(output)
        if (inspection.isMultiItem && inspection.entries.isNotEmpty()) {
            return inspection
        }
        if (YtDlpUpdater.isGalleryDlReady(context)) {
            val gdlJson = dumpGalleryDlJson(url)
            val gdlResult = GalleryDlParser.parseDumpJson(gdlJson)
            val gdlVideos = GalleryDlParser.filterByMode(gdlResult, DownloadMode.VIDEO)
            if (gdlVideos.isNotEmpty()) {
                return CarouselInspection(
                    isMultiItem = true,
                    collectionTitle = gdlVideos.first().title,
                    totalEntries = gdlVideos.size,
                    skippedNonVideoCount = 0,
                    entries = gdlVideos,
                    canonicalUrl = url
                )
            }
        }
        if (inspection.isMultiItem && inspection.entries.isEmpty()) {
            error(execError?.message ?: "Nenhum vídeo encontrado neste carrossel ou story (apenas imagens).")
        }
        if (execError != null && output.isBlank()) {
            throw execError
        }
        return inspection
    }

    fun download(
        url: String,
        mode: DownloadMode,
        settings: DownloadSettings,
        playlistIndex: Int? = null,
        directMediaUrl: String? = null,
        suggestedTitle: String? = null,
        report: (Float, String) -> Unit
    ): PublishedMedia {
        val dir = File(context.cacheDir, UUID.randomUUID().toString())
        check(dir.mkdir())
        try {
            if (!directMediaUrl.isNullOrBlank()) {
                return downloadDirectMedia(directMediaUrl, suggestedTitle ?: "media", mode, settings, dir, report)
            }

            val request = YoutubeDLRequest(url)
            val template = File(dir, "source.%(ext)s").absolutePath
            val metadata = File(dir, "title.json")
            request.addCommands(listOf("--print-to-file", "before_dl:[%(title)j,%(extractor)j,%(id)j]", metadata.path,
                "--no-simulate", "--progress"))
            val plugins = PluginInstaller.install(context).absolutePath
            for ((option, value) in YtDlpOptions.apply(mode, template, plugins, settings, playlistIndex, activeCookiePath())) {
                if (value == null) request.addOption(option) else request.addOption(option, value)
            }
            check(!cancelled)
            try {
                try {
                    YoutubeDL.getInstance().execute(request, id) { progress, eta, line ->
                        if (progress >= 0f) {
                            val remaining = etaPattern.find(line.orEmpty())?.groupValues?.get(1)
                                ?: if (eta > 0) "$eta s" else "em cálculo"
                            report(progress, "${progress.toInt()}% · tempo restante $remaining")
                        } else if (line.orEmpty().startsWith("[Merger]")) report(100f, "Finalizando vídeo…")
                    }
                } catch (firstError: Exception) {
                    if (!cancelled && isTransientError(firstError.message.orEmpty())) {
                        report(0f, "Servidor ocupado — tentando novamente…")
                        Thread.sleep(3000L)
                        check(!cancelled)
                        YoutubeDL.getInstance().execute(request, id) { progress, eta, line ->
                            if (progress >= 0f) {
                                val remaining = etaPattern.find(line.orEmpty())?.groupValues?.get(1)
                                    ?: if (eta > 0) "$eta s" else "em cálculo"
                                report(progress, "${progress.toInt()}% · tempo restante $remaining")
                            } else if (line.orEmpty().startsWith("[Merger]")) report(100f, "Finalizando vídeo…")
                        }
                    } else {
                        throw firstError
                    }
                }
            } catch (ytError: Exception) {
                if (!cancelled && YtDlpUpdater.isGalleryDlReady(context)) {
                    report(5f, "Tentando extrator alternativo (gallery-dl)…")
                    val gdlJson = dumpGalleryDlJson(url)
                    val gdlResult = GalleryDlParser.parseDumpJson(gdlJson)
                    val gdlMedia = GalleryDlParser.filterByMode(gdlResult, mode)
                    val picked = if (playlistIndex != null && playlistIndex in 1..gdlMedia.size) {
                        gdlMedia[playlistIndex - 1]
                    } else {
                        gdlMedia.firstOrNull()
                    }
                    val fallbackUrl = picked?.directMediaUrl
                    if (!fallbackUrl.isNullOrBlank()) {
                        return downloadDirectMedia(fallbackUrl, picked.title, mode, settings, dir, report)
                    }
                }
                throw ytError
            }
            check(!cancelled)
            val source = dir.listFiles()?.singleOrNull { MediaFiles.isMedia(it) }
                ?: error("O arquivo baixado não foi encontrado.")
            val video = mode == DownloadMode.VIDEO
            val file = if (video && settings.resolution == 0) source else {
                val format = if (video) settings.videoFormat else settings.audioFormat
                val out = File(dir, "converted").also { check(it.mkdir()) }
                val output = File(out, "${source.nameWithoutExtension}.$format")
                convert(source, output, mode, settings, report)
                output
            }
            check(!cancelled)
            val fields = JSONArray(metadata.readText())
            val title = SiteTitle.original(fields.getString(0), fields.getString(1), fields.getString(2))
            val destination = File(dir, "publish").also { check(it.mkdir()) }
            val named = File(destination, SiteTitle.fileName(title, file.extension))
            check(file.renameTo(named)) { "Não foi possível preparar o arquivo." }
            report(100f, "Salvando arquivo…")
            return GalleryPublisher.publish(context, named, mode, folder)
        } finally {
            dir.deleteRecursively()
        }
    }

    private fun downloadDirectMedia(
        mediaUrl: String,
        suggestedTitle: String,
        mode: DownloadMode,
        settings: DownloadSettings,
        dir: File,
        report: (Float, String) -> Unit
    ): PublishedMedia {
        report(10f, "Baixando mídia…")
        check(!cancelled)
        val rawExt = try {
            URL(mediaUrl).path.substringAfterLast('.', "").lowercase().takeIf { it.length in 2..5 }
        } catch (_: Exception) {
            null
        } ?: if (mode == DownloadMode.AUDIO) "m4a" else "mp4"
        val source = File(dir, "source.$rawExt")
        var ok = false
        for (attempt in 0..1) {
            val connection = URL(mediaUrl).openConnection() as HttpURLConnection
            try {
                connection.connectTimeout = 15000
                connection.readTimeout = 30000
                connection.instanceFollowRedirects = true
                connection.setRequestProperty(
                    "User-Agent",
                    "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36"
                )
                val cookieHeader = CookieStore.buildCookieHeaderForUrl(context, mediaUrl)
                if (!cookieHeader.isNullOrBlank()) {
                    connection.setRequestProperty("Cookie", cookieHeader)
                }
                val code = connection.responseCode
                if ((code == 429 || code == 502 || code == 503 || code == 504) && attempt == 0) {
                    val waitSec = connection.getHeaderField("Retry-After")?.toLongOrNull()?.coerceIn(1L, 10L) ?: 3L
                    report(10f, "Servidor ocupado — tentando novamente…")
                    Thread.sleep(waitSec * 1000L)
                    continue
                }
                check(code in 200..299) { "Falha ao baixar mídia ($code)." }
                connection.inputStream.use { input ->
                    source.outputStream().use { out -> input.copyTo(out) }
                }
                ok = true
                break
            } finally {
                connection.disconnect()
            }
        }
        check(ok && source.exists()) { "Não foi possível baixar a mídia." }
        check(!cancelled)
        val video = mode == DownloadMode.VIDEO
        val format = if (video) settings.videoFormat else settings.audioFormat
        val file = if (video && settings.resolution == 0 && rawExt.equals(format, ignoreCase = true)) {
            source
        } else {
            val outDir = File(dir, "converted").also { check(it.mkdir()) }
            val output = File(outDir, "result.$format")
            convert(source, output, mode, settings, report)
            output
        }
        check(!cancelled)
        val title = SiteTitle.original(suggestedTitle, "gallery-dl", "1")
        val destination = File(dir, "publish").also { check(it.mkdir()) }
        val named = File(destination, SiteTitle.fileName(title, file.extension))
        check(file.renameTo(named)) { "Não foi possível preparar o arquivo." }
        report(100f, "Salvando arquivo…")
        return GalleryPublisher.publish(context, named, mode, folder)
    }

    private fun convert(source: File, output: File, mode: DownloadMode, settings: DownloadSettings,
                        report: (Float, String) -> Unit) {
        val stage = if (mode == DownloadMode.AUDIO && settings.normalize) "Normalizando áudio" else "Convertendo"
        report(0f, "$stage…")
        val binary = File(context.applicationInfo.nativeLibraryDir, "libffmpeg.so")
        val packages = File(context.noBackupFilesDir, "${YoutubeDL.baseName}/packages")
        val args = listOf(binary.path, "-nostdin", "-i", source.path) + settings.convertArgs(mode) +
            listOf("-progress", "pipe:1", output.path)
        val process = ProcessBuilder(args).redirectErrorStream(true).apply {
            environment()["LD_LIBRARY_PATH"] = "$packages/python/usr/lib:$packages/ffmpeg/usr/lib"
        }.start()
        converter = process
        try {
            check(!cancelled)
            val start = SystemClock.elapsedRealtime()
            var duration = 0.0
            var last = ""
            process.inputStream.bufferedReader().useLines { lines ->
                for (line in lines) {
                    last = line
                    durationPattern.find(line)?.destructured?.let { (h, m, s) ->
                        duration = h.toInt() * 3600 + m.toInt() * 60 + s.toDouble()
                    }
                    if (duration <= 0 || !line.startsWith("out_time_us=")) continue
                    val us = line.substringAfter('=').toDoubleOrNull() ?: continue
                    if (us <= 0) continue
                    val fraction = (us / 1e6 / duration).coerceAtMost(1.0)
                    val seconds = ceil((SystemClock.elapsedRealtime() - start) * (1 - fraction) / fraction / 1000).toLong()
                    report((100 * fraction).toFloat(), "$stage · ${(100 * fraction).toInt()}% · tempo restante $seconds s")
                }
            }
            check(process.waitFor() == 0) { "Falha na conversão. $last" }
        } finally {
            converter = null
            process.destroy()
        }
    }

    companion object {
        private val durationPattern = Regex("""Duration: (\d+):(\d+):([\d.]+)""")
        private val etaPattern = Regex("""ETA\s+([\d:]+)""")
        private val audioCollectionPattern = Regex(
            """^https?://(?:open\.spotify\.com/(?:intl-[a-zA-Z-]+/)?(?:embed/)?(?:album|playlist)/[A-Za-z0-9]+|(?:www\.)?deezer\.com/(?:[a-zA-Z]{2}(?:-[a-zA-Z]{2})?/)?(?:album|playlist)/\d+|music\.apple\.com/[a-zA-Z]{2}/album/(?:[^/?#]+/)?\d+(?=[/?#]|$)(?!\?[^#]*\bi=\d+))""",
            RegexOption.IGNORE_CASE
        )

        fun isAudioCollectionUrl(url: String): Boolean =
            url.trim().isNotEmpty() && audioCollectionPattern.containsMatchIn(url.trim())

        fun isTransientError(detail: String): Boolean =
            detail.contains("429", ignoreCase = true) ||
                detail.contains("Too Many Requests", ignoreCase = true) ||
                detail.contains("timed out", ignoreCase = true) ||
                detail.contains("Connection reset", ignoreCase = true) ||
                detail.contains("HTTP Error 502", ignoreCase = true) ||
                detail.contains("HTTP Error 503", ignoreCase = true) ||
                detail.contains("HTTP Error 504", ignoreCase = true) ||
                detail.contains("Temporary failure", ignoreCase = true)
    }
}

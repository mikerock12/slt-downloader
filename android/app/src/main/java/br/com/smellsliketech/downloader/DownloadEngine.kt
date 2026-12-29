package br.com.smellsliketech.downloader

import android.content.Context
import android.os.SystemClock
import com.yausername.youtubedl_android.YoutubeDL
import com.yausername.youtubedl_android.YoutubeDLRequest
import java.io.File
import org.json.JSONArray
import java.util.UUID
import kotlin.math.ceil

class DownloadEngine(private val context: Context, private val folder: DownloadFolder? = null) {
    private val id = UUID.randomUUID().toString()
    @Volatile private var converter: Process? = null
    @Volatile var cancelled = false
        private set

    fun cancel() {
        cancelled = true
        converter?.destroy()
        YoutubeDL.getInstance().destroyProcessById(id)
    }

    fun expandCollection(url: String): List<String> {
        val request = YoutubeDLRequest(url)
        val plugins = PluginInstaller.install(context).absolutePath
        request.addCommands(
            listOf(
                "--flat-playlist",
                "--no-warnings",
                "--plugin-dirs", plugins,
                "--print", "%(url)s"
            )
        )
        check(!cancelled)
        val response = YoutubeDL.getInstance().execute(request, id)
        check(!cancelled)
        return response.out.lineSequence()
            .map { it.trim() }
            .filter { it.startsWith("http://", ignoreCase = true) || it.startsWith("https://", ignoreCase = true) }
            .toList()
    }

    fun inspectCarousel(url: String): CarouselInspection {
        val request = YoutubeDLRequest(url)
        val plugins = PluginInstaller.install(context).absolutePath
        request.addCommands(
            listOf(
                "--ignore-errors",
                "--dump-single-json",
                "--no-warnings",
                "--plugin-dirs", plugins
            )
        )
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
        report: (Float, String) -> Unit
    ): PublishedMedia {
        val dir = File(context.cacheDir, UUID.randomUUID().toString())
        check(dir.mkdir())
        try {
            val request = YoutubeDLRequest(url)
            val template = File(dir, "source.%(ext)s").absolutePath
            val metadata = File(dir, "title.json")
            request.addCommands(listOf("--print-to-file", "before_dl:[%(title)j,%(extractor)j,%(id)j]", metadata.path,
                "--no-simulate", "--progress"))
            val plugins = PluginInstaller.install(context).absolutePath
            for ((option, value) in YtDlpOptions.apply(mode, template, plugins, settings, playlistIndex)) {
                if (value == null) request.addOption(option) else request.addOption(option, value)
            }
            check(!cancelled)
            YoutubeDL.getInstance().execute(request, id) { progress, eta, line ->
                if (progress >= 0f) {
                    val remaining = etaPattern.find(line.orEmpty())?.groupValues?.get(1)
                        ?: if (eta > 0) "$eta s" else "em cálculo"
                    report(progress, "${progress.toInt()}% · tempo restante $remaining")
                } else if (line.orEmpty().startsWith("[Merger]")) report(100f, "Finalizando vídeo…")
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
            return GalleryPublisher.publish(context, named, video, folder)
        } finally {
            dir.deleteRecursively()
        }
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
    }
}

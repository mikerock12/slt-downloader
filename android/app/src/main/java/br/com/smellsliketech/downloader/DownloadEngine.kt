package br.com.smellsliketech.downloader

import android.content.Context
import com.yausername.youtubedl_android.YoutubeDL
import com.yausername.youtubedl_android.YoutubeDLRequest
import java.io.File

class DownloadEngine(private val context: Context) {
    fun download(url: String, mode: DownloadMode, onProgress: (Float, String) -> Unit): PublishedMedia {
        val dir = File(context.cacheDir, "downloads")
        if (!dir.exists()) dir.mkdirs()
        val before = dir.listFiles()?.map { it.absolutePath }?.toSet().orEmpty()
        val startedAt = System.currentTimeMillis()
        val request = YoutubeDLRequest(url)
        val template = File(dir, "%(title).180B [%(id)s].%(ext)s").absolutePath
        val pluginDir = PluginInstaller.install(context).absolutePath
        for ((option, value) in YtDlpOptions.apply(mode, template, pluginDir)) {
            if (value == null) request.addOption(option) else request.addOption(option, value)
        }
        YoutubeDL.getInstance().execute(request) { progress, _, line ->
            onProgress(progress, line ?: "")
        }
        val file = MediaFiles.pickDownloaded(dir, before, startedAt)
            ?: error("O download terminou, mas o arquivo de vídeo ou áudio não foi encontrado.")
        onProgress(100f, "Publicando na galeria...")
        return GalleryPublisher.publish(context, file, mode == DownloadMode.VIDEO)
    }
}

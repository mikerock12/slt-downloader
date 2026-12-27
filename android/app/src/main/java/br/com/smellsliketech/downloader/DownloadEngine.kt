package br.com.smellsliketech.downloader

import android.content.Context
import android.os.Environment
import com.yausername.youtubedl_android.YoutubeDL
import com.yausername.youtubedl_android.YoutubeDLRequest
import java.io.File

class DownloadEngine(private val context: Context) {
    fun outputDir(): File {
        val downloads = Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS)
        val dir = File(downloads, "SLT Downloader")
        if (!dir.exists()) dir.mkdirs()
        return dir
    }

    fun download(url: String, mode: DownloadMode, onProgress: (Float, String) -> Unit): File {
        val dir = outputDir()
        val before = dir.listFiles()?.map { it.absolutePath }?.toSet().orEmpty()
        val request = YoutubeDLRequest(url)
        val template = File(dir, "%(title).180B [%(id)s].%(ext)s").absolutePath
        val pluginDir = PluginInstaller.install(context).absolutePath
        for ((option, value) in YtDlpOptions.apply(mode, template, pluginDir)) {
            if (value == null) request.addOption(option) else request.addOption(option, value)
        }
        YoutubeDL.getInstance().execute(request) { progress, _, line ->
            onProgress(progress, line ?: "")
        }
        val created = dir.listFiles()
            ?.filter { it.absolutePath !in before }
            ?.maxByOrNull { it.lastModified() }
        return created ?: dir
    }
}

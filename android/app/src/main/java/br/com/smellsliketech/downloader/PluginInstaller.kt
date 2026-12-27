package br.com.smellsliketech.downloader

import android.content.Context
import java.io.File

object PluginInstaller {
    fun install(context: Context): File {
        val root = File(context.filesDir, "yt-dlp-plugins")
        copyAssetDir(context, "yt-dlp-plugins", root)
        return root
    }

    private fun copyAssetDir(context: Context, assetPath: String, dest: File) {
        val children = context.assets.list(assetPath) ?: return
        if (children.isEmpty()) {
            dest.parentFile?.mkdirs()
            context.assets.open(assetPath).use { input ->
                dest.outputStream().use { output -> input.copyTo(output) }
            }
            return
        }
        dest.mkdirs()
        for (child in children) {
            copyAssetDir(context, "$assetPath/$child", File(dest, child))
        }
    }
}

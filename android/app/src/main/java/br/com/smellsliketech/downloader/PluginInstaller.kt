package br.com.smellsliketech.downloader

import android.content.Context
import java.io.File

object PluginInstaller {
    private const val PREFS = "slt_downloader"
    private const val BUNDLED_CODE_KEY = "bundled_plugins_version_code"

    fun install(context: Context): File {
        val root = File(context.filesDir, "yt-dlp-plugins")
        val prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        val previousCode = prefs.getInt(BUNDLED_CODE_KEY, -1)
        val appUpgraded = previousCode != BuildConfig.VERSION_CODE

        copyAssetDir(context, "yt-dlp-plugins", root, overwriteExisting = appUpgraded)

        if (appUpgraded) {
            val editor = prefs.edit().putInt(BUNDLED_CODE_KEY, BuildConfig.VERSION_CODE)
            for (spec in YtDlpUpdater.extractorPlugins) {
                editor.remove("plugin_etag_${spec.id}")
            }
            editor.apply()
        }
        return root
    }

    private fun copyAssetDir(context: Context, assetPath: String, dest: File, overwriteExisting: Boolean) {
        val children = context.assets.list(assetPath) ?: return
        if (children.isEmpty()) {
            if (!overwriteExisting && dest.exists()) return
            dest.parentFile?.mkdirs()
            context.assets.open(assetPath).use { input ->
                dest.outputStream().use { output -> input.copyTo(output) }
            }
            return
        }
        dest.mkdirs()
        for (child in children) {
            copyAssetDir(context, "$assetPath/$child", File(dest, child), overwriteExisting)
        }
    }
}

package br.com.smellsliketech.downloader

import android.content.Context
import com.yausername.youtubedl_android.YoutubeDL
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL

data class UpdateProgress(
    val percent: Float,
    val etaSeconds: Long?,
    val message: String,
    val done: Boolean = false,
    val ok: Boolean = false
)

object YtDlpUpdater {
    private const val PREFS = "slt_downloader"
    private const val VERSION_KEY = "ytdlp_version"
    private const val LATEST = "https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest"

    fun installedVersion(context: Context): String? {
        val stored = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString(VERSION_KEY, null)
        if (!stored.isNullOrBlank()) return stored
        return YoutubeDL.version(context)
    }

    fun update(context: Context, onProgress: (UpdateProgress) -> Unit) {
        onProgress(UpdateProgress(2f, null, "Verificando atualização do yt-dlp..."))
        val latest = fetchLatest()
        val current = installedVersion(context)
        if (current == latest.tag) {
            onProgress(UpdateProgress(100f, 0, "yt-dlp já está atualizado (${latest.tag}).", done = true, ok = true))
            return
        }

        onProgress(UpdateProgress(8f, null, "Atualizando yt-dlp para ${latest.tag}..."))
        val temp = File(context.cacheDir, "yt-dlp-update.bin")
        download(latest.url, temp, onProgress)
        val targetDir = File(File(context.noBackupFilesDir, YoutubeDL.baseName), YoutubeDL.ytdlpDirName)
        if (!targetDir.exists()) targetDir.mkdirs()
        val target = File(targetDir, YoutubeDL.ytdlpBin)
        temp.copyTo(target, overwrite = true)
        temp.delete()
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().putString(VERSION_KEY, latest.tag).apply()
        onProgress(UpdateProgress(100f, 0, "Atualizado com sucesso. O app pode ser usado.", done = true, ok = true))
    }

    private data class Latest(val tag: String, val url: String)

    private fun fetchLatest(): Latest {
        val json = JSONObject(readText(LATEST))
        val tag = json.getString("tag_name")
        val assets = json.getJSONArray("assets")
        for (i in 0 until assets.length()) {
            val asset = assets.getJSONObject(i)
            if (asset.getString("name") == "yt-dlp") {
                return Latest(tag, asset.getString("browser_download_url"))
            }
        }
        error("A release do yt-dlp não trouxe o arquivo yt-dlp.")
    }

    private fun readText(url: String): String {
        val connection = open(url)
        connection.inputStream.bufferedReader().use { return it.readText() }
    }

    private fun download(url: String, dest: File, onProgress: (UpdateProgress) -> Unit) {
        val connection = open(url)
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
                    val percent = if (known) 8f + (readTotal.toFloat() / total.toFloat()) * 90f else 40f
                    val remaining = if (known && speed > 1) ((total - readTotal) / speed).toLong() else null
                    onProgress(
                        UpdateProgress(
                            percent.coerceIn(8f, 98f),
                            remaining,
                            "Baixando atualização do yt-dlp..."
                        )
                    )
                }
            }
        }
    }

    private fun open(url: String): HttpURLConnection {
        var current = url
        repeat(5) {
            val connection = URL(current).openConnection() as HttpURLConnection
            connection.instanceFollowRedirects = false
            connection.connectTimeout = 15000
            connection.readTimeout = 30000
            connection.setRequestProperty("User-Agent", "SLTDownloader/${BuildConfig.VERSION_NAME}")
            connection.setRequestProperty("Accept", "application/vnd.github+json")
            connection.connect()
            val code = connection.responseCode
            if (code in 300..399) {
                val next = connection.getHeaderField("Location") ?: error("Redirecionamento sem destino.")
                connection.disconnect()
                current = if (next.startsWith("http")) next else URL(URL(current), next).toString()
                return@repeat
            }
            if (code !in 200..299) {
                error("Não foi possível consultar a atualização ($code).")
            }
            return connection
        }
        error("Muitos redirecionamentos ao atualizar o yt-dlp.")
    }
}

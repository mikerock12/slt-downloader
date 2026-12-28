package br.com.smellsliketech.downloader

import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL

object AppUpdate {
    const val PORTAL = "https://softwares.smellsliketech.com.br/apps/slt-downloader/"
    const val PROJECT = "https://github.com/mikerock12/slt-downloader"
    private const val SERVICE = "https://softwares.smellsliketech.com.br/api/releases/slt-downloader-android"

    private fun parts(tag: String): List<Int> {
        val version = tag.removePrefix("v").removePrefix("V")
        require(Regex("""\d+\.\d+\.\d+""").matches(version))
        return version.split('.').map { it.toInt() }
    }

    fun newer(tag: String, current: String): Boolean {
        val published = parts(tag)
        val local = parts(current)
        for (i in published.indices) {
            if (published[i] != local[i]) return published[i] > local[i]
        }
        return false
    }

    fun check(): String {
        val connection = URL(SERVICE).openConnection() as HttpURLConnection
        try {
            connection.connectTimeout = 10000
            connection.readTimeout = 15000
            connection.setRequestProperty("User-Agent", "SLTDownloader/${BuildConfig.VERSION_NAME}")
            check(connection.responseCode == 200)
            val latest = connection.inputStream.bufferedReader().use { JSONObject(it.readText()).getString("version") }
            return if (newer(latest, BuildConfig.VERSION_NAME))
                "Versão $latest disponível. Abra o portal para baixar."
            else "Nenhuma atualização disponível. Versão publicada: $latest."
        } finally {
            connection.disconnect()
        }
    }
}

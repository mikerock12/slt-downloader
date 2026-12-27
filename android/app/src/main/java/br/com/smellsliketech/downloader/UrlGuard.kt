package br.com.smellsliketech.downloader

import java.net.URI

object UrlGuard {
    fun normalize(raw: String?): Result {
        if (raw.isNullOrBlank()) {
            return Result(false, "", "Cole um link para continuar.")
        }
        var trimmed = raw.trim().trim('"', '\'', '<', '>')
        if (trimmed.startsWith("www.", ignoreCase = true)) {
            trimmed = "https://$trimmed"
        }
        return try {
            val uri = URI(trimmed)
            val scheme = uri.scheme?.lowercase()
            val host = uri.host
            when {
                scheme != "http" && scheme != "https" ->
                    Result(false, "", "Use um link http ou https válido.")
                host.isNullOrBlank() || host.equals("localhost", ignoreCase = true) ->
                    Result(false, "", "O link precisa apontar para um site público.")
                else -> Result(true, uri.toString(), "")
            }
        } catch (_: Exception) {
            Result(false, "", "Use um link http ou https válido.")
        }
    }

    data class Result(val ok: Boolean, val url: String, val error: String)
}

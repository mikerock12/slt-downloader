package br.com.smellsliketech.downloader

object YtDlpOptions {
    fun apply(
        mode: DownloadMode,
        outputTemplate: String,
        pluginDir: String? = null,
        settings: DownloadSettings = DownloadSettings(),
        playlistIndex: Int? = null,
        cookieFilePath: String? = null
    ): List<Pair<String, String?>> {
        val options = mutableListOf<Pair<String, String?>>()
        if (!cookieFilePath.isNullOrBlank()) {
            options += "--cookies" to cookieFilePath
        }
        if (playlistIndex != null && playlistIndex > 0) {
            options += "--ignore-errors" to null
            options += "--playlist-items" to playlistIndex.toString()
        } else {
            options += "--no-playlist" to null
        }
        options += listOf(
            "--newline" to null,
            "--no-mtime" to null,
            "--retries" to "5",
            "--fragment-retries" to "5",
            "--extractor-retries" to "3",
            "--retry-sleep" to "http:exp=2:20",
            "--socket-timeout" to "25",
            "--no-warnings" to null,
            "-o" to outputTemplate
        )
        if (!pluginDir.isNullOrBlank()) {
            options += "--plugin-dirs" to pluginDir
        }
        if (mode == DownloadMode.VIDEO) {
            options += "-f" to "bv*+ba/b"
            options += "-S" to ((if (settings.resolution == 0) "res" else "res:${settings.resolution}") + ",fps,hdr,br,vbr,abr")
            options += "--merge-output-format" to settings.videoFormat
            options += "--remux-video" to settings.videoFormat
        } else {
            options += "-f" to "ba/b"
            options += "-S" to "abr,asr,br"
        }
        return options
    }
}

package br.com.smellsliketech.downloader

object YtDlpOptions {
    fun apply(mode: DownloadMode, outputTemplate: String, pluginDir: String? = null): List<Pair<String, String?>> {
        val options = mutableListOf(
            "--no-playlist" to null,
            "--newline" to null,
            "--no-mtime" to null,
            "--no-warnings" to null,
            "-o" to outputTemplate
        )
        if (!pluginDir.isNullOrBlank()) {
            options += "--plugin-dirs" to pluginDir
        }
        if (mode == DownloadMode.VIDEO) {
            options += "-f" to "bv*+ba/b"
            options += "-S" to "res,fps,hdr,br,vbr,abr"
            options += "--merge-output-format" to "mp4"
            options += "--remux-video" to "mp4"
        } else {
            options += "-f" to "ba/b"
            options += "-S" to "abr,asr,br"
            options += "-x" to null
            options += "--audio-quality" to "0"
        }
        return options
    }
}

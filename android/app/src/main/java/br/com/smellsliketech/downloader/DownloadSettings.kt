package br.com.smellsliketech.downloader

data class DownloadSettings(
    val videoFormat: String = "mp4",
    val resolution: Int = 0,
    val audioFormat: String = "mp3",
    val bitrate: Int = 320,
    val sampleRate: Int = 48000,
    val channels: Int = 2,
    val normalize: Boolean = false,
    val imageFormat: String = "jpg",
    val imageResolution: Int = 0,
    val imageQuality: Int = 92
) {
    fun convertArgs(mode: DownloadMode): List<String> = if (mode == DownloadMode.AUDIO) {
        listOf("-vn", "-c:a", if (audioFormat == "mp3") "libmp3lame" else "aac",
            "-b:a", "${bitrate}k", "-ar", sampleRate.toString(), "-ac", channels.toString()) +
            if (normalize) listOf("-af", "loudnorm=I=-16:TP=-1.5:LRA=11") else emptyList()
    } else {
        val scale = "scale='if(gte(iw,ih),-2,trunc(min(iw,$resolution)/2)*2)':" +
            "'if(gte(iw,ih),trunc(min(ih,$resolution)/2)*2,-2)'"
        listOf("-vf", scale, "-c:v", "libx264", "-preset", "veryfast", "-pix_fmt", "yuv420p", "-c:a", "aac")
    }
}

data class LinkList(val links: List<String>, val invalid: Int) {
    companion object {
        fun parse(lines: Sequence<String>): LinkList {
            val links = mutableListOf<String>()
            var invalid = 0
            val spaces = Regex("\\s+")
            for (raw in lines) {
                val line = raw.trimStart('\uFEFF').trim()
                if (line.isEmpty()) continue
                for (part in line.split(spaces)) {
                    if (part.startsWith('#')) break
                    val result = UrlGuard.normalize(part)
                    if (result.ok) links.add(result.url) else invalid++
                }
            }
            return LinkList(links, invalid)
        }
    }
}

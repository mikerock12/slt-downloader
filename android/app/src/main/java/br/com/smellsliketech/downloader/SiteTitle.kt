package br.com.smellsliketech.downloader

object SiteTitle {
    private const val forbidden = "\\/:*?\"<>|"
    private const val alternatives = "＼／：＊？＂＜＞｜"

    fun original(title: String, extractor: String, id: String): String {
        if (extractor != "html5") return title
        val index = Regex("""-([0-9]+)$""").find(id)?.groupValues?.get(1) ?: return title
        return title.removeSuffix(" ($index)")
    }

    fun fileName(title: String, extension: String, copy: Int = 1): String {
        val suffix = (if (copy == 1) "" else " ($copy)") + ".$extension"
        // O armazenamento compartilhado limita cada componente a 255 bytes UTF-8.
        var available = 255 - suffix.toByteArray().size
        val name = buildString {
            var offset = 0
            while (offset < title.length) {
                val code = title.codePointAt(offset)
                offset += Character.charCount(code)
                val index = forbidden.indexOf(code.toChar()).takeIf { code <= 0xffff } ?: -1
                val value = when {
                    index >= 0 -> alternatives[index].code
                    code < 32 -> 32
                    else -> code
                }
                available -= when {
                    value < 128 -> 1
                    value < 2048 -> 2
                    value < 65536 -> 3
                    else -> 4
                }
                if (available < 0) break
                appendCodePoint(value)
            }
        }
        return name.ifBlank { "Sem título" } + suffix
    }
}

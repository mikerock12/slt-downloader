package br.com.smellsliketech.downloader

import java.io.File

object MediaFiles {
    private val extensions = setOf(
        "mp4", "mkv", "webm", "mov",
        "m4a", "mp3", "opus", "ogg", "wav", "aac", "flac",
        "jpg", "jpeg", "png", "webp"
    )

    fun isMedia(file: File): Boolean = file.isFile && file.extension.lowercase() in extensions

    fun mime(file: File): String = when (file.extension.lowercase()) {
        "mp4", "mkv", "webm", "mov" -> "video/*"
        "m4a", "mp3", "opus", "ogg", "wav", "aac", "flac" -> "audio/*"
        "jpg", "jpeg", "png", "webp" -> "image/*"
        else -> "*/*"
    }

    fun concreteMime(file: File): String = when (file.extension.lowercase()) {
        "mp4" -> "video/mp4"
        "mkv" -> "video/x-matroska"
        "webm" -> "video/webm"
        "mov" -> "video/quicktime"
        "m4a" -> "audio/mp4"
        "mp3" -> "audio/mpeg"
        "opus" -> "audio/opus"
        "ogg" -> "audio/ogg"
        "wav" -> "audio/wav"
        "aac" -> "audio/aac"
        "flac" -> "audio/flac"
        "jpg", "jpeg" -> "image/jpeg"
        "png" -> "image/png"
        "webp" -> "image/webp"
        else -> "application/octet-stream"
    }

    fun pickDownloaded(directory: File, before: Set<String>, startedAt: Long): File? {
        val files = directory.listFiles()?.filter { isMedia(it) }.orEmpty()
        val created = files.filter { it.absolutePath !in before }.maxByOrNull { it.lastModified() }
        if (created != null) return created
        return files.filter { it.lastModified() >= startedAt - 2000 }.maxByOrNull { it.lastModified() }
    }
}

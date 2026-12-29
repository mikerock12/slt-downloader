package br.com.smellsliketech.downloader

import android.content.ContentValues
import android.content.Context
import android.media.MediaScannerConnection
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import java.io.File

data class PublishedMedia(
    val uri: Uri,
    val name: String,
    val mime: String,
    val location: String
)

object GalleryPublisher {
    fun publish(context: Context, file: File, video: Boolean, folder: DownloadFolder? = null): PublishedMedia =
        publish(context, file, if (video) DownloadMode.VIDEO else DownloadMode.AUDIO, folder)

    fun publish(context: Context, file: File, mode: DownloadMode, folder: DownloadFolder? = null): PublishedMedia {
        val mime = MediaFiles.concreteMime(file)
        if (folder != null) return folder.publish(context, file, mime)
        return if (Build.VERSION.SDK_INT >= 29) {
            publishWithMediaStore(context, file, mode, mime)
        } else {
            publishLegacy(context, file, mode, mime)
        }
    }

    private fun publishWithMediaStore(context: Context, file: File, mode: DownloadMode, mime: String): PublishedMedia {
        val resolver = context.contentResolver
        val collection = when (mode) {
            DownloadMode.VIDEO -> MediaStore.Video.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY)
            DownloadMode.AUDIO -> MediaStore.Audio.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY)
            DownloadMode.IMAGE -> MediaStore.Images.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY)
        }
        val folder = when (mode) {
            DownloadMode.VIDEO -> Environment.DIRECTORY_MOVIES
            DownloadMode.AUDIO -> Environment.DIRECTORY_MUSIC
            DownloadMode.IMAGE -> Environment.DIRECTORY_PICTURES
        }
        val relative = "$folder/SLT Downloader"
        val pending = ContentValues().apply {
            put(MediaStore.MediaColumns.DISPLAY_NAME, file.name)
            put(MediaStore.MediaColumns.MIME_TYPE, mime)
            put(MediaStore.MediaColumns.RELATIVE_PATH, relative)
            put(MediaStore.MediaColumns.IS_PENDING, 1)
        }
        val uri = resolver.insert(collection, pending)
            ?: error("Não foi possível publicar o arquivo na galeria.")
        try {
            resolver.openOutputStream(uri)?.use { output ->
                file.inputStream().use { input -> input.copyTo(output) }
            } ?: error("Não foi possível gravar o arquivo na galeria.")
            val ready = ContentValues().apply { put(MediaStore.MediaColumns.IS_PENDING, 0) }
            check(resolver.update(uri, ready, null, null) > 0)
        } catch (error: Exception) {
            resolver.delete(uri, null, null)
            throw error
        }
        val name = resolver.query(uri, arrayOf(MediaStore.MediaColumns.DISPLAY_NAME), null, null, null)
            ?.use { if (it.moveToFirst()) it.getString(0) else null } ?: file.name
        file.delete()
        return PublishedMedia(uri, name, mime, "$relative/$name")
    }

    private fun publishLegacy(context: Context, file: File, mode: DownloadMode, mime: String): PublishedMedia {
        val root = Environment.getExternalStoragePublicDirectory(
            when (mode) {
                DownloadMode.VIDEO -> Environment.DIRECTORY_MOVIES
                DownloadMode.AUDIO -> Environment.DIRECTORY_MUSIC
                DownloadMode.IMAGE -> Environment.DIRECTORY_PICTURES
            }
        )
        val dir = File(root, "SLT Downloader")
        if (!dir.exists()) dir.mkdirs()
        var dest = File(dir, file.name)
        var n = 2
        while (dest.exists()) dest = File(dir, SiteTitle.fileName(file.nameWithoutExtension, file.extension, n++))
        file.copyTo(dest)
        file.delete()
        MediaScannerConnection.scanFile(context, arrayOf(dest.absolutePath), arrayOf(mime), null)
        val uri = androidx.core.content.FileProvider.getUriForFile(context, "${context.packageName}.files", dest)
        return PublishedMedia(uri, dest.name, mime, dest.absolutePath)
    }
}

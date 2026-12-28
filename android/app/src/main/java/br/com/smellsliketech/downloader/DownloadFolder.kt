package br.com.smellsliketech.downloader

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.DocumentsContract
import android.provider.OpenableColumns
import java.io.File

data class DownloadFolder(val tree: Uri, val label: String) {
    private val root get() = DocumentsContract.buildDocumentUriUsingTree(
        tree, DocumentsContract.getTreeDocumentId(tree)
    )

    fun publish(context: Context, file: File, mime: String): PublishedMedia {
        val resolver = context.contentResolver
        // createDocument gera um novo arquivo, sem truncar um documento existente.
        val uri = try {
            DocumentsContract.createDocument(resolver, root, mime, file.name)
        } catch (e: Exception) {
            throw IllegalStateException("Pasta indisponível. Escolha a pasta de download novamente.", e)
        } ?: error("Não foi possível criar o arquivo. Verifique a pasta escolhida.")
        try {
            resolver.openOutputStream(uri)?.use { out ->
                file.inputStream().use { it.copyTo(out) }
            } ?: error("Não foi possível gravar o arquivo.")
        } catch (error: Exception) {
            runCatching { DocumentsContract.deleteDocument(resolver, uri) }
            throw error
        }
        val name = displayName(context, uri) ?: file.name
        return PublishedMedia(uri, name, mime, "$label/$name")
    }

    companion object {
        private const val FLAGS = Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_GRANT_WRITE_URI_PERMISSION
        private fun prefs(context: Context) = context.getSharedPreferences("destination", Context.MODE_PRIVATE)

        private fun displayName(context: Context, uri: Uri): String? = runCatching {
            context.contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)
                ?.use { if (it.moveToFirst()) it.getString(0) else null }
        }.getOrNull()

        fun load(context: Context): DownloadFolder? {
            val settings = prefs(context)
            val uri = settings.getString("tree", null) ?: return null
            return DownloadFolder(Uri.parse(uri), settings.getString("label", null) ?: "Pasta escolhida")
        }

        fun select(context: Context, uri: Uri?): DownloadFolder? {
            val previous = load(context)
            val next = uri?.let {
                context.contentResolver.takePersistableUriPermission(it, FLAGS)
                val id = DocumentsContract.getTreeDocumentId(it)
                val root = DocumentsContract.buildDocumentUriUsingTree(it, id)
                val label = if (it.authority == "com.android.externalstorage.documents")
                    id.substringAfter(':').ifBlank { id } else displayName(context, root) ?: id
                DownloadFolder(it, label)
            }
            prefs(context).edit().putString("tree", next?.tree?.toString()).putString("label", next?.label).apply()
            if (previous != null && previous.tree != uri) {
                runCatching { context.contentResolver.releasePersistableUriPermission(previous.tree, FLAGS) }
            }
            return next
        }
    }
}

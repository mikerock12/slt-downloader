package br.com.smellsliketech.downloader

import android.app.Application
import android.net.Uri
import androidx.compose.runtime.*
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.*

data class QueueRow(val label: String, val media: PublishedMedia? = null)

class QueueModel(private val app: Application) : AndroidViewModel(app) {
    var folder by mutableStateOf(DownloadFolder.load(app))
        private set

    fun selectFolder(uri: Uri?) {
        if (busy) return
        try {
            folder = DownloadFolder.select(app, uri)
            status = if (folder == null) "Pastas padrão restauradas." else "Pasta de download atualizada."
        } catch (_: Exception) {
            status = "Não foi possível manter o acesso. Escolha outra pasta."
        }
    }

    var url by mutableStateOf("")
    var settings by mutableStateOf(DownloadSettings())
    var links by mutableStateOf(emptyList<String>())
    val rows = mutableStateListOf<QueueRow>()
    var active by mutableStateOf(-1)
    var status by mutableStateOf("")
    var progress by mutableFloatStateOf(0f)
    var busy by mutableStateOf(false)
    var ready by mutableStateOf(false)
    var downloaded by mutableStateOf<PublishedMedia?>(null)
    var updateLine by mutableStateOf("Verificando atualização…")
    private var engine: DownloadEngine? = null
    private var started = false

    fun prepare(shared: String) {
        if (started) return
        started = true
        url = shared
        viewModelScope.launch {
            try {
                withContext(Dispatchers.IO) {
                    YtDlpUpdater.update(app) { update ->
                        viewModelScope.launch {
                            progress = update.percent / 100f
                            updateLine = formatUpdate(update)
                        }
                    }
                }
                updateLine = "✓ yt-dlp atualizado"
            } catch (error: Exception) {
                updateLine = "Usando a versão instalada do yt-dlp."
            }
            ready = true
            progress = 0f
        }
    }

    fun clearList() {
        links = emptyList()
        rows.clear()
        downloaded = null
        progress = 0f
        status = ""
    }

    fun importList(uri: Uri) {
        if (busy) return
        busy = true
        viewModelScope.launch {
            try {
                val parsed = withContext(Dispatchers.IO) {
                    app.contentResolver.openInputStream(uri)?.bufferedReader()?.useLines { LinkList.parse(it) }
                        ?: error("Não foi possível abrir o TXT.")
                }
                clearList()
                links = parsed.links
                rows.addAll(links.map { QueueRow("Aguardando · $it") })
                status = "${links.size} link(s) · ${parsed.invalid} entrada(s) inválida(s) ignorada(s)."
            } catch (error: Exception) {
                status = "Erro ao ler a lista. ${error.message}"
            } finally { busy = false }
        }
    }

    fun start(mode: DownloadMode) {
        if (!ready || busy) return
        val queue = links.ifEmpty {
            val check = UrlGuard.normalize(url)
            if (!check.ok) {
                status = check.error
                return
            }
            listOf(check.url)
        }
        val options = settings
        val worker = DownloadEngine(app, folder)
        engine = worker
        busy = true
        downloaded = null
        rows.clear()
        rows.addAll(queue.map { QueueRow("Aguardando · $it") })
        viewModelScope.launch {
            var done = 0
            var failed = 0
            try {
                for ((i, link) in queue.withIndex()) {
                    ensureActive()
                    if (worker.cancelled) break
                    active = i
                    progress = 0f
                    val prefix = "${i + 1}/${queue.size} · "
                    status = prefix + "Preparando…"
                    rows[i] = QueueRow("Baixando · $link")
                    try {
                        val media = withContext(Dispatchers.IO) {
                            worker.download(link, mode, options) { value, message ->
                                viewModelScope.launch {
                                    if (engine === worker && active == i && !worker.cancelled) {
                                        progress = (value / 100f).coerceIn(0f, 1f)
                                        status = prefix + message
                                    }
                                }
                            }
                        }
                        rows[i] = QueueRow("100% · ${media.name}", media)
                        downloaded = media
                        done++
                        progress = 1f
                    } catch (error: Exception) {
                        if (error is CancellationException) throw error
                        if (worker.cancelled) break
                        rows[i] = QueueRow("Falha · ${friendlyError(error.message).take(200)} · $link")
                        failed++
                    }
                }
                if (worker.cancelled) {
                    for (i in (done + failed) until queue.size) rows[i] = QueueRow("Cancelado · ${queue[i]}")
                }
                status = (if (worker.cancelled) "Fila cancelada" else "Fila finalizada") +
                    " · $done concluído(s) · $failed falha(s)"
            } finally {
                engine = null
                active = -1
                busy = false
            }
        }
    }

    fun cancelQueue() {
        val worker = engine ?: return
        viewModelScope.launch(Dispatchers.IO) { worker.cancel() }
    }

    override fun onCleared() {
        engine?.cancel()
    }

    private fun formatUpdate(update: UpdateProgress): String {
        val eta = update.etaSeconds?.takeIf { it > 0 }?.let { seconds ->
            if (seconds >= 60) " · tempo estimado ${seconds / 60} min ${seconds % 60} s"
            else " · tempo estimado ${seconds} s"
        }.orEmpty()
        return "${update.percent.toInt()}%$eta · ${update.message}"
    }

    private fun friendlyError(message: String?): String {
        val text = message.orEmpty()
        val line = text.lineSequence().map { it.trim() }.lastOrNull {
            it.startsWith("ERROR") || it.contains("login", ignoreCase = true) || it.contains("not available", ignoreCase = true)
        }
        return line ?: text.ifBlank { "O download falhou. Confira o link e tente de novo." }
    }
}

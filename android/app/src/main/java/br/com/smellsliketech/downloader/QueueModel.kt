package br.com.smellsliketech.downloader

import android.app.Application
import android.net.Uri
import androidx.compose.runtime.*
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.*

data class QueueRow(val label: String, val media: PublishedMedia? = null)

data class PendingCarousel(
    val url: String,
    val mode: DownloadMode,
    val inspection: CarouselInspection
)

class QueueModel(private val app: Application) : AndroidViewModel(app) {
    var folder by mutableStateOf(DownloadFolder.load(app))
        private set

    var hasSession by mutableStateOf(CookieStore.hasActiveSession(app))
        private set

    var sessionSummary by mutableStateOf(CookieStore.statusSummary(app))
        private set

    fun refreshSession(message: String? = null) {
        hasSession = CookieStore.hasActiveSession(app)
        sessionSummary = CookieStore.statusSummary(app)
        if (!message.isNullOrBlank()) status = message
    }

    fun importCookies(uri: Uri) {
        if (busy) return
        viewModelScope.launch {
            try {
                val count = withContext(Dispatchers.IO) {
                    val text = app.contentResolver.openInputStream(uri)?.bufferedReader(Charsets.UTF_8)?.use { it.readText() }
                        ?: error("Não foi possível abrir o arquivo cookies.txt.")
                    CookieStore.importCookiesText(app, text)
                }
                refreshSession("$count cookie(s) importado(s) com sucesso.")
            } catch (error: Exception) {
                status = error.message ?: "Erro ao importar cookies.txt."
            }
        }
    }

    fun clearSessions() {
        CookieStore.clearAll(app)
        refreshSession("Sessões locais removidas.")
    }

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
    var pendingCarousel by mutableStateOf<PendingCarousel?>(null)
    var updateLine by mutableStateOf("Verificando atualização…")
    private var engine: DownloadEngine? = null
    private var started = false

    fun prepare(shared: String) {
        if (started) return
        started = true
        url = shared
        viewModelScope.launch {
            var finalMessage = "yt-dlp e plugins atualizados."
            try {
                withContext(Dispatchers.IO) {
                    YtDlpUpdater.update(app) { update ->
                        if (update.done) finalMessage = update.message
                        viewModelScope.launch {
                            progress = update.percent / 100f
                            updateLine = formatUpdate(update)
                        }
                    }
                }
                updateLine = "✓ $finalMessage"
            } catch (error: Exception) {
                updateLine = "Usando a versão instalada dos plugins."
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

    fun cancelCarouselSelection() {
        pendingCarousel = null
        status = "Seleção cancelada."
    }

    fun confirmCarouselSelection(selected: List<CarouselEntry>) {
        val pending = pendingCarousel ?: return
        pendingCarousel = null
        if (selected.isEmpty() || busy) return
        val targets = selected.map { entry ->
            DownloadTarget(
                url = pending.inspection.canonicalUrl ?: pending.url,
                playlistIndex = entry.playlistIndex,
                displayLabel = "${entry.summary} · ${entry.title}",
                directMediaUrl = entry.directMediaUrl ?: entry.thumbnailUrl,
                suggestedTitle = entry.title
            )
        }
        runTargets(targets, pending.mode)
    }

    fun start(mode: DownloadMode) {
        if (!ready || busy) return
        val fromList = links.isNotEmpty()
        val queue = links.ifEmpty {
            val check = UrlGuard.normalize(url)
            if (!check.ok) {
                status = check.error
                return
            }
            listOf(check.url)
        }
        val worker = DownloadEngine(app, folder)
        engine = worker
        busy = true
        downloaded = null
        rows.clear()
        viewModelScope.launch {
            val targets = mutableListOf<DownloadTarget>()
            val cookieProvider: (String) -> String? = { targetUrl ->
                CookieStore.buildCookieHeaderForUrl(app, targetUrl)
            }
            try {
                for (rawLink in queue) {
                    ensureActive()
                    if (worker.cancelled) break
                    val link = if (UrlResolver.needsResolution(rawLink)) {
                        status = "Resolvendo link compartilhado…"
                        withContext(Dispatchers.IO) { UrlResolver.resolve(rawLink, cookieProvider) }
                    } else {
                        UrlResolver.normalizeCanonical(rawLink)
                    }

                    if (mode == DownloadMode.IMAGE) {
                        status = "Procurando imagens no link…"
                        val inspection = withContext(Dispatchers.IO) {
                            ImageExtractor.extract(
                                url = link,
                                ytDlpDumpFallback = { u -> worker.dumpSingleJson(u) },
                                galleryDlDumpFallback = { u -> worker.dumpGalleryDlJson(u) },
                                cookieHeaderProvider = cookieProvider
                            )
                        }
                        if (inspection.entries.isEmpty()) {
                            error(
                                if (hasSession) "Nenhuma imagem encontrada neste link."
                                else "Nenhuma imagem pública encontrada. Se o post ou story exigir login, toque em Contas para entrar na sua conta."
                            )
                        }
                        if (inspection.entries.size > 1 && !fromList) {
                            engine = null
                            active = -1
                            busy = false
                            status = "${inspection.entries.size} imagens encontradas. Escolha quais baixar."
                            pendingCarousel = PendingCarousel(inspection.canonicalUrl ?: link, mode, inspection)
                            return@launch
                        }
                        targets.addAll(inspection.entries.map { entry ->
                            DownloadTarget(
                                url = inspection.canonicalUrl ?: link,
                                playlistIndex = entry.playlistIndex,
                                displayLabel = "${entry.summary} · ${entry.title}",
                                directMediaUrl = entry.directMediaUrl ?: entry.thumbnailUrl,
                                suggestedTitle = entry.title
                            )
                        })
                    } else if (DownloadEngine.isAudioCollectionUrl(link)) {
                        status = "Lendo faixas do álbum/playlist…"
                        val tracks = withContext(Dispatchers.IO) { worker.expandCollection(link) }
                        if (tracks.isNotEmpty()) targets.addAll(tracks.map { DownloadTarget(it) })
                        else targets.add(DownloadTarget(link))
                    } else if (MediaCarousel.mayContainMultipleVideos(link)) {
                        status = "Analisando vídeos do carrossel / story…"
                        val inspection = withContext(Dispatchers.IO) { worker.inspectCarousel(link) }
                        val resolvedUrl = UrlResolver.normalizeCanonical(inspection.canonicalUrl ?: link)
                        if (inspection.isMultiItem && inspection.entries.size == 1) {
                            val only = inspection.entries[0]
                            targets.add(DownloadTarget(resolvedUrl, only.playlistIndex, "${only.summary} · ${only.title}", only.directMediaUrl, only.title))
                        } else if (inspection.isMultiItem && inspection.entries.size > 1) {
                            if (!fromList) {
                                engine = null
                                active = -1
                                busy = false
                                status = "${inspection.entries.size} vídeos encontrados. Escolha quais baixar."
                                pendingCarousel = PendingCarousel(resolvedUrl, mode, inspection)
                                return@launch
                            } else {
                                targets.addAll(inspection.entries.map { entry ->
                                    DownloadTarget(resolvedUrl, entry.playlistIndex, "${entry.summary} · ${entry.title}", entry.directMediaUrl, entry.title)
                                })
                            }
                        } else {
                            targets.add(DownloadTarget(resolvedUrl))
                        }
                    } else {
                        targets.add(DownloadTarget(link))
                    }
                }
            } catch (error: Exception) {
                if (error is CancellationException) throw error
                status = if (worker.cancelled) "Análise cancelada." else friendlyError(error.message)
                engine = null
                active = -1
                busy = false
                return@launch
            }
            if (worker.cancelled) {
                status = "Análise cancelada."
                engine = null
                active = -1
                busy = false
                return@launch
            }
            executeQueue(worker, targets, mode)
        }
    }

    private fun runTargets(targets: List<DownloadTarget>, mode: DownloadMode) {
        val worker = DownloadEngine(app, folder)
        engine = worker
        busy = true
        downloaded = null
        rows.clear()
        viewModelScope.launch {
            executeQueue(worker, targets, mode)
        }
    }

    private suspend fun executeQueue(worker: DownloadEngine, targets: List<DownloadTarget>, mode: DownloadMode) {
        val options = settings
        rows.addAll(targets.map { QueueRow("Aguardando · ${it.queueText}") })
        var done = 0
        var failed = 0
        try {
            for ((i, target) in targets.withIndex()) {
                currentCoroutineContext().ensureActive()
                if (worker.cancelled) break
                active = i
                progress = 0f
                val prefix = "${i + 1}/${targets.size} · "
                status = prefix + "Preparando…"
                rows[i] = QueueRow("Baixando · ${target.queueText}")
                try {
                    val media = withContext(Dispatchers.IO) {
                        if (mode == DownloadMode.IMAGE) {
                            worker.downloadImage(target, options) { value, message ->
                                viewModelScope.launch {
                                    if (engine === worker && active == i && !worker.cancelled) {
                                        progress = (value / 100f).coerceIn(0f, 1f)
                                        status = prefix + message
                                    }
                                }
                            }
                        } else {
                            worker.download(target.url, mode, options, target.playlistIndex, target.directMediaUrl, target.suggestedTitle) { value, message ->
                                viewModelScope.launch {
                                    if (engine === worker && active == i && !worker.cancelled) {
                                        progress = (value / 100f).coerceIn(0f, 1f)
                                        status = prefix + message
                                    }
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
                    rows[i] = QueueRow("Falha · ${friendlyError(error.message).take(200)} · ${target.queueText}")
                    failed++
                }
            }
            if (worker.cancelled) {
                for (i in (done + failed) until targets.size) rows[i] = QueueRow("Cancelado · ${targets[i].queueText}")
            }
            status = (if (worker.cancelled) "Fila cancelada" else "Fila finalizada") +
                " · $done concluído(s) · $failed falha(s)"
        } finally {
            engine = null
            active = -1
            busy = false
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
        if (text.contains("429", ignoreCase = true) || text.contains("Too Many Requests", ignoreCase = true)) {
            return "O site limitou temporariamente as requisições (429). Aguarde alguns instantes e tente novamente, ou cole o link direto da mídia."
        }
        if (text.contains("No video formats found", ignoreCase = true)) {
            return "Nenhum vídeo encontrado neste link (o post ou story pode conter apenas imagens)."
        }
        if (text.contains("login required", ignoreCase = true) ||
            text.contains("logged-in", ignoreCase = true) ||
            text.contains("You need to log in", ignoreCase = true) ||
            text.contains("empty media response", ignoreCase = true) ||
            text.contains("401 Unauthorized", ignoreCase = true)) {
            return "Este post, story ou perfil exige login na rede social. Toque em Contas para entrar na sua conta e tente novamente."
        }
        val line = text.lineSequence().map { it.trim() }.lastOrNull {
            it.startsWith("ERROR") || it.contains("login", ignoreCase = true) || it.contains("not available", ignoreCase = true)
        }
        return line ?: text.ifBlank { "O download falhou. Confira o link e tente de novo." }
    }
}

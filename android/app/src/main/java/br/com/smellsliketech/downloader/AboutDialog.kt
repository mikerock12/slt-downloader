package br.com.smellsliketech.downloader

import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

@Composable
fun AboutDialog(close: () -> Unit) {
    val scope = rememberCoroutineScope()
    val browser = LocalUriHandler.current
    var message by remember { mutableStateOf("") }
    var checking by remember { mutableStateOf(false) }

    fun browse(url: String) {
        try { browser.openUri(url) }
        catch (_: Exception) { message = "Não foi possível abrir o navegador." }
    }

    AlertDialog(
        onDismissRequest = close,
        title = { Text("Sobre o SLT Downloader") },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState())) {
                Text("Versão ${BuildConfig.VERSION_NAME} · Android · build ${BuildConfig.VERSION_CODE}")
                Text("Smells Like Tech · GPL-3.0")
                Spacer(Modifier.height(12.dp))
                Text("Downloads de vídeo, áudio e imagens com yt-dlp, gallery-dl, FFmpeg e plugins extratores. Todos os plugins são atualizados na abertura. Use Contas para baixar backups da sua própria rede.")
                Spacer(Modifier.height(12.dp))
                Button(enabled = !checking, onClick = {
                    checking = true
                    message = ""
                    scope.launch {
                        try {
                            message = withContext(Dispatchers.IO) { AppUpdate.check() }
                        } catch (e: CancellationException) {
                            throw e
                        } catch (_: Exception) {
                            message = "Não foi possível consultar o portal. Tente novamente."
                        } finally { checking = false }
                    }
                }) { Text(if (checking) "Verificando…" else "Verificar atualizações") }
                if (message.isNotBlank()) Text(message)
                TextButton(onClick = { browse(AppUpdate.PORTAL) }) { Text("Portal de downloads") }
                TextButton(onClick = { browse(AppUpdate.PROJECT) }) { Text("Código e licença") }
            }
        },
        confirmButton = { TextButton(onClick = close) { Text("Fechar") } }
    )
}

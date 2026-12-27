package br.com.smellsliketech.downloader

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Intent
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        val shared = intent?.getStringExtra(Intent.EXTRA_TEXT).orEmpty()
        val engine = DownloadEngine(this)
        setContent {
            val orange = Color(0xFFFF7A1A)
            val bg = Color(0xFF121212)
            MaterialTheme(colorScheme = darkColorScheme(primary = orange, background = bg, surface = bg)) {
                var url by remember { mutableStateOf(shared) }
                var status by remember { mutableStateOf("Verificando atualização...") }
                var progress by remember { mutableFloatStateOf(0f) }
                var busy by remember { mutableStateOf(false) }
                var ready by remember { mutableStateOf(false) }
                var downloaded by remember { mutableStateOf<PublishedMedia?>(null) }
                var updateLine by remember { mutableStateOf("0% · Verificando atualização do yt-dlp...") }
                val scope = rememberCoroutineScope()

                LaunchedEffect(Unit) {
                    try {
                        withContext(Dispatchers.IO) {
                            YtDlpUpdater.update(this@MainActivity) { update ->
                                runOnUiThread {
                                    progress = (update.percent / 100f).coerceIn(0f, 1f)
                                    updateLine = formatUpdate(update)
                                    status = update.message
                                }
                            }
                        }
                        ready = true
                        progress = 1f
                        status = "✓ Atualizado com sucesso. O app pode ser usado."
                        updateLine = "✓ 100% · Atualizado com sucesso. O app pode ser usado."
                    } catch (error: Exception) {
                        ready = true
                        status = "Não foi possível atualizar agora. O app pode ser usado com a versão instalada."
                        updateLine = status
                    }
                }

                fun start(mode: DownloadMode) {
                    if (!ready) {
                        status = "Aguarde a atualização terminar."
                        return
                    }
                    val check = UrlGuard.normalize(url)
                    if (!check.ok) {
                        status = check.error
                        return
                    }
                    busy = true
                    downloaded = null
                    progress = 0f
                    status = if (mode == DownloadMode.VIDEO) {
                        "Baixando vídeo na melhor qualidade..."
                    } else {
                        "Baixando áudio na melhor qualidade..."
                    }
                    scope.launch {
                        try {
                            val media = withContext(Dispatchers.IO) {
                                engine.download(check.url, mode) { value, line ->
                                    progress = (value / 100f).coerceIn(0f, 1f)
                                    if (line.isNotBlank() && !line.startsWith("WARNING")) status = line
                                }
                            }
                            progress = 1f
                            downloaded = media
                            status = "Concluído: ${media.location}"
                        } catch (error: Exception) {
                            status = friendlyError(error.message)
                        } finally {
                            busy = false
                        }
                    }
                }

                Column(
                    modifier = Modifier
                        .fillMaxSize()
                        .background(bg)
                        .statusBarsPadding()
                        .navigationBarsPadding()
                        .verticalScroll(rememberScrollState())
                        .padding(horizontal = 20.dp)
                        .padding(top = 28.dp, bottom = 20.dp),
                    verticalArrangement = Arrangement.Top
                ) {
                    Text("SLT Downloader", color = orange, fontSize = 28.sp, fontWeight = FontWeight.SemiBold)
                    Spacer(Modifier.height(8.dp))
                    Text(
                        "Cole o link. Baixe o vídeo na qualidade máxima ou o áudio na qualidade máxima.",
                        color = Color(0xFFD2D2D2),
                        fontSize = 15.sp
                    )
                    Spacer(Modifier.height(16.dp))
                    Text(updateLine, color = if (ready) Color(0xFF7DDA8A) else Color(0xFFFFBA5C), fontSize = 14.sp)
                    Spacer(Modifier.height(16.dp))
                    OutlinedTextField(
                        value = url,
                        onValueChange = { url = it },
                        modifier = Modifier.fillMaxWidth(),
                        enabled = ready && !busy,
                        singleLine = true,
                        placeholder = { Text("https://...") },
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedTextColor = Color.White,
                            unfocusedTextColor = Color.White,
                            focusedBorderColor = orange,
                            unfocusedBorderColor = Color(0xFF444444),
                            cursorColor = orange
                        )
                    )
                    Spacer(Modifier.height(10.dp))
                    Button(
                        onClick = {
                            val clip = getSystemService(ClipboardManager::class.java)
                            val text = clip.primaryClip?.getItemAt(0)?.coerceToText(this@MainActivity)?.toString()
                            if (!text.isNullOrBlank()) url = text.trim()
                        },
                        enabled = ready && !busy,
                        colors = ButtonDefaults.buttonColors(containerColor = Color(0xFF303030), contentColor = Color.White),
                        modifier = Modifier.fillMaxWidth()
                    ) { Text("Colar") }
                    Spacer(Modifier.height(16.dp))
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Button(
                            onClick = { start(DownloadMode.VIDEO) },
                            enabled = ready && !busy,
                            modifier = Modifier.weight(1f).height(56.dp),
                            shape = RoundedCornerShape(12.dp),
                            colors = ButtonDefaults.buttonColors(containerColor = orange, contentColor = Color.Black)
                        ) { Text("Baixar vídeo (máxima)", fontWeight = FontWeight.SemiBold) }
                        Button(
                            onClick = { start(DownloadMode.AUDIO) },
                            enabled = ready && !busy,
                            modifier = Modifier.weight(1f).height(56.dp),
                            shape = RoundedCornerShape(12.dp),
                            colors = ButtonDefaults.buttonColors(containerColor = Color(0xFFFFBA5C), contentColor = Color.Black)
                        ) { Text("Baixar áudio (máxima)", fontWeight = FontWeight.SemiBold) }
                    }
                    Spacer(Modifier.height(18.dp))
                    LinearProgressIndicator(
                        progress = { progress },
                        modifier = Modifier.fillMaxWidth(),
                        color = orange,
                        trackColor = Color(0xFF303030)
                    )
                    Spacer(Modifier.height(12.dp))
                    Text(status, color = Color(0xFFDCDCDC), fontSize = 14.sp)
                    if (downloaded != null) {
                        Spacer(Modifier.height(14.dp))
                        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                            Button(
                                onClick = { openDownloaded(downloaded!!) },
                                enabled = !busy,
                                modifier = Modifier.weight(1f).height(52.dp),
                                shape = RoundedCornerShape(12.dp),
                                colors = ButtonDefaults.buttonColors(containerColor = orange, contentColor = Color.Black)
                            ) { Text("Abrir", fontWeight = FontWeight.SemiBold) }
                            Button(
                                onClick = { shareDownloaded(downloaded!!) },
                                enabled = !busy,
                                modifier = Modifier.weight(1f).height(52.dp),
                                shape = RoundedCornerShape(12.dp),
                                colors = ButtonDefaults.buttonColors(containerColor = Color(0xFFFFBA5C), contentColor = Color.Black)
                            ) { Text("Compartilhar", fontWeight = FontWeight.SemiBold) }
                        }
                    }
                    Spacer(Modifier.height(18.dp))
                    Text(
                        "YouTube, Instagram, Facebook, X, Threads, TikTok, Kwai e outros sites suportados pelo yt-dlp. Use só com conteúdo que você tem direito de baixar.",
                        color = Color(0xFFA0A0A0),
                        fontSize = 13.sp
                    )
                    Spacer(Modifier.height(8.dp))
                    Text(
                        "Vídeos: Movies/SLT Downloader · Áudios: Music/SLT Downloader",
                        color = Color(0xFFA0A0A0),
                        fontSize = 13.sp
                    )
                }
            }
        }
    }

    private fun openDownloaded(media: PublishedMedia) {
        val intent = Intent(Intent.ACTION_VIEW).apply {
            setDataAndType(media.uri, media.mime)
            clipData = ClipData.newRawUri(media.name, media.uri)
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        }
        startActivity(Intent.createChooser(intent, "Abrir"))
    }

    private fun shareDownloaded(media: PublishedMedia) {
        val intent = Intent(Intent.ACTION_SEND).apply {
            type = media.mime
            putExtra(Intent.EXTRA_STREAM, media.uri)
            clipData = ClipData.newRawUri(media.name, media.uri)
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        }
        startActivity(Intent.createChooser(intent, "Compartilhar"))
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

package br.com.smellsliketech.downloader

import android.content.ClipData
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.activity.viewModels
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.material3.*
import androidx.compose.ui.Alignment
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
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        val shared = intent?.getStringExtra(Intent.EXTRA_TEXT).orEmpty()
        val state by viewModels<QueueModel>()
        setContent { with(state) {
            val orange = Color(0xFFFF7A1A)
            val bg = Color(0xFF121212)
            MaterialTheme(colorScheme = darkColorScheme(primary = orange, background = bg, surface = bg)) {
                LaunchedEffect(Unit) { prepare(shared) }
                val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) {
                    it?.let { uri -> importList(uri) }
                }
                val cookiePicker = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) {
                    it?.let { uri -> importCookies(uri) }
                }
                var about by remember { mutableStateOf(false) }
                if (about) AboutDialog { about = false }
                var accounts by remember { mutableStateOf(false) }
                if (accounts) {
                    AccountsDialog(
                        sessionSummary = sessionSummary,
                        hasSession = hasSession,
                        onImportCookies = { cookiePicker.launch(arrayOf("text/plain", "application/octet-stream", "*/*")) },
                        onSessionUpdated = { msg -> refreshSession(msg) },
                        onClearSessions = { clearSessions() },
                        onDismiss = { accounts = false }
                    )
                }
                pendingCarousel?.let { pending ->
                    CarouselPickerDialog(
                        inspection = pending.inspection,
                        onDismiss = { cancelCarouselSelection() },
                        onConfirm = { confirmCarouselSelection(it) }
                    )
                }
                val folderPicker = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocumentTree()) {
                    if (it != null) selectFolder(it)
                }
                var pending by remember { mutableStateOf<DownloadMode?>(null) }
                val storagePermission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { allowed ->
                    if (allowed) pending?.let { start(it) }
                    else status = "Para salvar sem essa permissão, use Escolher pasta."
                    pending = null
                }
                val enabled = ready && !busy && pending == null
                fun download(mode: DownloadMode) {
                    val permission = android.Manifest.permission.WRITE_EXTERNAL_STORAGE
                    if (android.os.Build.VERSION.SDK_INT < 29 && folder == null &&
                        checkSelfPermission(permission) != android.content.pm.PackageManager.PERMISSION_GRANTED) {
                        pending = mode
                        storagePermission.launch(permission)
                    } else start(mode)
                }
                var advanced by remember { mutableStateOf<DownloadMode?>(null) }
                advanced?.let { mode ->
                    SettingsDialog(mode, settings, { advanced = null }) {
                        settings = it
                        advanced = null
                    }
                }
                val queueState = rememberLazyListState()
                LaunchedEffect(active) {
                    if (active in rows.indices) queueState.scrollToItem(active)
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
                    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                        Text("SLT Downloader", modifier = Modifier.weight(1f), color = orange,
                            fontSize = 25.sp, fontWeight = FontWeight.SemiBold)
                        TextButton(onClick = { accounts = true }) {
                            Text(
                                if (hasSession) "Contas · ✓" else "Contas",
                                color = if (hasSession) Color(0xFF7DDA8A) else orange
                            )
                        }
                        TextButton(onClick = { about = true }) { Text("Sobre") }
                    }
                    Spacer(Modifier.height(8.dp))
                    Text(
                        "Cole um link ou importe um TXT com um link por linha.",
                        color = Color(0xFFD2D2D2),
                        fontSize = 15.sp
                    )
                    Spacer(Modifier.height(16.dp))
                    Text(updateLine, color = if (ready) Color(0xFF7DDA8A) else Color(0xFFFFBA5C), fontSize = 14.sp)
                    Spacer(Modifier.height(16.dp))
                    if (links.isEmpty()) OutlinedTextField(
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
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                        if (links.isEmpty()) {
                            OutlinedButton(onClick = {
                                val clip = getSystemService(ClipboardManager::class.java)
                                val text = clip.primaryClip?.getItemAt(0)?.coerceToText(this@MainActivity)
                                if (!text.isNullOrBlank()) url = text.toString().trim()
                            }, enabled = enabled) { Text("Colar") }
                        } else Text("${links.size} link(s)", color = Color.White)
                        OutlinedButton(onClick = {
                            if (links.isEmpty()) picker.launch(arrayOf("text/plain", "application/octet-stream"))
                            else clearList()
                        }, enabled = enabled, modifier = Modifier.weight(1f)) {
                            Text(if (links.isEmpty()) "Importar .txt" else "Remover lista")
                        }
                    }
                    Spacer(Modifier.height(8.dp))
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        Column(Modifier.weight(1f)) {
                            Quality("Vídeo", videoChoices, settings.resolution, enabled, { advanced = DownloadMode.VIDEO }) {
                                settings = settings.copy(resolution = it)
                            }
                            Button(onClick = { download(DownloadMode.VIDEO) }, enabled = enabled,
                                modifier = Modifier.fillMaxWidth(), shape = RoundedCornerShape(12.dp),
                                colors = ButtonDefaults.buttonColors(containerColor = orange, contentColor = Color.Black)
                            ) { Text("Baixar ${settings.videoFormat.uppercase()}") }
                        }
                        Column(Modifier.weight(1f)) {
                            Quality("Áudio", audioChoices, settings.bitrate, enabled, { advanced = DownloadMode.AUDIO }) {
                                settings = settings.copy(bitrate = it, sampleRate = if (it == 320) 48000 else 44100, channels = 2)
                            }
                            Button(onClick = { download(DownloadMode.AUDIO) }, enabled = enabled,
                                modifier = Modifier.fillMaxWidth(), shape = RoundedCornerShape(12.dp),
                                colors = ButtonDefaults.buttonColors(containerColor = Color(0xFFFFBA5C), contentColor = Color.Black)
                            ) { Text("Baixar ${settings.audioFormat.uppercase()}") }
                            Text("${settings.sampleRate} Hz · " + if (settings.channels == 2) "Estéreo" else "Mono",
                                fontSize = 12.sp, color = Color.LightGray)
                        }
                    }
                    Spacer(Modifier.height(6.dp))
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.Bottom) {
                        Column(Modifier.weight(1f)) {
                            Quality("Imagem", imageChoices, settings.imageResolution, enabled, { advanced = DownloadMode.IMAGE }) {
                                val q = when (it) { 720 -> 75; 1080 -> 85; else -> 92 }
                                settings = settings.copy(imageResolution = it, imageQuality = q)
                            }
                        }
                        Column(Modifier.weight(1f)) {
                            Button(
                                onClick = { download(DownloadMode.IMAGE) },
                                enabled = enabled,
                                modifier = Modifier.fillMaxWidth(),
                                shape = RoundedCornerShape(12.dp),
                                colors = ButtonDefaults.buttonColors(containerColor = Color(0xFF5CC8FF), contentColor = Color.Black)
                            ) {
                                val fmt = settings.imageFormat.uppercase()
                                Text(if (fmt == "PNG") "Baixar $fmt" else "Baixar $fmt · ${settings.imageQuality}%")
                            }
                        }
                    }
                    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.clickable(enabled) {
                        settings = settings.copy(normalize = !settings.normalize)
                    }) {
                        Checkbox(settings.normalize, null, enabled = enabled, modifier = Modifier.padding(12.dp))
                        Text("Normalizar o áudio da lista", color = Color.White, fontSize = 14.sp)
                    }
                    Text(
                        folder?.let { "Salvar em · ${it.label}" }
                            ?: "Vídeos em Movies/SLT Downloader · Áudios em Music/SLT Downloader\nImagens em Pictures/SLT Downloader",
                        color = Color.LightGray, fontSize = 13.sp
                    )
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        TextButton(enabled = enabled, onClick = { folderPicker.launch(folder?.tree) }) {
                            Text("Escolher pasta")
                        }
                        if (folder != null) TextButton(enabled = enabled, onClick = { selectFolder(null) }) {
                            Text("Usar padrão")
                        }
                    }
                    Spacer(Modifier.height(8.dp))
                    LinearProgressIndicator(
                        progress = { progress },
                        modifier = Modifier.fillMaxWidth(),
                        color = orange,
                        trackColor = Color(0xFF303030)
                    )
                    Spacer(Modifier.height(12.dp))
                    Text(status, color = Color(0xFFDCDCDC), fontSize = 14.sp)
                    if (busy && active >= 0) TextButton(onClick = { cancelQueue() }) { Text("Cancelar fila") }
                    if (rows.isNotEmpty()) {
                        LazyColumn(Modifier.fillMaxWidth().heightIn(max = 190.dp), state = queueState) {
                            itemsIndexed(rows) { index, row ->
                                Text("${index + 1} · ${row.label}", fontSize = 13.sp,
                                    color = if (row.media != null && row.media == downloaded) orange else Color.LightGray,
                                    modifier = Modifier.fillMaxWidth().clickable(!busy && row.media != null) {
                                        downloaded = row.media
                                    }.padding(vertical = 7.dp))
                            }
                        }
                    }
                    if (downloaded != null && !busy) {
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
                        "YouTube, Instagram, Facebook, X, Threads, TikTok, Kwai, Spotify, Deezer, Apple Music, TIDAL, SoundCloud e outros streamings. Use só com conteúdo que você tem direito de baixar para backups pessoais.",
                        color = Color(0xFFA0A0A0),
                        fontSize = 13.sp
                    )
                }
            }
        } }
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

}

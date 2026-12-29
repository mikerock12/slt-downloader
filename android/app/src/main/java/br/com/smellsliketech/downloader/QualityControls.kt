package br.com.smellsliketech.downloader

import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

val videoChoices = mapOf(360 to "Baixa · 360p", 720 to "Média · 720p", 0 to "Alta · máxima",
    480 to "480p", 1080 to "1080p", 1440 to "1440p", 2160 to "2160p")
val audioChoices = mapOf(96 to "Baixa · 96 kbps", 192 to "Média · 192 kbps", 320 to "Alta · 320 kbps",
    128 to "128 kbps", 160 to "160 kbps", 224 to "224 kbps", 256 to "256 kbps")
val imageChoices = mapOf(720 to "Baixa · 720p", 1080 to "Média · 1080p", 0 to "Alta · original",
    1440 to "1440p", 2160 to "2160p")
val imageQualityChoices = mapOf(75 to "75%", 85 to "85%", 92 to "92%", 100 to "100%")

@Composable
fun Quality(label: String, choices: Map<Int, String>, selected: Int, enabled: Boolean,
            more: () -> Unit, select: (Int) -> Unit) {
    Column {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(label, Modifier.weight(1f), color = MaterialTheme.colorScheme.onBackground)
            IconButton(onClick = more, enabled = enabled,
                modifier = Modifier.semantics { contentDescription = "Ajustes de $label" }) {
                Text("•••", maxLines = 1, softWrap = false, fontSize = 15.sp, color = MaterialTheme.colorScheme.primary)
            }
        }
        Choice(choices.filterKeys { it in choices.keys.take(3) || it == selected }, selected, enabled, select)
    }
}

@Composable
private fun <T> Choice(choices: Map<T, String>, selected: T, enabled: Boolean = true, select: (T) -> Unit) {
    var show by remember { mutableStateOf(false) }
    Box {
        OutlinedButton(onClick = { show = true }, modifier = Modifier.fillMaxWidth(),
            contentPadding = PaddingValues(horizontal = 4.dp), enabled = enabled) {
            Text("${choices.getValue(selected)} ▾", fontSize = 13.sp)
        }
        DropdownMenu(expanded = show, onDismissRequest = { show = false }) {
            choices.forEach { (value, label) ->
                DropdownMenuItem(text = { Text(label) }, onClick = { show = false; select(value) })
            }
        }
    }
}

@Composable
fun SettingsDialog(mode: DownloadMode, settings: DownloadSettings, close: () -> Unit, apply: (DownloadSettings) -> Unit) {
    var draft by remember { mutableStateOf(settings) }
    val title = when (mode) {
        DownloadMode.VIDEO -> "Ajustes de vídeo"
        DownloadMode.AUDIO -> "Ajustes de áudio"
        DownloadMode.IMAGE -> "Ajustes de imagem"
    }
    AlertDialog(onDismissRequest = close,
        title = { Text(title) },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState())) {
                Text("Formato")
                when (mode) {
                    DownloadMode.VIDEO -> {
                        Choice(mapOf("mp4" to "MP4", "mkv" to "MKV"), draft.videoFormat) { draft = draft.copy(videoFormat = it) }
                        Text("Resolução")
                        Choice(videoChoices, draft.resolution) { draft = draft.copy(resolution = it) }
                    }
                    DownloadMode.AUDIO -> {
                        Choice(mapOf("mp3" to "MP3", "m4a" to "M4A (AAC)"), draft.audioFormat) { draft = draft.copy(audioFormat = it) }
                        Text("Taxa de bits")
                        Choice(audioChoices, draft.bitrate) { draft = draft.copy(bitrate = it) }
                        Text("Amostragem")
                        Choice(mapOf(44100 to "44,1 kHz", 48000 to "48 kHz"), draft.sampleRate) { draft = draft.copy(sampleRate = it) }
                        Text("Canais")
                        Choice(mapOf(1 to "Mono", 2 to "Estéreo"), draft.channels) { draft = draft.copy(channels = it) }
                    }
                    DownloadMode.IMAGE -> {
                        Choice(mapOf("jpg" to "JPG", "png" to "PNG", "webp" to "WEBP"), draft.imageFormat) {
                            draft = draft.copy(imageFormat = it)
                        }
                        Text("Resolução")
                        Choice(imageChoices, draft.imageResolution) { draft = draft.copy(imageResolution = it) }
                        Text("Qualidade")
                        Choice(imageQualityChoices, draft.imageQuality) { draft = draft.copy(imageQuality = it) }
                    }
                }
            }
        },
        confirmButton = { TextButton(onClick = { apply(draft) }) { Text("Aplicar") } },
        dismissButton = { TextButton(onClick = close) { Text("Cancelar") } })
}

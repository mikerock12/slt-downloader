package br.com.smellsliketech.downloader

import android.graphics.BitmapFactory
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.net.HttpURLConnection
import java.net.URL

@Composable
fun CarouselPickerDialog(
    inspection: CarouselInspection,
    onDismiss: () -> Unit,
    onConfirm: (List<CarouselEntry>) -> Unit
) {
    val selected = remember(inspection) {
        mutableStateMapOf<Int, Boolean>().apply {
            inspection.entries.forEach { put(it.playlistIndex, true) }
        }
    }
    val selectedCount = inspection.entries.count { selected[it.playlistIndex] == true }
    val skippedText = when (inspection.skippedNonVideoCount) {
        0 -> ""
        1 -> " · 1 imagem ignorada"
        else -> " · ${inspection.skippedNonVideoCount} imagens ignoradas"
    }

    val isImages = inspection.isImageCollection
    val noun = if (isImages) "imagens encontradas" else "vídeos encontrados"
    AlertDialog(
        onDismissRequest = onDismiss,
        title = {
            Text(
                if (isImages) "Escolher imagens" else "Escolher vídeos",
                color = Color(0xFFFF7A1A),
                fontWeight = FontWeight.SemiBold
            )
        },
        text = {
            Column(Modifier.fillMaxWidth()) {
                Text(
                    "${inspection.entries.size} $noun$skippedText.",
                    color = Color(0xFFDCDCDC),
                    fontSize = 13.sp
                )
                Spacer(Modifier.height(6.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    TextButton(onClick = {
                        inspection.entries.forEach { selected[it.playlistIndex] = true }
                    }) { Text("Todos") }
                    TextButton(onClick = {
                        inspection.entries.forEach { selected[it.playlistIndex] = false }
                    }) { Text("Nenhum") }
                }
                LazyColumn(
                    modifier = Modifier.fillMaxWidth().heightIn(max = 360.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    items(inspection.entries, key = { it.playlistIndex }) { entry ->
                        val isChecked = selected[entry.playlistIndex] == true
                        CarouselEntryCard(
                            entry = entry,
                            checked = isChecked,
                            onToggle = { selected[entry.playlistIndex] = !isChecked }
                        )
                    }
                }
            }
        },
        confirmButton = {
            Button(
                enabled = selectedCount > 0,
                onClick = {
                    val chosen = inspection.entries.filter { selected[it.playlistIndex] == true }
                    if (chosen.isNotEmpty()) onConfirm(chosen)
                },
                colors = ButtonDefaults.buttonColors(
                    containerColor = Color(0xFFFF7A1A),
                    contentColor = Color.Black
                )
            ) {
                Text(if (selectedCount == 1) "Baixar 1" else "Baixar $selectedCount")
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) { Text("Cancelar") }
        }
    )
}

@Composable
private fun CarouselEntryCard(
    entry: CarouselEntry,
    checked: Boolean,
    onToggle: () -> Unit
) {
    var preview by remember(entry.thumbnailUrl) { mutableStateOf<ImageBitmap?>(null) }
    var failed by remember(entry.thumbnailUrl) { mutableStateOf(entry.thumbnailUrl.isNullOrBlank()) }

    LaunchedEffect(entry.thumbnailUrl) {
        val url = entry.thumbnailUrl
        if (url.isNullOrBlank()) {
            failed = true
            return@LaunchedEffect
        }
        val bitmap = withContext(Dispatchers.IO) { loadPreviewBitmap(url) }
        if (bitmap != null) {
            preview = bitmap
            failed = false
        } else {
            failed = true
        }
    }

    Row(
        modifier = Modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(10.dp))
            .background(Color(0xFF242424))
            .clickable { onToggle() }
            .padding(8.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Checkbox(
            checked = checked,
            onCheckedChange = { onToggle() }
        )
        Box(
            modifier = Modifier
                .size(width = 76.dp, height = 64.dp)
                .clip(RoundedCornerShape(8.dp))
                .background(Color(0xFF363636)),
            contentAlignment = Alignment.Center
        ) {
            val img = preview
            if (img != null) {
                Image(
                    bitmap = img,
                    contentDescription = entry.summary,
                    contentScale = ContentScale.Crop,
                    modifier = Modifier.fillMaxSize()
                )
            } else {
                Text(
                    text = if (failed) (if (entry.isImage) "Imagem" else "Vídeo") else "…",
                    color = Color(0xFFB0B0B0),
                    fontSize = 11.sp
                )
            }
        }
        Spacer(Modifier.width(10.dp))
        Column(Modifier.weight(1f)) {
            Text(
                text = entry.summary,
                color = Color(0xFFFFBA5C),
                fontSize = 12.sp,
                fontWeight = FontWeight.Medium,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis
            )
            Spacer(Modifier.height(2.dp))
            Text(
                text = entry.title,
                color = Color.White,
                fontSize = 13.sp,
                maxLines = 2,
                overflow = TextOverflow.Ellipsis
            )
        }
    }
}

private fun loadPreviewBitmap(url: String): ImageBitmap? {
    return try {
        val connection = URL(url).openConnection() as HttpURLConnection
        try {
            connection.connectTimeout = 8000
            connection.readTimeout = 10000
            connection.instanceFollowRedirects = true
            connection.setRequestProperty(
                "User-Agent",
                "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36"
            )
            if (connection.responseCode !in 200..299) return null
            val bytes = connection.inputStream.use { it.readBytes() }
            if (bytes.isEmpty()) return null
            val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
            val maxDim = maxOf(bounds.outWidth, bounds.outHeight).coerceAtLeast(1)
            val sample = (maxDim / 320).coerceAtLeast(1)
            val opts = BitmapFactory.Options().apply { inSampleSize = sample }
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size, opts)?.asImageBitmap()
        } finally {
            connection.disconnect()
        }
    } catch (_: Exception) {
        null
    }
}

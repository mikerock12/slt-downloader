package br.com.smellsliketech.downloader

import android.annotation.SuppressLint
import android.webkit.CookieManager
import android.webkit.WebChromeClient
import android.webkit.WebView
import android.webkit.WebViewClient
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties

private data class SocialLoginTarget(val name: String, val url: String)

private val socialLoginTargets = listOf(
    SocialLoginTarget("Instagram", "https://www.instagram.com/accounts/login/"),
    SocialLoginTarget("Facebook", "https://m.facebook.com/login/"),
    SocialLoginTarget("X (Twitter)", "https://x.com/i/flow/login"),
    SocialLoginTarget("TikTok", "https://www.tiktok.com/login"),
    SocialLoginTarget("Threads", "https://www.threads.net/login"),
    SocialLoginTarget("YouTube / Google", "https://accounts.google.com/ServiceLogin?service=youtube")
)

@Composable
fun AccountsDialog(
    sessionSummary: String,
    hasSession: Boolean,
    onImportCookies: () -> Unit,
    onSessionUpdated: (String) -> Unit,
    onClearSessions: () -> Unit,
    onDismiss: () -> Unit
) {
    val context = LocalContext.current
    var activeLogin by remember { mutableStateOf<SocialLoginTarget?>(null) }
    var feedback by remember { mutableStateOf("") }

    activeLogin?.let { target ->
        WebLoginDialog(
            target = target,
            onSave = { visitedUrls ->
                try {
                    val count = CookieStore.saveFromWebViewCookieManager(context, visitedUrls)
                    feedback = "Sessão de ${target.name} salva ($count cookies locais)."
                    onSessionUpdated(feedback)
                    activeLogin = null
                } catch (e: Exception) {
                    feedback = e.message ?: "Não foi possível salvar os cookies desta sessão."
                }
            },
            onDismiss = { activeLogin = null }
        )
    }

    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text("Contas e Sessão") },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState())) {
                Text(
                    sessionSummary,
                    color = if (hasSession) Color(0xFF7DDA8A) else Color(0xFFD2D2D2),
                    fontWeight = FontWeight.Medium,
                    fontSize = 14.sp
                )
                Spacer(Modifier.height(10.dp))
                Text(
                    "Para baixar posts privados, stories, destaques ou reels da sua própria conta, entre no site oficial abaixo e toque em Salvar sessão.",
                    color = Color(0xFFD2D2D2),
                    fontSize = 13.sp
                )
                Spacer(Modifier.height(12.dp))
                for (pair in socialLoginTargets.chunked(2)) {
                    Row(
                        Modifier.fillMaxWidth().padding(bottom = 8.dp),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        for (target in pair) {
                            OutlinedButton(
                                onClick = {
                                    feedback = ""
                                    activeLogin = target
                                },
                                modifier = Modifier.weight(1f),
                                shape = RoundedCornerShape(10.dp)
                            ) {
                                Text(target.name, maxLines = 1, fontSize = 12.sp)
                            }
                        }
                    }
                }
                Spacer(Modifier.height(6.dp))
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Button(
                        onClick = onImportCookies,
                        modifier = Modifier.weight(1f),
                        shape = RoundedCornerShape(10.dp),
                        colors = ButtonDefaults.buttonColors(
                            containerColor = Color(0xFF5CC8FF),
                            contentColor = Color.Black
                        )
                    ) {
                        Text("Importar cookies.txt", fontSize = 12.sp)
                    }
                    if (hasSession) {
                        OutlinedButton(
                            onClick = {
                                onClearSessions()
                                feedback = "Sessões locais removidas."
                            },
                            shape = RoundedCornerShape(10.dp)
                        ) {
                            Text("Limpar", fontSize = 12.sp)
                        }
                    }
                }
                if (feedback.isNotBlank()) {
                    Spacer(Modifier.height(10.dp))
                    Text(feedback, color = Color(0xFFFFBA5C), fontSize = 13.sp)
                }
                Spacer(Modifier.height(10.dp))
                Text(
                    "Você faz login direto no site oficial. O app nunca lê nem salva sua senha — guarda apenas os cookies de sessão localmente no aparelho.",
                    color = Color(0xFF9E9E9E),
                    fontSize = 11.sp
                )
            }
        },
        confirmButton = {
            TextButton(onClick = onDismiss) { Text("Fechar") }
        }
    )
}

@SuppressLint("SetJavaScriptEnabled")
@Composable
private fun WebLoginDialog(
    target: SocialLoginTarget,
    onSave: (List<String>) -> Unit,
    onDismiss: () -> Unit
) {
    val visited = remember { mutableStateListOf(target.url) }
    var currentUrl by remember { mutableStateOf(target.url) }

    Dialog(
        onDismissRequest = onDismiss,
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        Column(
            Modifier
                .fillMaxSize()
                .background(Color(0xFF121212))
                .statusBarsPadding()
                .navigationBarsPadding()
        ) {
            Row(
                Modifier
                    .fillMaxWidth()
                    .background(Color(0xFF1E1E1E))
                    .padding(horizontal = 12.dp, vertical = 8.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Column(Modifier.weight(1f)) {
                    Text(
                        "Entrar — ${target.name}",
                        color = Color.White,
                        fontWeight = FontWeight.SemiBold,
                        fontSize = 15.sp
                    )
                    Text(
                        "Faça login e toque em Salvar sessão",
                        color = Color(0xFFB8B8B8),
                        fontSize = 11.sp
                    )
                }
                Button(
                    onClick = { onSave(visited.toList() + currentUrl) },
                    shape = RoundedCornerShape(10.dp),
                    colors = ButtonDefaults.buttonColors(
                        containerColor = Color(0xFFFF7A1A),
                        contentColor = Color.Black
                    )
                ) {
                    Text("Salvar sessão", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                }
                TextButton(onClick = onDismiss) {
                    Text("Fechar", color = Color.LightGray, fontSize = 12.sp)
                }
            }
            AndroidView(
                modifier = Modifier.fillMaxSize(),
                factory = { ctx ->
                    WebView(ctx).apply {
                        val cm = CookieManager.getInstance()
                        cm.setAcceptCookie(true)
                        cm.setAcceptThirdPartyCookies(this, true)
                        settings.javaScriptEnabled = true
                        settings.domStorageEnabled = true
                        settings.databaseEnabled = true
                        settings.useWideViewPort = true
                        settings.loadWithOverviewMode = true
                        settings.userAgentString =
                            "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36"
                        webChromeClient = WebChromeClient()
                        webViewClient = object : WebViewClient() {
                            override fun onPageFinished(view: WebView?, url: String?) {
                                if (!url.isNullOrBlank()) {
                                    currentUrl = url
                                    if (!visited.contains(url)) visited += url
                                }
                                CookieManager.getInstance().flush()
                            }
                        }
                        loadUrl(target.url)
                    }
                }
            )
        }
    }
}

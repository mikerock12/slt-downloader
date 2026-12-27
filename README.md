# SLT Downloader

Versão 1.1.1 · Windows e Android · Smells Like Tech

## Baixar um arquivo ou uma lista

1. Cole o link ou escolha **Importar .txt**. Salve o TXT em UTF-8, com um link HTTP ou HTTPS por linha. Linhas em branco e comentários iniciados por # são ignorados. A ordem e as repetições são mantidas.
2. Escolha a qualidade. Em **•••**, ajuste o formato e os parâmetros. Para nivelar a lista, marque **Normalizar o áudio da lista** antes de baixar o áudio.
3. Escolha o botão de vídeo ou áudio. O app processa um link por vez e mostra a posição, a porcentagem e o tempo restante da etapa quando há dados suficientes. A conversão tem seu próprio progresso.
4. Se um link falhar, a fila continua. Selecione um item concluído para abrir ou compartilhar. Cancelar a fila preserva os arquivos já finalizados. No Android, mantenha o app aberto até o fim.

| Qualidade | Vídeo MP4 | Áudio MP3 estéreo |
| --- | --- | --- |
| Baixa | Até 360p | 96 kbps · 44,1 kHz |
| Média | Até 720p | 192 kbps · 44,1 kHz |
| Alta | Melhor resolução disponível | 320 kbps · 48 kHz |

Em **•••**, também há MKV, limites de 480p a 2160p, áudio M4A (AAC), outras taxas de bits, 44,1 ou 48 kHz e mono ou estéreo. O limite de vídeo considera o lado menor da imagem. A conversão não recupera detalhes ausentes na fonte. A normalização opcional usa o filtro loudnorm do FFmpeg com alvo de −16 LUFS por faixa e pico verdadeiro de −1,5 dBTP. O resultado pode variar com o material.

- Destino no Windows: `Downloads\SLT Downloader`
- No Android, o vídeo entra em `Movies/SLT Downloader` e o áudio em `Music/SLT Downloader`, para aparecer na galeria
- Depois do download, botões para abrir ou compartilhar o vídeo ou o áudio

## Redes

O motor é o [yt-dlp](https://github.com/yt-dlp/yt-dlp), com FFmpeg para juntar vídeo e áudio.

Com extrator nativo do yt-dlp: YouTube, Instagram, Facebook, X/Twitter, TikTok e centenas de outros sites.

Plugins incluídos:

- [yt-dlp-threads](https://github.com/tribixbite/yt-dlp-threads) para Threads
- extrator próprio `slt-kwai` para páginas públicas do Kwai/Kuaishou

No Windows, o app baixa o Deno para o YouTube liberar as faixas de qualidade máxima.

Use somente com conteúdo que você tem direito de baixar. Posts privados, lives e páginas sem vídeo público podem falhar.

## Downloads

Ao abrir, o app atualiza o yt-dlp em segundo plano, mostra a porcentagem e o tempo estimado, e libera o uso com um ✓ quando a atualização termina.

Os arquivos oficiais ficam na [release v1.1.1](https://github.com/mikerock12/slt-downloader/releases/tag/v1.1.1):

- `SLT-Downloader-Windows-1.1.1.exe`
- `SLT-Downloader-Android-1.1.1.apk`
- `SHA256SUMS.txt`

O executável Windows não tem assinatura digital comercial. O APK é instalado fora da Play Store.

## Compilar

Windows, com .NET 10:

```powershell
dotnet test windows/SLTDownloader.Tests/SLTDownloader.Tests.csproj -c Release
dotnet publish windows/SLTDownloader/SLTDownloader.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist/windows
```

Android, com JDK 17 e SDK 35/36:

```powershell
cd android
.\gradlew.bat testReleaseUnitTest assembleRelease
```

## Licença

GPL-3.0. O yt-dlp é Unlicense. O plugin de Threads é Unlicense. O youtubedl-android é GPL-3.0.

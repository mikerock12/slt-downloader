# SLT Downloader

Cole o link e baixe o vídeo na qualidade máxima ou o áudio na qualidade máxima. Só essas duas opções.

Versão 1.0.2 · Windows e Android · Smells Like Tech

## O que faz

- Uma caixa para colar o link
- **Baixar vídeo (máxima):** melhor imagem + melhor áudio disponíveis
- **Baixar áudio (máxima):** melhor faixa de áudio, sem recodificar para qualidade baixa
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

Os arquivos oficiais ficam na [release v1.0.2](https://github.com/mikerock12/slt-downloader/releases/tag/v1.0.2):

- `SLT-Downloader-Windows-1.0.2.exe`
- `SLT-Downloader-Android-1.0.2.apk`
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

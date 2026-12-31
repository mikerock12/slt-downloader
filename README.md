# SLT Downloader

Versão 1.7.0 · Windows e Android · Smells Like Tech

## Títulos, pastas e atualização

O nome do arquivo vem do título fornecido pelo site ao yt-dlp. O app mantém espaços, acentos, emojis e pontuação compatível. Caracteres proibidos pelo sistema recebem equivalentes visuais. Títulos muito longos são encurtados no limite do armazenamento. Arquivos repetidos ganham um número para proteger a cópia anterior. Um site pode fornecer metadados diferentes do texto da página.

Use **Escolher pasta** para definir o destino dos próximos vídeos e áudios, inclusive os da fila. A escolha é salva no dispositivo. Para restaurar o destino original, use **Padrão** no Windows ou **Usar padrão** no Android. No Android, o provedor da pasta pode ajustar nomes e a indexação na galeria depende da pasta. Se perder acesso, selecione novamente a pasta.

Em **Sobre**, toque em **Verificar atualizações** para consultar a última versão estável do aplicativo no portal. A instalação é manual. Todos os plugins (yt-dlp, gallery-dl, FFmpeg, Deno no Windows e plugins extratores no Windows e Android) são verificados e atualizados automaticamente ao abrir o app.

Em **Contas**, conecte a sessão da sua própria conta para fazer backup de posts privados, stories, destaques ou reels que exigem login (Instagram, Facebook, X, TikTok, Threads, YouTube). No Android, é possível entrar direto no site oficial pela tela integrada (WebView) ou importar um `cookies.txt`; no Windows, é possível ler a sessão do navegador (Firefox, Edge, Chrome, Brave, Opera, Vivaldi) ou importar `cookies.txt`. Nenhuma senha é lida ou salva — os cookies permanecem apenas no dispositivo.

## Baixar um arquivo ou uma lista

1. Cole o link ou escolha **Importar .txt**. Salve o TXT em UTF-8, com um link HTTP ou HTTPS por linha. Linhas em branco e comentários iniciados por # são ignorados. A ordem e as repetições são mantidas.
2. Escolha a qualidade. Em **•••**, ajuste o formato e os parâmetros. Para nivelar a lista, marque **Normalizar o áudio da lista** antes de baixar o áudio.
3. Escolha o botão de vídeo, áudio ou imagem. Links curtos, `share.google` e `/share/<código>` (Instagram, Facebook, TikTok, X, Kwai, Threads, Google) são convertidos automaticamente para o link de destino antes da análise, evitando erros `HTTP 429` da busca do Google. Em falhas transitórias (`429`, `503`, timeout), o app aplica backoff e nova tentativa automática. Se o link for um carrossel, galeria ou story com vários vídeos ou imagens, o app exibe uma prévia com miniaturas para escolher quais baixar. O app processa um link por vez e mostra a posição, a porcentagem e o tempo restante da etapa quando há dados suficientes. A conversão tem seu próprio progresso.
4. Se um link falhar, a fila continua. Selecione um item concluído para abrir ou compartilhar. Cancelar a fila preserva os arquivos já finalizados. No Android, mantenha o app aberto até o fim.

| Qualidade | Vídeo MP4 | Áudio MP3 estéreo | Imagem JPG |
| --- | --- | --- | --- |
| Baixa | Até 360p | 96 kbps · 44,1 kHz | Até 720p · 75% |
| Média | Até 720p | 192 kbps · 44,1 kHz | Até 1080p · 85% |
| Alta | Melhor resolução disponível | 320 kbps · 48 kHz | Original · 92% |

Em **•••**, também há MKV, limites de 480p a 2160p, áudio M4A (AAC), outras taxas de bits, 44,1 ou 48 kHz, mono ou estéreo e imagens em JPG, PNG ou WEBP com resolução até 2160p ou original e qualidade de 75% a 100%. O limite de vídeo considera o lado menor da imagem. A conversão não recupera detalhes ausentes na fonte. A normalização opcional usa o filtro loudnorm do FFmpeg com alvo de −16 LUFS por faixa e pico verdadeiro de −1,5 dBTP. O resultado pode variar com o material.

- Destino padrão no Windows: `Downloads\SLT Downloader`
- Por padrão no Android, o vídeo entra em `Movies/SLT Downloader`, o áudio em `Music/SLT Downloader` e a imagem em `Pictures/SLT Downloader`, para aparecer na galeria
- Depois do download, botões para abrir ou compartilhar o vídeo ou o áudio

## Redes

O motor combina o [yt-dlp](https://github.com/yt-dlp/yt-dlp) e o [gallery-dl](https://github.com/mikf/gallery-dl) (ambos com atualização automática na abertura), com FFmpeg para juntar e converter vídeo, áudio e imagem.

Com extratores nativos do yt-dlp e gallery-dl: YouTube, YouTube Music, Instagram (posts, reels, carrosséis, stories e destaques), Facebook (fotos, posts, stories e reels), X/Twitter, TikTok, Pinterest, Reddit, Bluesky, SoundCloud, Bandcamp, Mixcloud, Audiomack, Audius e centenas de outros sites.

Plugins incluídos (com atualização automática na abertura):

- [gallery-dl](https://github.com/mikf/gallery-dl) (`gdl-org/builds` no Windows e pacote pure-Python PyPI no Android) como extrator complementar para galerias, fotos, carrosséis, stories e posts privados autenticados
- [yt-dlp-threads](https://github.com/tribixbite/yt-dlp-threads) para Threads
- extrator próprio `slt-kwai` para páginas públicas do Kwai/Kuaishou
- extrator open-source `slt-audio-streaming` para links de **Spotify**, **Deezer**, **Apple Music**, **TIDAL**, **Amazon Music**, **Qobuz**, **Napster**, **Anghami**, **Songlink/Odesli** e links `share.google` (faixas individuais e expansão automática de álbuns/playlists do Spotify, Deezer e Apple Music na fila). Lê apenas metadados públicos e encontra a faixa pública correspondente via yt-dlp (YouTube/SoundCloud) para backups pessoais, sem quebra de DRM nem credenciais privadas.

No Windows, o app baixa e mantém atualizados o yt-dlp, o gallery-dl, o FFmpeg e o Deno (para o YouTube liberar as faixas de qualidade máxima).

Use somente com conteúdo que você tem direito de baixar para backups pessoais. Para posts privados ou stories da sua própria conta, conecte sua sessão em **Contas**.

## Downloads

Ao abrir, o app verifica e atualiza todos os plugins em segundo plano (yt-dlp, gallery-dl, FFmpeg, Deno no Windows e plugins extratores), mostra a porcentagem e o tempo estimado, e libera o uso com um ✓ quando termina.

Os arquivos oficiais ficam na [release v1.7.0](https://github.com/mikerock12/slt-downloader/releases/tag/v1.7.0):

- `SLT-Downloader-Windows-1.7.0.exe`
- `SLT-Downloader-Android-1.7.0.apk`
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

## Publicação

O workflow de release testa os dois apps e prepara um rascunho com o executável Windows. O APK do runner usa uma chave temporária e serve somente para validação. Na máquina com a chave de lançamento, use PowerShell 7.3 ou posterior e execute o comando abaixo no commit da tag. O script recompila o Android, confere o certificado e os hashes e publica o rascunho.

    ./scripts/finish-release.ps1 -Version 1.7.0

Use a mesma chave nas versões seguintes. O APK da 1.2.0 tem uma assinatura diferente dos APKs antigos do CI e pode exigir reinstalação.

## Licença

GPL-3.0. O yt-dlp é Unlicense. O gallery-dl é GPL-2.0. O plugin de Threads é Unlicense. O youtubedl-android é GPL-3.0.

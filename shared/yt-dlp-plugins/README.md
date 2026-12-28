# Plugins do SLT Downloader

- `yt-dlp-threads`: plugin público [tribixbite/yt-dlp-threads](https://github.com/tribixbite/yt-dlp-threads) (Unlicense) para Threads.
- `slt-kwai`: extrator próprio para páginas públicas do Kwai/Kuaishou, porque o yt-dlp não traz esse site.
- `slt-audio-streaming`: extratores open-source (GPL-3.0, inspirados em projetos da comunidade como [spotDL](https://github.com/spotDL/spotify-downloader)) para links de **Spotify**, **Deezer**, **Apple Music**, **TIDAL**, **Amazon Music**, **Qobuz**, **Napster**, **Anghami** e **Songlink/Odesli**, lendo apenas metadados públicos e encontrando a faixa pública correspondente via yt-dlp (YouTube/SoundCloud) para backups pessoais, sem quebra de DRM nem credenciais privadas.

Os dois apps carregam estes plugins com `--plugin-dirs` e os atualizam automaticamente na abertura.

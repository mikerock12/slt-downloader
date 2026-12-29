"""yt-dlp extractor plugins for public audio streaming metadata resolution.

Supports Spotify, Deezer, Apple Music, TIDAL, Amazon Music, Qobuz, Napster,
Anghami and Songlink/Odesli links for personal backups without bypassing DRM
or requiring private credentials: each extractor reads public metadata
(oEmbed, public catalog APIs or public HTML metadata) and resolves the best
matching public audio track via yt-dlp's YouTube search, preserving the clean
"Artist - Title" name.

Inspired by open-source community tools such as spotDL (MIT).
Licensed under GPL-3.0 as part of SLT Downloader.
"""

from __future__ import annotations

import base64
import gzip
import html
import json
import re
import unicodedata
import urllib.error
import urllib.request
from urllib.parse import parse_qs, quote, urljoin, urlparse

from yt_dlp.extractor.common import InfoExtractor
from yt_dlp.utils import ExtractorError, int_or_none

_BROWSER_HEADERS = {
    "User-Agent": (
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) "
        "AppleWebKit/537.36 (KHTML, like Gecko) "
        "Chrome/131.0.0.0 Safari/537.36"
    ),
    "Accept-Language": "pt-BR,pt;q=0.9,en-US;q=0.8,en;q=0.7",
}

_PENALTY_WORDS = (
    "cover",
    "karaoke",
    "instrumental",
    "remix",
    "slowed",
    "reverb",
    "nightcore",
    "sped up",
    "8d audio",
    "8d",
    "reaction",
    "tutorial",
    "guitar lesson",
    "piano lesson",
    "drum cover",
    "bass cover",
    "live",
    "ao vivo",
    "acustico",
    "acoustic",
    "parody",
    "parodia",
    "loop",
    "1 hour",
    "10 hours",
)


def _normalize(text: str) -> str:
    text = unicodedata.normalize("NFKD", text or "")
    text = "".join(ch for ch in text if not unicodedata.combining(ch))
    text = text.lower()
    text = re.sub(r"[^a-z0-9\s]+", " ", text)
    return re.sub(r"\s+", " ", text).strip()


def _tokens(text: str) -> set[str]:
    return {t for t in _normalize(text).split() if len(t) > 1}


def _clean_text(value: str | None) -> str:
    if not value:
        return ""
    text = html.unescape(str(value)).replace("\u00a0", " ")
    return re.sub(r"\s+", " ", text).strip()


def _format_display_title(title: str, artists: list[str]) -> str:
    clean_title = _clean_text(title)
    clean_artists = [_clean_text(a) for a in artists if _clean_text(a)]
    if not clean_artists:
        return clean_title
    artist_str = ", ".join(dict.fromkeys(clean_artists))
    norm_title = _normalize(clean_title)
    if clean_artists and _normalize(clean_artists[0]) in norm_title:
        return clean_title
    return f"{artist_str} - {clean_title}" if clean_title else artist_str


def _extract_meta(webpage: str, *names: str) -> str:
    for name in names:
        patterns = (
            rf'<meta[^>]+(?:property|name)=["\']{re.escape(name)}["\'][^>]+content=["\']([^"\']+)["\']',
            rf'<meta[^>]+content=["\']([^"\']+)["\'][^>]+(?:property|name)=["\']{re.escape(name)}["\']',
        )
        for pattern in patterns:
            match = re.search(pattern, webpage, re.IGNORECASE)
            if match:
                val = _clean_text(match.group(1))
                if val:
                    return val
    return ""


def _extract_json_ld(webpage: str) -> list[dict]:
    items: list[dict] = []
    for match in re.finditer(
        r'<script[^>]+type=["\']application/ld\+json["\'][^>]*>(.*?)</script>',
        webpage,
        re.IGNORECASE | re.DOTALL,
    ):
        raw = match.group(1).strip()
        if not raw:
            continue
        try:
            parsed = json.loads(raw)
        except Exception:
            continue
        if isinstance(parsed, dict):
            if isinstance(parsed.get("@graph"), list):
                items.extend(x for x in parsed["@graph"] if isinstance(x, dict))
            items.append(parsed)
        elif isinstance(parsed, list):
            items.extend(x for x in parsed if isinstance(x, dict))
    return items


def _parse_iso_duration(value: str | None) -> int | None:
    if not value or not isinstance(value, str):
        return None
    match = re.match(r"^PT(?:(\d+)H)?(?:(\d+)M)?(?:(\d+(?:\.\d+)?)S)?$", value.strip(), re.IGNORECASE)
    if not match:
        return None
    hours = int(match.group(1) or 0)
    minutes = int(match.group(2) or 0)
    seconds = int(float(match.group(3) or 0))
    total = hours * 3600 + minutes * 60 + seconds
    return total if total > 0 else None


def _parse_mmss_duration(text: str | None) -> int | None:
    if not text:
        return None
    match = re.search(r"\b(\d{1,2}):(\d{2})\b", text)
    if not match:
        return None
    return int(match.group(1)) * 60 + int(match.group(2))


def _score_candidate(
    entry: dict,
    title: str,
    artists: list[str],
    duration_sec: int | None,
    is_isrc_match: bool = False,
) -> float:
    cand_title = _clean_text(entry.get("title"))
    cand_channel = _clean_text(entry.get("channel") or entry.get("uploader"))
    cand_dur = int_or_none(entry.get("duration"))
    cand_norm = _normalize(f"{cand_title} {cand_channel}")
    cand_title_norm = _normalize(cand_title)

    score = 0.0
    if is_isrc_match:
        score += 35.0

    title_toks = _tokens(title)
    cand_toks = _tokens(f"{cand_title} {cand_channel}")
    if title_toks:
        overlap = len(title_toks & cand_toks) / len(title_toks)
        score += overlap * 45.0
        if _normalize(title) and _normalize(title) in cand_title_norm:
            score += 12.0

    artist_toks = set()
    for artist in artists:
        artist_toks |= _tokens(artist)
    if artist_toks:
        a_overlap = len(artist_toks & cand_toks) / len(artist_toks)
        score += a_overlap * 30.0

    # Prefer official audio / Topic channels
    if cand_channel.lower().endswith(" - topic"):
        score += 20.0
    elif "vevo" in cand_channel.lower() or "official" in cand_channel.lower():
        score += 8.0
    if "official audio" in cand_title_norm or "audio oficial" in cand_title_norm:
        score += 10.0

    # Duration proximity scoring
    if duration_sec and duration_sec > 0 and cand_dur and cand_dur > 0:
        diff = abs(cand_dur - duration_sec)
        if diff <= 3:
            score += 25.0
        elif diff <= 8:
            score += 18.0
        elif diff <= 18:
            score += 8.0
        elif diff <= 40:
            score -= 10.0
        else:
            score -= min(60.0, diff * 0.5)
    elif cand_dur and cand_dur > 900 and (not duration_sec or duration_sec < 600):
        # Penalize long compilations/mixes for regular tracks
        score -= 45.0

    orig_norm = _normalize(f"{title} {' '.join(artists)}")
    for bad in _PENALTY_WORDS:
        if bad in cand_title_norm and bad not in orig_norm:
            score -= 18.0

    return score


class _SltAudioStreamingBaseIE(InfoExtractor):
    def _search_candidates(self, prefix: str, query: str, count: int = 5) -> list[dict]:
        try:
            search_res = self._downloader.extract_info(
                f"{prefix}{count}:{query}",
                download=False,
                process=False,
            )
        except Exception:
            return []
        entries = (search_res or {}).get("entries")
        if not entries:
            return []
        collected: list[dict] = []
        for entry in entries:
            if not isinstance(entry, dict):
                continue
            vid = entry.get("id")
            url = entry.get("url") or entry.get("webpage_url")
            if not url and prefix == "ytsearch" and vid:
                url = f"https://www.youtube.com/watch?v={vid}"
            if url:
                entry = dict(entry)
                if not url.startswith("http") and prefix == "ytsearch":
                    url = f"https://www.youtube.com/watch?v={vid or url}"
                entry["_resolved_url"] = url
                collected.append(entry)
            if len(collected) >= count:
                break
        return collected

    def _try_extract_candidate(self, candidates: list[tuple[float, dict]], display_title: str,
                               clean_title: str, clean_artists: list[str], track_id: str | None) -> dict | None:
        for _, cand in candidates[:6]:
            cand_url = cand["_resolved_url"]
            try:
                info = self._downloader.extract_info(cand_url, download=False)
            except Exception:
                continue
            if not isinstance(info, dict):
                continue
            formats = info.get("formats") or []
            if not formats and not info.get("url"):
                continue
            # Ignore short SoundCloud Go+ 30s previews when we know the track is longer
            cand_dur = int_or_none(info.get("duration"))
            if "soundcloud.com" in cand_url and cand_dur and cand_dur <= 35:
                continue
            info["title"] = display_title
            if clean_artists:
                info.pop("artist", None)
                info["artists"] = list(clean_artists)
            if "creators" in info:
                info.pop("creator", None)
            info["track"] = clean_title
            if track_id:
                info.setdefault("alt_id", track_id)
            return info
        return None

    def _resolve_track(
        self,
        title: str,
        artists: list[str],
        *,
        duration_sec: int | None = None,
        isrc: str | None = None,
        track_id: str | None = None,
        source_label: str = "streaming",
    ) -> dict:
        prev_retcode = getattr(self._downloader, "_download_retcode", 0)
        clean_title = _clean_text(title)
        clean_artists = [_clean_text(a) for a in artists if _clean_text(a)]
        if not clean_title:
            raise ExtractorError(
                f"Não foi possível ler o título público da faixa no {source_label}.",
                expected=True,
            )

        display_title = _format_display_title(clean_title, clean_artists)
        primary_artist = clean_artists[0] if clean_artists else ""
        base_query = f"{primary_artist} - {clean_title}" if primary_artist else clean_title

        scored: list[tuple[float, dict]] = []
        seen_urls: set[str] = set()

        def evaluate(candidates: list[dict], is_isrc: bool = False) -> None:
            for cand in candidates:
                c_url = cand["_resolved_url"]
                if c_url in seen_urls:
                    continue
                seen_urls.add(c_url)
                sc = _score_candidate(cand, clean_title, clean_artists, duration_sec, is_isrc_match=is_isrc)
                scored.append((sc, cand))

        if isrc:
            self.to_screen(f"Buscando faixa por ISRC ({isrc}) para {display_title}")
            evaluate(self._search_candidates("ytsearch", f'"{isrc}"', count=3), is_isrc=True)

        self.to_screen(f"Buscando áudio correspondente para {display_title}")
        evaluate(self._search_candidates("ytsearch", f"{base_query} official audio", count=5))
        if not scored or len(scored) < 3:
            evaluate(self._search_candidates("ytsearch", base_query, count=5))

        scored.sort(key=lambda item: item[0], reverse=True)
        info = self._try_extract_candidate(scored, display_title, clean_title, clean_artists, track_id)
        if info is not None:
            if hasattr(self._downloader, "_download_retcode"):
                self._downloader._download_retcode = prev_retcode
            return info

        # Fallback to SoundCloud public search when YouTube candidates require login or are unavailable
        self.to_screen(f"Tentando fonte alternativa pública para {display_title}")
        sc_scored: list[tuple[float, dict]] = []
        for cand in self._search_candidates("scsearch", base_query, count=5):
            c_url = cand["_resolved_url"]
            if c_url in seen_urls:
                continue
            seen_urls.add(c_url)
            sc = _score_candidate(cand, clean_title, clean_artists, duration_sec)
            sc_scored.append((sc, cand))
        sc_scored.sort(key=lambda item: item[0], reverse=True)
        info = self._try_extract_candidate(sc_scored, display_title, clean_title, clean_artists, track_id)
        if info is not None:
            if hasattr(self._downloader, "_download_retcode"):
                self._downloader._download_retcode = prev_retcode
            return info

        raise ExtractorError(
            f"Não foi possível obter os formatos de áudio públicos para {display_title}.",
            expected=True,
        )


class SltSpotifyIE(_SltAudioStreamingBaseIE):
    IE_NAME = "slt:spotify"
    _VALID_URL = r"""(?x)
        https?://
        (?:
            open\.spotify\.com/(?:intl-[a-zA-Z-]+/)?(?:embed/)?(?P<kind>track|episode)/(?P<id>[A-Za-z0-9]+)
            |
            (?:spotify\.link|spoti\.fi)/(?P<short_id>[A-Za-z0-9_-]+)
        )
    """

    def _real_extract(self, url):
        mobj = self._match_valid_url(url)
        if mobj.group("short_id"):
            _, urlh = self._download_webpage_handle(
                url,
                mobj.group("short_id"),
                note="Seguindo link curto do Spotify",
                headers=_BROWSER_HEADERS,
            )
            final_url = urlh.url if urlh else url
            if final_url != url:
                return self.url_result(final_url)
            raise ExtractorError("Não foi possível resolver o link curto do Spotify.", expected=True)

        kind = mobj.group("kind")
        track_id = mobj.group("id")

        title = ""
        artists: list[str] = []
        duration_sec: int | None = None

        embed_url = f"https://open.spotify.com/embed/{kind}/{track_id}"
        embed_html = self._download_webpage(
            embed_url,
            track_id,
            note="Lendo metadados públicos do Spotify",
            headers=_BROWSER_HEADERS,
            fatal=False,
        ) or ""

        next_match = re.search(
            r'<script[^>]+id=["\']__NEXT_DATA__["\'][^>]*>(.*?)</script>',
            embed_html,
            re.DOTALL,
        )
        if next_match:
            try:
                data = json.loads(next_match.group(1))
                entity = data["props"]["pageProps"]["state"]["data"]["entity"]
                title = _clean_text(entity.get("name") or entity.get("title"))
                for art in entity.get("artists") or []:
                    if isinstance(art, dict) and art.get("name"):
                        artists.append(_clean_text(art["name"]))
                if not artists and entity.get("subtitle"):
                    artists.append(_clean_text(entity["subtitle"]))
                dur_ms = int_or_none(entity.get("duration"))
                if dur_ms and dur_ms > 0:
                    duration_sec = max(1, round(dur_ms / 1000))
            except Exception:
                pass

        if not title:
            oembed_url = f"https://open.spotify.com/oembed?url={quote(f'https://open.spotify.com/{kind}/{track_id}', safe='')}"
            oembed = self._download_json(oembed_url, track_id, note="Consultando oEmbed do Spotify", fatal=False)
            if isinstance(oembed, dict):
                title = _clean_text(oembed.get("title"))

        if not title or not artists:
            webpage = self._download_webpage(
                f"https://open.spotify.com/{kind}/{track_id}",
                track_id,
                note="Lendo página pública do Spotify",
                headers=_BROWSER_HEADERS,
                fatal=False,
            ) or ""
            og_title = _extract_meta(webpage, "og:title")
            og_desc = _extract_meta(webpage, "og:description", "description")
            if not title and og_title:
                title = og_title
            if not artists and og_desc:
                # Formats like "Rick Astley · Song · 1987" or "Listen to X on Spotify. Artist · Song · 2020"
                parts = [p.strip() for p in re.split(r"[·•|]", og_desc) if p.strip()]
                if parts:
                    candidate = re.sub(r"^Listen to .*? on Spotify\.?\s*", "", parts[0], flags=re.IGNORECASE).strip()
                    if candidate and candidate.lower() not in ("song", "musica", "música", "single", "episode"):
                        artists.append(candidate)

        return self._resolve_track(
            title,
            artists,
            duration_sec=duration_sec,
            track_id=track_id,
            source_label="Spotify",
        )


class SltSpotifyCollectionIE(InfoExtractor):
    IE_NAME = "slt:spotify:collection"
    _VALID_URL = r"""(?x)
        https?://open\.spotify\.com/(?:intl-[a-zA-Z-]+/)?(?:embed/)?(?P<kind>album|playlist)/(?P<id>[A-Za-z0-9]+)
    """

    def _real_extract(self, url):
        mobj = self._match_valid_url(url)
        kind = mobj.group("kind")
        col_id = mobj.group("id")

        embed_html = self._download_webpage(
            f"https://open.spotify.com/embed/{kind}/{col_id}",
            col_id,
            note=f"Lendo faixas do {kind} no Spotify",
            headers=_BROWSER_HEADERS,
        )
        next_match = re.search(
            r'<script[^>]+id=["\']__NEXT_DATA__["\'][^>]*>(.*?)</script>',
            embed_html,
            re.DOTALL,
        )
        if not next_match:
            raise ExtractorError("Não foi possível ler as faixas públicas do Spotify.", expected=True)

        data = json.loads(next_match.group(1))
        entity = data["props"]["pageProps"]["state"]["data"]["entity"]
        col_title = _clean_text(entity.get("name") or entity.get("title") or col_id)
        entries = []
        for item in entity.get("trackList") or []:
            if not isinstance(item, dict):
                continue
            uri = item.get("uri") or ""
            uid = item.get("uid") or ""
            track_id = uri.rsplit(":", 1)[-1] if uri.startswith("spotify:track:") else ""
            if not track_id:
                continue
            track_title = _clean_text(item.get("title"))
            subtitle = _clean_text(item.get("subtitle"))
            label = f"{subtitle} - {track_title}" if subtitle and track_title else (track_title or track_id)
            entries.append(
                self.url_result(
                    f"https://open.spotify.com/track/{track_id}",
                    ie=SltSpotifyIE.ie_key(),
                    video_id=track_id,
                    video_title=label,
                )
            )

        if not entries:
            raise ExtractorError("Nenhuma faixa pública encontrada nesta coleção do Spotify.", expected=True)
        return self.playlist_result(entries, col_id, col_title)


class SltDeezerIE(_SltAudioStreamingBaseIE):
    IE_NAME = "slt:deezer"
    _VALID_URL = r"""(?x)
        https?://
        (?:
            (?:www\.)?deezer\.com/(?:[a-zA-Z]{2}(?:-[a-zA-Z]{2})?/)?track/(?P<id>\d+)
            |
            (?:deezer\.page\.link|link\.deezer\.com|dzr\.page\.link)/(?P<short_id>[^\s/?#]+(?:/[^\s?#]+)?)
        )
    """

    def _real_extract(self, url):
        mobj = self._match_valid_url(url)
        if mobj.group("short_id"):
            _, urlh = self._download_webpage_handle(
                url,
                mobj.group("short_id"),
                note="Seguindo link curto do Deezer",
                headers=_BROWSER_HEADERS,
            )
            final_url = urlh.url if urlh else url
            if final_url != url:
                return self.url_result(final_url)
            raise ExtractorError("Não foi possível resolver o link curto do Deezer.", expected=True)

        track_id = mobj.group("id")
        data = self._download_json(
            f"https://api.deezer.com/track/{track_id}",
            track_id,
            note="Consultando metadados públicos do Deezer",
            headers=_BROWSER_HEADERS,
        )
        if not isinstance(data, dict) or data.get("error"):
            raise ExtractorError("Faixa do Deezer não encontrada ou indisponível.", expected=True)

        title = _clean_text(data.get("title") or data.get("title_short"))
        artists: list[str] = []
        if isinstance(data.get("artist"), dict) and data["artist"].get("name"):
            artists.append(_clean_text(data["artist"]["name"]))
        for contrib in data.get("contributors") or []:
            if isinstance(contrib, dict) and contrib.get("name"):
                name = _clean_text(contrib["name"])
                if name and name not in artists:
                    artists.append(name)

        duration_sec = int_or_none(data.get("duration"))
        isrc = _clean_text(data.get("isrc")) or None

        return self._resolve_track(
            title,
            artists,
            duration_sec=duration_sec,
            isrc=isrc,
            track_id=track_id,
            source_label="Deezer",
        )


class SltDeezerCollectionIE(InfoExtractor):
    IE_NAME = "slt:deezer:collection"
    _VALID_URL = r"""(?x)
        https?://(?:www\.)?deezer\.com/(?:[a-zA-Z]{2}(?:-[a-zA-Z]{2})?/)?(?P<kind>album|playlist)/(?P<id>\d+)
    """

    def _real_extract(self, url):
        mobj = self._match_valid_url(url)
        kind = mobj.group("kind")
        col_id = mobj.group("id")

        data = self._download_json(
            f"https://api.deezer.com/{kind}/{col_id}",
            col_id,
            note=f"Consultando faixas do {kind} no Deezer",
            headers=_BROWSER_HEADERS,
        )
        if not isinstance(data, dict) or data.get("error"):
            raise ExtractorError("Coleção do Deezer não encontrada ou privada.", expected=True)

        col_title = _clean_text(data.get("title") or col_id)
        raw_tracks = (data.get("tracks") or {}).get("data") or []
        entries = []
        for item in raw_tracks:
            if not isinstance(item, dict) or not item.get("id"):
                continue
            tid = str(item["id"])
            t_title = _clean_text(item.get("title"))
            t_artist = _clean_text((item.get("artist") or {}).get("name"))
            label = f"{t_artist} - {t_title}" if t_artist and t_title else (t_title or tid)
            entries.append(
                self.url_result(
                    f"https://www.deezer.com/track/{tid}",
                    ie=SltDeezerIE.ie_key(),
                    video_id=tid,
                    video_title=label,
                )
            )

        if not entries:
            raise ExtractorError("Nenhuma faixa encontrada nesta coleção do Deezer.", expected=True)
        return self.playlist_result(entries, col_id, col_title)


class SltAppleMusicIE(_SltAudioStreamingBaseIE):
    IE_NAME = "slt:applemusic"
    _VALID_URL = r"""(?x)
        https?://music\.apple\.com/
        (?P<country>[a-zA-Z]{2})/
        (?:
            song/(?:[^/?#]+/)?(?P<song_id>\d+)
            |
            album/(?:[^/?#]+/)?(?P<album_id>\d+)(?:\?[^#]*\bi=(?P<track_param>\d+))
        )
    """

    def _real_extract(self, url):
        mobj = self._match_valid_url(url)
        country = (mobj.group("country") or "us").lower()
        track_id = mobj.group("song_id") or mobj.group("track_param")
        if not track_id:
            qs = parse_qs(urlparse(url).query)
            track_id = (qs.get("i") or [None])[0]
        if not track_id:
            raise ExtractorError("ID da música do Apple Music não encontrado.", expected=True)

        title = ""
        artists: list[str] = []
        duration_sec: int | None = None

        lookup = self._download_json(
            f"https://itunes.apple.com/lookup?id={track_id}&country={country}&entity=song",
            track_id,
            note="Consultando metadados públicos do Apple Music",
            headers=_BROWSER_HEADERS,
            fatal=False,
        )
        if isinstance(lookup, dict):
            for row in lookup.get("results") or []:
                if not isinstance(row, dict):
                    continue
                if row.get("wrapperType") == "track" or str(row.get("trackId")) == str(track_id):
                    title = _clean_text(row.get("trackName"))
                    if row.get("artistName"):
                        artists.append(_clean_text(row["artistName"]))
                    ms = int_or_none(row.get("trackTimeMillis"))
                    if ms and ms > 0:
                        duration_sec = max(1, round(ms / 1000))
                    if title:
                        break

        if not title:
            webpage = self._download_webpage(
                url,
                track_id,
                note="Lendo página pública do Apple Music",
                headers=_BROWSER_HEADERS,
                fatal=False,
            ) or ""
            og_title = _extract_meta(webpage, "og:title")
            og_desc = _extract_meta(webpage, "og:description", "description")
            if og_title:
                cleaned = re.sub(r"\s+on Apple Music$", "", og_title, flags=re.IGNORECASE)
                cleaned = re.sub(r"\s+no Apple Music$", "", cleaned, flags=re.IGNORECASE)
                match = re.match(r"^(.*?)\s+(?:by|de)\s+(.+)$", cleaned, re.IGNORECASE)
                if match:
                    title = _clean_text(match.group(1))
                    artists = [_clean_text(match.group(2))]
                else:
                    title = _clean_text(cleaned)
            if not duration_sec and og_desc:
                duration_sec = _parse_mmss_duration(og_desc)

        return self._resolve_track(
            title,
            artists,
            duration_sec=duration_sec,
            track_id=track_id,
            source_label="Apple Music",
        )


class SltAppleMusicCollectionIE(InfoExtractor):
    IE_NAME = "slt:applemusic:collection"
    _VALID_URL = r"""(?x)
        https?://music\.apple\.com/
        (?P<country>[a-zA-Z]{2})/
        album/(?:[^/?#]+/)?(?P<album_id>\d+)(?=[/?#]|$)(?!\?[^#]*\bi=\d+)
    """

    def _real_extract(self, url):
        mobj = self._match_valid_url(url)
        country = (mobj.group("country") or "us").lower()
        album_id = mobj.group("album_id")

        lookup = self._download_json(
            f"https://itunes.apple.com/lookup?id={album_id}&country={country}&entity=song",
            album_id,
            note="Consultando faixas do álbum no Apple Music",
            headers=_BROWSER_HEADERS,
        )
        results = (lookup or {}).get("results") or []
        col_title = album_id
        entries = []
        for row in results:
            if not isinstance(row, dict):
                continue
            if row.get("wrapperType") == "collection" and row.get("collectionName"):
                col_title = _clean_text(row["collectionName"])
            elif row.get("wrapperType") == "track" and row.get("trackId"):
                tid = str(row["trackId"])
                t_title = _clean_text(row.get("trackName"))
                t_artist = _clean_text(row.get("artistName"))
                label = f"{t_artist} - {t_title}" if t_artist and t_title else (t_title or tid)
                entries.append(
                    self.url_result(
                        f"https://music.apple.com/{country}/song/{tid}",
                        ie=SltAppleMusicIE.ie_key(),
                        video_id=tid,
                        video_title=label,
                    )
                )

        if not entries:
            raise ExtractorError("Nenhuma faixa encontrada neste álbum do Apple Music.", expected=True)
        return self.playlist_result(entries, album_id, col_title)


class SltTidalIE(_SltAudioStreamingBaseIE):
    IE_NAME = "slt:tidal"
    _VALID_URL = r"""(?x)
        https?://(?:(?:listen|www)\.)?tidal\.com/(?:browse/)?track/(?P<id>\d+)
    """

    def _real_extract(self, url):
        track_id = self._match_id(url)
        canonical = f"https://tidal.com/browse/track/{track_id}"
        webpage = self._download_webpage(
            canonical,
            track_id,
            note="Lendo metadados públicos do TIDAL",
            headers=_BROWSER_HEADERS,
            fatal=False,
        ) or ""

        title = ""
        artists: list[str] = []
        duration_sec: int | None = None

        for ld in _extract_json_ld(webpage):
            if ld.get("@type") in ("MusicRecording", "Song", "AudioObject"):
                title = title or _clean_text(ld.get("name"))
                by_artist = ld.get("byArtist")
                if isinstance(by_artist, dict) and by_artist.get("name"):
                    artists.append(_clean_text(by_artist["name"]))
                elif isinstance(by_artist, list):
                    for a in by_artist:
                        if isinstance(a, dict) and a.get("name"):
                            artists.append(_clean_text(a["name"]))
                duration_sec = duration_sec or _parse_iso_duration(ld.get("duration"))

        if not title:
            raw_title = _extract_meta(webpage, "og:title", "twitter:title")
            if not raw_title:
                t_match = re.search(r"<title>(.*?)</title>", webpage, re.IGNORECASE | re.DOTALL)
                raw_title = _clean_text(t_match.group(1)) if t_match else ""
            raw_title = re.sub(r"\s+on TIDAL$", "", raw_title, flags=re.IGNORECASE)
            raw_title = re.sub(r"\s*\|\s*TIDAL$", "", raw_title, flags=re.IGNORECASE)
            match = re.match(r"^(.*?)\s+by\s+(.+)$", raw_title, re.IGNORECASE)
            if match:
                title = _clean_text(match.group(1))
                artists = artists or [_clean_text(match.group(2))]
            elif " - " in raw_title:
                left, right = raw_title.split(" - ", 1)
                artists = artists or [_clean_text(left)]
                title = _clean_text(right)
            else:
                title = _clean_text(raw_title)

        return self._resolve_track(
            title,
            artists,
            duration_sec=duration_sec,
            track_id=track_id,
            source_label="TIDAL",
        )


class SltAmazonMusicIE(_SltAudioStreamingBaseIE):
    IE_NAME = "slt:amazonmusic"
    _VALID_URL = r"""(?x)
        https?://music\.amazon\.[a-z.]+/(?:tracks|albums)/(?P<id>[A-Za-z0-9]+)
    """

    def _real_extract(self, url):
        track_id = self._match_id(url)
        webpage = self._download_webpage(
            url,
            track_id,
            note="Lendo metadados públicos do Amazon Music",
            headers=_BROWSER_HEADERS,
        )

        title = ""
        artists: list[str] = []
        duration_sec: int | None = None

        for ld in _extract_json_ld(webpage):
            if ld.get("@type") in ("MusicRecording", "MusicAlbum", "Song"):
                title = title or _clean_text(ld.get("name"))
                by_artist = ld.get("byArtist")
                if isinstance(by_artist, dict) and by_artist.get("name"):
                    artists.append(_clean_text(by_artist["name"]))
                duration_sec = duration_sec or _parse_iso_duration(ld.get("duration"))

        if not title:
            raw = _extract_meta(webpage, "og:title", "twitter:title")
            if not raw:
                t_match = re.search(r"<title>(.*?)</title>", webpage, re.IGNORECASE | re.DOTALL)
                raw = _clean_text(t_match.group(1)) if t_match else ""
            raw = re.sub(r"\s+(?:on|no)\s+Amazon Music.*$", "", raw, flags=re.IGNORECASE)
            match = re.match(r"^(.*?)\s+(?:by|de|por)\s+(.+)$", raw, re.IGNORECASE)
            if match:
                title = _clean_text(match.group(1))
                artists = artists or [_clean_text(match.group(2))]
            else:
                title = _clean_text(raw)

        return self._resolve_track(
            title,
            artists,
            duration_sec=duration_sec,
            track_id=track_id,
            source_label="Amazon Music",
        )


class SltQobuzIE(_SltAudioStreamingBaseIE):
    IE_NAME = "slt:qobuz"
    _VALID_URL = r"""(?x)
        https?://(?:open|play|www)\.qobuz\.com/(?:[a-zA-Z-]+/)?track/(?P<id>[A-Za-z0-9_-]+)
    """

    def _real_extract(self, url):
        track_id = self._match_id(url)
        webpage = self._download_webpage(
            url,
            track_id,
            note="Lendo metadados públicos do Qobuz",
            headers=_BROWSER_HEADERS,
        )

        title = ""
        artists: list[str] = []
        duration_sec: int | None = None

        for ld in _extract_json_ld(webpage):
            if ld.get("@type") in ("MusicRecording", "Song"):
                title = title or _clean_text(ld.get("name"))
                by_artist = ld.get("byArtist")
                if isinstance(by_artist, dict) and by_artist.get("name"):
                    artists.append(_clean_text(by_artist["name"]))
                duration_sec = duration_sec or _parse_iso_duration(ld.get("duration"))

        if not title:
            raw = _extract_meta(webpage, "og:title", "twitter:title")
            if not raw:
                t_match = re.search(r"<title>(.*?)</title>", webpage, re.IGNORECASE | re.DOTALL)
                raw = _clean_text(t_match.group(1)) if t_match else ""
            raw = re.sub(r"\s*\|\s*Qobuz.*$", "", raw, flags=re.IGNORECASE)
            raw = re.sub(r"^Open Qobuz$", "", raw, flags=re.IGNORECASE)
            match = re.match(r"^(.*?),\s*(.+)$", raw)
            if match:
                title = _clean_text(match.group(1))
                artists = artists or [_clean_text(match.group(2))]
            elif " - " in raw:
                left, right = raw.split(" - ", 1)
                artists = artists or [_clean_text(left)]
                title = _clean_text(right)
            else:
                title = _clean_text(raw)

        return self._resolve_track(
            title,
            artists,
            duration_sec=duration_sec,
            track_id=track_id,
            source_label="Qobuz",
        )


class SltGenericMusicLinkIE(_SltAudioStreamingBaseIE):
    IE_NAME = "slt:musiclink"
    _VALID_URL = r"""(?x)
        https?://
        (?:
            (?:web|app)\.napster\.com/artist/[^/?#]+/album/[^/?#]+/track/(?P<napster_id>[^/?#]+)
            |
            play\.anghami\.com/song/(?P<anghami_id>\d+)
            |
            (?:song\.link|odesli\.co)/(?P<odesli_id>[^\s?#]+)
        )
    """

    def _real_extract(self, url):
        mobj = self._match_valid_url(url)
        item_id = mobj.group("napster_id") or mobj.group("anghami_id") or mobj.group("odesli_id") or "track"
        webpage = self._download_webpage(
            url,
            item_id,
            note="Lendo metadados públicos da faixa",
            headers=_BROWSER_HEADERS,
        )

        # If song.link/odesli page already embeds a direct YouTube/YouTube Music URL, use it directly
        yt_match = re.search(r"https?://(?:music\.)?youtube\.com/watch\?v=([A-Za-z0-9_-]{11})", webpage)
        og_title = _extract_meta(webpage, "og:title", "twitter:title")
        og_desc = _extract_meta(webpage, "og:description", "description")

        title = ""
        artists: list[str] = []
        cleaned = re.sub(r"\s*(?:\||—|-)\s*(?:Songlink/Odesli|Napster|Anghami).*$", "", og_title, flags=re.IGNORECASE)
        match = re.match(r"^(.*?)\s+by\s+(.+)$", cleaned, re.IGNORECASE)
        if match:
            title = _clean_text(match.group(1))
            artists = [_clean_text(match.group(2))]
        elif " - " in cleaned:
            left, right = cleaned.split(" - ", 1)
            artists = [_clean_text(left)]
            title = _clean_text(right)
        else:
            title = _clean_text(cleaned)

        if yt_match:
            info = self._downloader.extract_info(f"https://www.youtube.com/watch?v={yt_match.group(1)}", download=False)
            if isinstance(info, dict):
                if title:
                    info["title"] = _format_display_title(title, artists)
                return info

        if not title and og_desc:
            title = og_desc

        return self._resolve_track(
            title,
            artists,
            track_id=item_id,
            source_label="streaming de áudio",
        )


def _decode_protobuf_strings(buf: bytes, depth: int = 0) -> list[str]:
    if depth > 4 or not buf:
        return []
    strings: list[str] = []
    i = 0
    n = len(buf)
    while i < n:
        key = 0
        shift = 0
        while i < n:
            b = buf[i]
            i += 1
            key |= (b & 0x7F) << shift
            if not (b & 0x80):
                break
            shift += 7
            if shift > 35:
                return strings
        wt = key & 7
        if wt == 0:
            while i < n:
                b = buf[i]
                i += 1
                if not (b & 0x80):
                    break
        elif wt == 1:
            i += 8
        elif wt == 5:
            i += 4
        elif wt == 2:
            ln = 0
            shift = 0
            while i < n:
                b = buf[i]
                i += 1
                ln |= (b & 0x7F) << shift
                if not (b & 0x80):
                    break
                shift += 7
                if shift > 35:
                    return strings
            if ln < 0 or i + ln > n:
                break
            chunk = buf[i:i + ln]
            i += ln
            try:
                txt = chunk.decode("utf-8")
                if txt and all(ch >= " " or ch in "\n\r\t" for ch in txt):
                    strings.append(txt)
                else:
                    strings.extend(_decode_protobuf_strings(chunk, depth + 1))
            except UnicodeDecodeError:
                strings.extend(_decode_protobuf_strings(chunk, depth + 1))
        else:
            break
    return strings


def _extract_shmd_metadata(shmd_value: str) -> tuple[str, list[str], str | None]:
    if not shmd_value:
        return "", [], None
    try:
        padded = shmd_value + "=" * (-len(shmd_value) % 4)
        raw = gzip.decompress(base64.urlsafe_b64decode(padded))
    except Exception:
        return "", [], None

    texts = _decode_protobuf_strings(raw)
    title = ""
    artists: list[str] = []
    direct_url: str | None = None

    for text in texts:
        cleaned = _clean_text(text)
        if not cleaned:
            continue
        url_m = re.search(r"https?://[^\s\"'<>]+", cleaned)
        if url_m:
            cand_url = url_m.group(0)
            if "gstatic.com" not in cand_url and "google.com" not in cand_url and not direct_url:
                direct_url = cand_url
                continue
        if not title and "://" not in cleaned and len(cleaned) <= 180 and "\n" not in text:
            title = cleaned
            continue
        if "\n" in text:
            for line in text.splitlines():
                line_c = _clean_text(line)
                if not line_c:
                    continue
                if " · " in line_c:
                    parts = [p.strip() for p in line_c.split(" · ") if p.strip()]
                    if len(parts) >= 2:
                        if not title:
                            title = parts[0]
                        if parts[1] not in artists:
                            artists.append(parts[1])
                elif re.match(r"^(?:Vocals|Artist|Artista|By|Por)\s*:\s*(.+)$", line_c, re.IGNORECASE):
                    val = re.sub(r"^(?:Vocals|Artist|Artista|By|Por)\s*:\s*", "", line_c, flags=re.IGNORECASE).strip()
                    if val and val not in artists:
                        artists.append(val)
    return title, artists, direct_url


class _NoRedirectHandler(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


class SltGoogleShareIE(_SltAudioStreamingBaseIE):
    IE_NAME = "slt:googleshare"
    _VALID_URL = r"""(?x)
        https?://(?:www\.)?
        (?:
            share\.google/(?P<code1>[^\s/?#]+)
            |
            google\.[a-z.]+/share\.google\?[^\s#]*\bq=(?P<code2>[^&#\s]+)
            |
            google\.[a-z.]+/search\?[^\s#]*(?:shmd=|ibp=video|docid=)[^\s#]*
        )
    """

    def _follow_share_redirects(self, url: str) -> str:
        opener = urllib.request.build_opener(_NoRedirectHandler)
        current = url
        for _ in range(6):
            parsed = urlparse(current)
            if "google." in (parsed.hostname or "").lower() and parsed.path.lower().startswith("/search"):
                return current
            req = urllib.request.Request(
                current,
                headers={
                    "User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
                    "Accept-Language": "pt-BR,pt;q=0.9,en;q=0.8",
                },
            )
            try:
                with opener.open(req, timeout=12) as resp:
                    loc = resp.headers.get("Location")
                    if loc:
                        current = urljoin(current, loc)
                        continue
                    return current
            except urllib.error.HTTPError as err:
                if err.code in (301, 302, 303, 307, 308):
                    loc = err.headers.get("Location")
                    if loc:
                        nxt = urljoin(current, loc)
                        if "/sorry/" in nxt.lower():
                            return current
                        current = nxt
                        continue
                return current
            except Exception:
                return current
        return current

    def _real_extract(self, url):
        self.to_screen("Resolvendo link share.google sem sobrecarregar a busca")
        resolved = self._follow_share_redirects(url)
        parsed = urlparse(resolved)
        host = (parsed.hostname or "").lower()

        # If share.google redirected directly to an external media site (YouTube, Instagram, etc.), delegate directly
        if "google." not in host and host != "share.google":
            return self.url_result(resolved)

        qs = parse_qs(parsed.query)
        # Google redirect wrapper: google.com/url?q=<target>
        if parsed.path.lower() == "/url":
            target = (qs.get("q") or qs.get("url") or [None])[0]
            if target and target.startswith("http"):
                return self.url_result(target)

        shmd = (qs.get("shmd") or [""])[0]
        query_q = _clean_text((qs.get("q") or [""])[0])
        title, artists, direct_url = _extract_shmd_metadata(shmd)

        if direct_url:
            return self.url_result(direct_url)

        if not title and query_q:
            title = query_q
        if not title:
            raise ExtractorError(
                "Não foi possível extrair o vídeo de destino deste link share.google. Abra o link no navegador e copie a URL direta.",
                expected=True,
            )

        return self._resolve_track(
            title,
            artists,
            track_id=(qs.get("docid") or ["googleshare"])[0],
            source_label="share.google",
        )

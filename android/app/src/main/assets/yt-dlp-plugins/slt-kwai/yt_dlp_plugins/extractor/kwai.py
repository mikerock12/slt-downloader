"""yt-dlp extractor plugin for Kwai / Kuaishou public video pages.

yt-dlp has no dedicated Kwai extractor (requests #4502 and #14010). Public
video pages currently expose a schema.org VideoObject with a direct MP4
contentUrl, plus the same URL in the HTML. This plugin follows share links,
collects every MP4 it can find, ranks HD streams above the standard `_b_`
rendition, and lets yt-dlp pick the highest quality.
"""

from __future__ import annotations

import json
import re
from urllib.parse import urlparse

from yt_dlp.extractor.common import InfoExtractor
from yt_dlp.utils import ExtractorError, int_or_none, url_or_none


class KwaiIE(InfoExtractor):
    IE_NAME = "kwai"
    _VALID_URL = r"""(?x)
        https?://
        (?:
            (?:[\w-]+\.)?(?:kwai\.com|kw\.ai|kwai-video\.com|snackvideo\.com|kuaishou\.com)
        )/
        .+
    """
    _TESTS = [
        {
            "url": "https://www.kwai.com/@flamengo/video/5214192579518315822",
            "only_matching": True,
        },
        {
            "url": "https://www.kwai.com/video/5214192579518315822",
            "only_matching": True,
        },
        {
            "url": "https://k.kwai.com/p/example",
            "only_matching": True,
        },
        {
            "url": "https://s.kw.ai/p/example",
            "only_matching": True,
        },
    ]

    def _real_extract(self, url):
        webpage, urlh = self._download_webpage_handle(
            url,
            "kwai",
            note="Baixando página pública do Kwai",
            headers={
                "User-Agent": (
                    "Mozilla/5.0 (iPhone; CPU iPhone OS 16_0 like Mac OS X) "
                    "AppleWebKit/605.1.15 (KHTML, like Gecko) Version/16.0 "
                    "Mobile/15E148 Safari/604.1"
                ),
                "Accept-Language": "pt-BR,pt;q=0.9,en;q=0.8",
            },
        )
        final_url = getattr(urlh, "url", None) or url
        video_id = self._video_id(final_url, webpage)
        formats = self._formats(webpage, video_id)
        if not formats:
            raise ExtractorError(
                "Não achei o vídeo público nesta página do Kwai. Abra o vídeo e copie o link de novo.",
                expected=True,
            )

        meta = self._video_object(webpage, video_id)
        title = (
            meta.get("name")
            or self._og_search_title(webpage, default=None)
            or f"Kwai {video_id}"
        )
        return {
            "id": video_id,
            "title": title.split("\n")[0][:120],
            "description": meta.get("description") or self._og_search_description(webpage, default=None),
            "thumbnail": meta.get("thumbnailUrl") or self._og_search_thumbnail(webpage, default=None),
            "duration": self._duration(meta.get("duration")),
            "timestamp": None,
            "uploader": self._uploader(final_url, meta),
            "webpage_url": final_url,
            "formats": formats,
        }

    def _video_id(self, url, webpage):
        for pattern in (
            r"/video/(\d+)",
            r"/photo/\d+/(\d+)",
            r"/short-video/([\w-]+)",
            r"/f/([\w-]+)",
            r"/p/([\w-]+)",
        ):
            found = self._search_regex(pattern, url, "id", default=None)
            if found:
                return found
        found = self._search_regex(r'"photoId"\s*:\s*"?(?P<id>\d+)"?', webpage, "photo id", default=None)
        return found or "kwai"

    def _video_object(self, webpage, video_id):
        for raw in re.findall(
            r'<script[^>]*type="application/ld\+json"[^>]*>(.*?)</script>',
            webpage,
            re.S | re.I,
        ):
            data = self._parse_json(raw, video_id, fatal=False, errnote=False)
            if isinstance(data, dict) and data.get("@type") == "VideoObject":
                thumb = data.get("thumbnailUrl")
                if isinstance(thumb, list):
                    data["thumbnailUrl"] = thumb[0] if thumb else None
                return data
        return {}

    def _formats(self, webpage, video_id):
        urls = []
        meta = self._video_object(webpage, video_id)
        content = url_or_none(meta.get("contentUrl"))
        if content:
            urls.append(content)
        for match in re.findall(r'https?://[^\s"\'\\]+?\.mp4[^\s"\'\\]*', webpage):
            cleaned = match.rstrip("\\")
            if cleaned not in urls:
                urls.append(cleaned)

        formats = []
        seen = set()
        for index, media_url in enumerate(urls):
            path = media_url.split("?")[0]
            if path in seen:
                continue
            seen.add(path)
            formats.append(
                {
                    "url": media_url,
                    "format_id": f"http-{index}",
                    "ext": "mp4",
                    "quality": self._quality(media_url),
                    "vcodec": "h264",
                    "acodec": "aac",
                    "http_headers": {"Referer": "https://www.kwai.com/"},
                }
            )
        formats.sort(key=lambda item: item.get("quality") or 0)
        return formats

    @staticmethod
    def _quality(media_url):
        lowered = media_url.lower()
        if "hd15" in lowered or "_hd" in lowered:
            return 3
        if "_b_" in lowered:
            return 2
        return 1

    @staticmethod
    def _duration(value):
        if value is None:
            return None
        if isinstance(value, (int, float)):
            return int(value)
        text = str(value)
        match = re.fullmatch(
            r"PT(?:(\d+)H)?(?:(\d+)M)?(?:(\d+(?:\.\d+)?)S)?",
            text,
        )
        if not match:
            return int_or_none(value)
        hours = int(match.group(1) or 0)
        minutes = int(match.group(2) or 0)
        seconds = float(match.group(3) or 0)
        return int(hours * 3600 + minutes * 60 + seconds)

    @staticmethod
    def _uploader(url, meta):
        author = meta.get("author")
        if isinstance(author, dict):
            return author.get("name") or author.get("alternateName")
        if isinstance(author, str):
            return author
        path = urlparse(url).path
        match = re.search(r"/@([^/]+)/", path)
        return match.group(1) if match else None

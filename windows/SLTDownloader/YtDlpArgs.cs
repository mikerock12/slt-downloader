namespace SLTDownloader;

internal static class YtDlpArgs
{
    public static IReadOnlyList<string> Build(
        DownloadMode mode,
        string url,
        string outputDirectory,
        string ffmpegDirectory,
        DownloadSettings? settings = null,
        int? playlistIndex = null,
        CookieStore? cookies = null)
    {
        settings ??= new();
        // Nome interno curto. O título em JSON mantém espaços, acentos e pontuação.
        var folder = outputDirectory.Replace("%", "%%");
        var output = Path.Combine(folder, "source.%(ext)s");
        var args = new List<string>
        {
            "--ignore-config"
        };

        if (cookies is not null)
        {
            args.AddRange(cookies.BuildYtDlpAuthArgs());
        }

        if (playlistIndex is int idx && idx > 0)
        {
            args.AddRange(["--ignore-errors", "--playlist-items", idx.ToString()]);
        }
        else
        {
            args.Add("--no-playlist");
        }

        args.AddRange([
            "--encoding", "utf-8",
            "--newline",
            "--no-mtime",
            "--retries", "5",
            "--fragment-retries", "5",
            "--extractor-retries", "3",
            "--retry-sleep", "http:exp=2:20",
            "--socket-timeout", "25",
            "--print-to-file", "before_dl:[%(title)j,%(extractor)j,%(id)j]", Path.Combine(folder, "title.json"),
            "--no-simulate", "--progress",
            "--no-colors",
            "--no-warnings",
            "-o", output,
            "--ffmpeg-location", ffmpegDirectory,
            "--plugin-dirs", Path.Combine(ffmpegDirectory, "yt-dlp-plugins"),
            "--js-runtimes", "deno:" + Path.Combine(ffmpegDirectory, "deno.exe")
        ]);

        if (mode == DownloadMode.Video)
        {
            args.AddRange([
                "-f", "bv*+ba/b",
                "-S", (settings.Resolution == 0 ? "res" : $"res:{settings.Resolution}") + ",fps,hdr,br,vbr,abr",
                "--merge-output-format", settings.VideoFormat,
                "--remux-video", settings.VideoFormat
            ]);
        }
        else
        {
            args.AddRange([
                "-f", "ba/b",
                "-S", "abr,asr,br"
            ]);
        }

        args.Add(url);
        return args;
    }
}

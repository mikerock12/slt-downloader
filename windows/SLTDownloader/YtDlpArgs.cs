namespace SLTDownloader;

internal static class YtDlpArgs
{
    public static IReadOnlyList<string> Build(DownloadMode mode, string url, string outputDirectory, string ffmpegDirectory, DownloadSettings? settings = null)
    {
        settings ??= new();
        var output = Path.Combine(outputDirectory, "%(title).125B [%(id)s].%(ext)s");
        var args = new List<string>
        {
            "--ignore-config", "--no-playlist",
            "--encoding", "utf-8",
            "--newline",
            "--no-mtime",
            "--windows-filenames",
            "--restrict-filenames",
            "--no-colors",
            "--no-warnings",
            "-o", output,
            "--ffmpeg-location", ffmpegDirectory,
            "--plugin-dirs", Path.Combine(ffmpegDirectory, "yt-dlp-plugins"),
            "--js-runtimes", "deno:" + Path.Combine(ffmpegDirectory, "deno.exe")
        };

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

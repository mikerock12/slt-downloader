namespace SLTDownloader;

internal static class YtDlpArgs
{
    public static IReadOnlyList<string> Build(DownloadMode mode, string url, string outputDirectory, string ffmpegDirectory)
    {
        var output = Path.Combine(outputDirectory, "%(title).180B [%(id)s].%(ext)s");
        var args = new List<string>
        {
            "--no-playlist",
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
                "-S", "res,fps,hdr,br,vbr,abr",
                "--merge-output-format", "mp4",
                "--remux-video", "mp4"
            ]);
        }
        else
        {
            args.AddRange([
                "-f", "ba/b",
                "-S", "abr,asr,br",
                "-x",
                "--audio-quality", "0"
            ]);
        }

        args.Add(url);
        return args;
    }
}

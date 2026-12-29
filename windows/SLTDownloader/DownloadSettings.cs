namespace SLTDownloader;

internal sealed record DownloadSettings(
    string VideoFormat = "mp4", int Resolution = 0, string AudioFormat = "mp3",
    int Bitrate = 320, int SampleRate = 48000, int Channels = 2, bool Normalize = false,
    string ImageFormat = "jpg", int ImageResolution = 0, int ImageQuality = 92)
{
    public static readonly int[] Resolutions = [360, 720, 0, 480, 1080, 1440, 2160];
    public static readonly int[] Bitrates = [96, 192, 320, 128, 160, 224, 256];
    public static readonly int[] ImageResolutions = [720, 1080, 0, 1440, 2160];
    public static readonly int[] ImageQualities = [75, 85, 92, 100];

    public IEnumerable<string> ConvertArgs(DownloadMode mode)
    {
        if (mode == DownloadMode.Audio)
        {
            yield return "-vn";
            yield return "-c:a";
            yield return AudioFormat == "mp3" ? "libmp3lame" : "aac";
            yield return "-b:a";
            yield return $"{Bitrate}k";
            yield return "-ar";
            yield return SampleRate.ToString();
            yield return "-ac";
            yield return Channels.ToString();
            if (Normalize)
            {
                yield return "-af";
                yield return "loudnorm=I=-16:TP=-1.5:LRA=11";
            }
        }
        else if (mode == DownloadMode.Image)
        {
            if (ImageResolution > 0)
            {
                yield return "-vf";
                yield return $"scale='min(iw,{ImageResolution})':'min(ih,{ImageResolution})':force_original_aspect_ratio=decrease";
            }
            yield return "-frames:v";
            yield return "1";
            if (ImageFormat.Equals("png", StringComparison.OrdinalIgnoreCase))
            {
                yield return "-c:v";
                yield return "png";
                yield return "-compression_level";
                yield return ImageQuality >= 92 ? "3" : "6";
            }
            else if (ImageFormat.Equals("webp", StringComparison.OrdinalIgnoreCase))
            {
                yield return "-c:v";
                yield return "libwebp";
                yield return "-quality";
                yield return Math.Clamp(ImageQuality, 10, 100).ToString();
            }
            else
            {
                yield return "-c:v";
                yield return "mjpeg";
                yield return "-q:v";
                yield return JpegQScale(ImageQuality).ToString();
            }
        }
        else
        {
            yield return "-vf";
            yield return $"scale='if(gte(iw,ih),-2,trunc(min(iw,{Resolution})/2)*2)':'if(gte(iw,ih),trunc(min(ih,{Resolution})/2)*2,-2)'";
            yield return "-c:v";
            yield return "libx264";
            yield return "-preset";
            yield return "veryfast";
            yield return "-pix_fmt";
            yield return "yuv420p";
            yield return "-c:a";
            yield return "aac";
        }
    }

    internal static int JpegQScale(int quality) => quality switch
    {
        >= 98 => 1,
        >= 90 => 2,
        >= 80 => 4,
        _ => 7
    };
}

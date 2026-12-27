namespace SLTDownloader;

internal sealed record DownloadSettings(
    string VideoFormat = "mp4", int Resolution = 0, string AudioFormat = "mp3",
    int Bitrate = 320, int SampleRate = 48000, int Channels = 2, bool Normalize = false)
{
    public static readonly int[] Resolutions = [360, 720, 0, 480, 1080, 1440, 2160];
    public static readonly int[] Bitrates = [96, 192, 320, 128, 160, 224, 256];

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
}

namespace SLTDownloader;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] is "--help" or "-h")
        {
            AttachConsole();
            Console.WriteLine("SLT Downloader 1.2.0");
            Console.WriteLine("Uso: SLTDownloader.exe");
            Console.WriteLine("     SLTDownloader.exe --baixar-video URL");
            Console.WriteLine("     SLTDownloader.exe --baixar-audio URL");
            return 0;
        }

        if (args.Length >= 2 && args[0] is "--baixar-video" or "--baixar-audio")
        {
            AttachConsole();
            return RunHeadless(args[0] == "--baixar-audio" ? DownloadMode.Audio : DownloadMode.Video, args[1])
                .GetAwaiter().GetResult();
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }

    private static async Task<int> RunHeadless(DownloadMode mode, string rawUrl)
    {
        if (!UrlGuard.TryNormalize(rawUrl, out var url, out var error))
        {
            Console.Error.WriteLine(error);
            return 2;
        }

        try
        {
            var plugins = new PluginManager();
            await plugins.EnsureAsync(new Progress<string>(Console.WriteLine), CancellationToken.None);
            var engine = new DownloadEngine(plugins, DownloadFolder.Load());
            var path = await engine.DownloadAsync(url, mode, new Progress<DownloadProgress>(p =>
            {
                if (p.Percent >= 0)
                    Console.WriteLine($"{p.Percent:0.0}% {p.Message}");
            }), CancellationToken.None);
            Console.WriteLine(path);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId = -1);
}

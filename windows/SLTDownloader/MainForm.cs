using System.Diagnostics;

namespace SLTDownloader;

internal sealed class MainForm : Form
{
    private readonly TextBox _url = new();
    private readonly Button _paste = new();
    private readonly Button _video = new();
    private readonly Button _audio = new();
    private readonly Button _open = new();
    private readonly Button _openFile = new();
    private readonly Button _share = new();
    private readonly ProgressBar _progress = new();
    private readonly Label _status = new();
    private readonly Label _hint = new();
    private readonly PluginManager _plugins = new();
    private readonly DownloadEngine _engine;
    private CancellationTokenSource? _cts;
    private string? _lastFile;

    public MainForm()
    {
        _engine = new DownloadEngine(_plugins);
        Text = "SLT Downloader";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(640, 500);
        Size = new Size(720, 560);
        BackColor = Color.FromArgb(18, 18, 18);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10.5f);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { /* ícone opcional em debug */ }

        var title = new Label
        {
            Text = "SLT Downloader",
            Font = new Font("Segoe UI Semibold", 22f),
            ForeColor = Color.FromArgb(255, 122, 26),
            AutoSize = true,
            Location = new Point(28, 40)
        };
        var subtitle = new Label
        {
            Text = "Cole o link. Baixe o vídeo na qualidade máxima ou o áudio na qualidade máxima.",
            AutoSize = true,
            ForeColor = Color.FromArgb(210, 210, 210),
            Location = new Point(30, 82)
        };

        _url.PlaceholderText = "https://...";
        _url.Location = new Point(30, 130);
        _url.Width = 520;
        _url.Height = 36;
        _url.BackColor = Color.FromArgb(32, 32, 32);
        _url.ForeColor = Color.White;
        _url.BorderStyle = BorderStyle.FixedSingle;
        _url.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        StyleButton(_paste, "Colar", Color.FromArgb(48, 48, 48), Color.White);
        _paste.Location = new Point(560, 128);
        _paste.Size = new Size(120, 36);
        _paste.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _paste.Click += (_, _) => PasteUrl();

        StyleButton(_video, "Baixar vídeo (máxima)", Color.FromArgb(255, 122, 26), Color.Black);
        _video.Location = new Point(30, 188);
        _video.Size = new Size(320, 56);
        _video.Font = new Font("Segoe UI Semibold", 13f);
        _video.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _video.Click += async (_, _) => await StartAsync(DownloadMode.Video);

        StyleButton(_audio, "Baixar áudio (máxima)", Color.FromArgb(255, 186, 92), Color.Black);
        _audio.Location = new Point(360, 188);
        _audio.Size = new Size(320, 56);
        _audio.Font = new Font("Segoe UI Semibold", 13f);
        _audio.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _audio.Click += async (_, _) => await StartAsync(DownloadMode.Audio);

        _progress.Location = new Point(30, 268);
        _progress.Size = new Size(650, 18);
        _progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _progress.Minimum = 0;
        _progress.Maximum = 100;

        _status.Location = new Point(30, 298);
        _status.Size = new Size(650, 48);
        _status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _status.ForeColor = Color.FromArgb(220, 220, 220);
        _status.Text = "Pronto. Os arquivos vão para Downloads\\SLT Downloader.";

        StyleButton(_openFile, "Abrir arquivo", Color.FromArgb(255, 122, 26), Color.Black);
        _openFile.Location = new Point(30, 358);
        _openFile.Size = new Size(160, 40);
        _openFile.Enabled = false;
        _openFile.Click += (_, _) => OpenDownloadedFile();

        StyleButton(_share, "Compartilhar", Color.FromArgb(255, 186, 92), Color.Black);
        _share.Location = new Point(200, 358);
        _share.Size = new Size(160, 40);
        _share.Enabled = false;
        _share.Click += (_, _) => ShareDownloadedFile();

        StyleButton(_open, "Abrir pasta", Color.FromArgb(48, 48, 48), Color.White);
        _open.Location = new Point(370, 358);
        _open.Size = new Size(160, 40);
        _open.Click += (_, _) => OpenOutput();

        _hint.Location = new Point(30, 400);
        _hint.Size = new Size(650, 60);
        _hint.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        _hint.ForeColor = Color.FromArgb(160, 160, 160);
        _hint.Text = "YouTube, Instagram, Facebook, X, Threads, TikTok, Kwai e outros sites suportados pelo yt-dlp. Use só com conteúdo que você tem direito de baixar.";

        Controls.AddRange([title, subtitle, _url, _paste, _video, _audio, _progress, _status, _openFile, _share, _open, _hint]);
        Resize += (_, _) => LayoutButtons();
        Shown += async (_, _) => await PreparePluginsAsync();
        LayoutButtons();
        AllowDrop = true;
        DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.Text) == true)
                e.Effect = DragDropEffects.Copy;
        };
        DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.Text) is string text)
                _url.Text = text.Trim();
        };
    }

    private void LayoutButtons()
    {
        var width = ClientSize.Width;
        _url.Width = Math.Max(280, width - 190);
        _paste.Left = width - 150;
        var half = (width - 70) / 2;
        _video.Width = half;
        _audio.Left = 40 + half;
        _audio.Width = half;
        _progress.Width = width - 60;
        _status.Width = width - 60;
        _hint.Width = width - 60;
        _hint.Top = ClientSize.Height - 80;
    }

    private static void StyleButton(Button button, string text, Color back, Color fore)
    {
        button.Text = text;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = back;
        button.ForeColor = fore;
        button.Cursor = Cursors.Hand;
    }

    private void PasteUrl()
    {
        if (Clipboard.ContainsText())
            _url.Text = Clipboard.GetText().Trim();
        _url.Focus();
    }

    private bool _ready;

    private async Task PreparePluginsAsync()
    {
        _ready = false;
        SetBusy(true, "Verificando atualização...");
        try
        {
            var progress = new Progress<UpdateProgress>(ShowUpdate);
            await _plugins.EnsureAsync(progress, CancellationToken.None);
            _ready = true;
            _progress.Value = 100;
            _status.Text = "✓ Atualizado com sucesso. O app pode ser usado.";
        }
        catch (Exception ex)
        {
            _status.Text = "Falha ao preparar plugins: " + ex.Message;
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ShowUpdate(UpdateProgress update)
    {
        _progress.Value = (int)Math.Clamp(Math.Round(update.Percent), 0, 100);
        var eta = update.Eta is { } remaining && remaining > TimeSpan.Zero
            ? $" · tempo estimado {FormatEta(remaining)}"
            : "";
        _status.Text = $"{update.Percent:0}%{eta} · {update.Message}";
    }

    private static string FormatEta(TimeSpan remaining)
    {
        if (remaining.TotalMinutes >= 1)
            return $"{(int)remaining.TotalMinutes} min {remaining.Seconds} s";
        return $"{Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds))} s";
    }

    private async Task StartAsync(DownloadMode mode)
    {
        if (!_ready)
        {
            _status.Text = "Aguarde a atualização terminar.";
            return;
        }

        if (_cts is not null)
        {
            _cts.Cancel();
            return;
        }

        if (!UrlGuard.TryNormalize(_url.Text, out var url, out var error))
        {
            _status.Text = error;
            return;
        }

        _cts = new CancellationTokenSource();
        SetBusy(true, mode == DownloadMode.Video ? "Baixando vídeo na melhor qualidade..." : "Baixando áudio na melhor qualidade...");
        _video.Text = "Cancelar";
        _audio.Enabled = false;
        try
        {
            await _plugins.EnsureAsync(new Progress<string>(msg => _status.Text = msg), _cts.Token);
            var progress = new Progress<DownloadProgress>(p =>
            {
                if (p.Percent >= 0)
                    _progress.Value = (int)Math.Clamp(Math.Round(p.Percent), 0, 100);
                _status.Text = p.Message;
            });
            _lastFile = await _engine.DownloadAsync(url, mode, progress, _cts.Token);
            _progress.Value = 100;
            _status.Text = "Concluído: " + _lastFile;
            UpdateFileButtons();
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Download cancelado.";
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _video.Text = "Baixar vídeo (máxima)";
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _url.Enabled = _ready && (!busy || _cts is not null);
        _paste.Enabled = _ready && !busy;
        _audio.Enabled = _ready && !busy;
        _video.Enabled = _ready;
        UpdateFileButtons();
        if (!busy)
            _video.Text = "Baixar vídeo (máxima)";
        if (status is not null)
            _status.Text = status;
        UseWaitCursor = busy && _cts is null;
    }

    private void UpdateFileButtons()
    {
        var readyFile = _lastFile is not null && File.Exists(_lastFile) && MediaFiles.IsMedia(_lastFile);
        _openFile.Enabled = readyFile;
        _share.Enabled = readyFile;
    }

    private void OpenDownloadedFile()
    {
        if (_lastFile is null || !File.Exists(_lastFile))
        {
            _status.Text = "Baixe um vídeo ou áudio antes de abrir.";
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = _lastFile,
            UseShellExecute = true
        });
    }

    private void ShareDownloadedFile()
    {
        if (_lastFile is null || !File.Exists(_lastFile))
        {
            _status.Text = "Baixe um vídeo ou áudio antes de compartilhar.";
            return;
        }

        try
        {
            WindowsShare.Show(Handle, _lastFile);
        }
        catch (Exception)
        {
            var files = new System.Collections.Specialized.StringCollection { _lastFile };
            Clipboard.SetFileDropList(files);
            _status.Text = "Arquivo copiado. Cole no aplicativo em que quiser compartilhar.";
        }
    }

    private void OpenOutput()
    {
        var folder = DownloadEngine.DefaultOutputDirectory;
        Directory.CreateDirectory(folder);
        var target = _lastFile is not null && File.Exists(_lastFile) ? _lastFile : folder;
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = _lastFile is not null && File.Exists(_lastFile) ? $"/select,\"{_lastFile}\"" : $"\"{folder}\"",
            UseShellExecute = true
        });
        _ = target;
    }
}

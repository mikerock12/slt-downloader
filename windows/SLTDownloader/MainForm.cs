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

    private readonly ComboBox _videoQuality = Choice("Baixa · 360p", "Média · 720p", "Alta · máxima", "480p", "1080p", "1440p", "2160p");
    private readonly ComboBox _audioQuality = Choice("Baixa · 96 kbps", "Média · 192 kbps", "Alta · 320 kbps", "128 kbps", "160 kbps", "224 kbps", "256 kbps");
    private readonly CheckBox _normalize = new() { Text = "Normalizar o áudio da lista  ·  −16 LUFS", AutoSize = true };
    private readonly Button _import = new(), _videoMore = new(), _audioMore = new();
    private readonly ListBox _queue = new()
    {
        BackColor = Color.FromArgb(32, 32, 32), ForeColor = Color.White,
        BorderStyle = BorderStyle.None, IntegralHeight = false, HorizontalScrollbar = true
    };
    private List<string>? _links;
    private string?[] _files = [];
    private DownloadSettings _settings = new();

    public MainForm()
    {
        _engine = new DownloadEngine(_plugins);
        Text = "SLT Downloader";
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(18, 18, 18);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10.5f);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(640, 580);
        ClientSize = new Size(720, 610);
        AutoScroll = true;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var orange = Color.FromArgb(255, 122, 26);
        var gold = Color.FromArgb(255, 186, 92);
        var gray = Color.FromArgb(48, 48, 48);
        var title = new Label { Text = Text, Font = new Font("Segoe UI Semibold", 22f), ForeColor = orange, AutoSize = true };
        var subtitle = new Label { Text = "Cole um link ou importe um TXT com um link por linha.", AutoSize = true };
        _url.PlaceholderText = "https://...";
        _url.BackColor = Color.FromArgb(32, 32, 32);
        _url.ForeColor = Color.White;
        _url.BorderStyle = BorderStyle.FixedSingle;
        StyleButton(_paste, "Colar", gray, Color.White);
        StyleButton(_import, "Importar .txt", gray, Color.White);
        StyleButton(_videoMore, "•••", gray, Color.White);
        StyleButton(_audioMore, "•••", gray, Color.White);
        _videoMore.AccessibleName = "Ajustes de vídeo";
        _audioMore.AccessibleName = "Ajustes de áudio";
        _videoQuality.AccessibleName = "Qualidade de vídeo";
        _audioQuality.AccessibleName = "Qualidade de áudio";
        _videoQuality.SelectedIndex = _audioQuality.SelectedIndex = 2;
        _audioQuality.SelectedIndexChanged += (_, _) =>
        {
            if (_audioQuality.SelectedIndex < 3)
                _settings = _settings with { SampleRate = _audioQuality.SelectedIndex == 2 ? 48000 : 44100, Channels = 2 };
            ShowFormats();
        };
        _paste.Click += (_, _) => PasteUrl();
        _import.Click += (_, _) => Import();
        _videoMore.Click += (_, _) => Advanced(true);
        _audioMore.Click += (_, _) => Advanced(false);
        StyleButton(_video, "", orange, Color.Black);
        StyleButton(_audio, "", gold, Color.Black);
        ShowFormats();
        _video.Click += async (_, _) => await StartAsync(DownloadMode.Video);
        _audio.Click += async (_, _) => await StartAsync(DownloadMode.Audio);
        StyleButton(_openFile, "Abrir arquivo", orange, Color.Black);
        StyleButton(_share, "Compartilhar", gold, Color.Black);
        StyleButton(_open, "Abrir pasta", gray, Color.White);
        _openFile.Click += (_, _) => OpenDownloadedFile();
        _share.Click += (_, _) => ShareDownloadedFile();
        _open.Click += (_, _) => OpenOutput();
        _queue.SelectedIndexChanged += (_, _) =>
        {
            if (_queue.SelectedIndex is int i && i >= 0 && i < _files.Length)
                _lastFile = _files[i];
            UpdateFileButtons();
        };
        _hint.ForeColor = Color.Silver;
        _hint.Text = "Downloads\\SLT Downloader  ·  Selecione um item concluído para abrir ou compartilhar.\nUse apenas conteúdo que você tem direito de baixar.";
        _status.AutoEllipsis = true;
        _status.UseMnemonic = false;
        const AnchorStyles left = AnchorStyles.Top | AnchorStyles.Left;
        const AnchorStyles right = AnchorStyles.Top | AnchorStyles.Right;
        const AnchorStyles stretch = left | right;
        const AnchorStyles bottom = AnchorStyles.Bottom | AnchorStyles.Left;
        void Put(Control c, int x, int y, int width, int height, AnchorStyles anchor = left)
        {
            c.SetBounds(x, y, width, height);
            c.Anchor = anchor;
            Controls.Add(c);
        }
        Put(title, 23, 23, 400, 46);
        Put(subtitle, 28, 70, 620, 25);
        Put(_url, 28, 110, 422, 32, stretch);
        Put(_paste, 460, 105, 82, 36, right);
        Put(_import, 552, 105, 140, 36, right);
        Put(_videoQuality, 28, 164, 268, 32, stretch);
        Put(_videoMore, 304, 161, 48, 34, right);
        Put(_audioQuality, 368, 164, 268, 32, right);
        Put(_audioMore, 644, 161, 48, 34, right);
        Put(_video, 28, 205, 324, 48, stretch);
        Put(_audio, 368, 205, 324, 48, right);
        Put(_normalize, 28, 263, 520, 28);
        Put(_progress, 28, 300, 664, 12, stretch);
        Put(_status, 28, 321, 664, 45, stretch);
        Put(_queue, 28, 370, 664, 116, stretch | AnchorStyles.Bottom);
        Put(_openFile, 28, 500, 160, 40, bottom);
        Put(_share, 198, 500, 160, 40, bottom);
        Put(_open, 368, 500, 160, 40, bottom);
        Put(_hint, 28, 552, 664, 54, bottom | AnchorStyles.Right);
        Shown += async (_, _) => await PreparePluginsAsync();
        FormClosing += (_, _) => _cts?.Cancel();
        AllowDrop = true;
        DragEnter += (_, e) =>
        {
            if (_url.Enabled && e.Data?.GetDataPresent(DataFormats.Text) == true) e.Effect = DragDropEffects.Copy;
        };
        DragDrop += (_, e) =>
        {
            if (_url.Enabled && e.Data?.GetData(DataFormats.Text) is string text) _url.Text = text.Trim();
        };
    }

    private static ComboBox Choice(params string[] items)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
        box.Items.AddRange(items);
        return box;
    }

    private void ShowFormats()
    {
        _video.Text = $"Baixar vídeo · {_settings.VideoFormat.ToUpperInvariant()}";
        _audio.Text = $"Baixar áudio · {_settings.AudioFormat.ToUpperInvariant()} · {_settings.SampleRate / 1000.0:0.#} kHz · {(_settings.Channels == 2 ? "estéreo" : "mono")}";
    }

    private void Advanced(bool video)
    {
        using var dialog = new Form
        {
            Text = video ? "Ajustes de vídeo" : "Ajustes de áudio", StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96),
            Font = Font, BackColor = BackColor, ForeColor = ForeColor, ClientSize = new Size(390, video ? 184 : 280)
        };
        ComboBox Field(string label, int row, string value, params string[] values)
        {
            int y = 20 + row * 48;
            dialog.Controls.Add(new Label { Text = label, AutoSize = true, Location = new Point(18, y + 3) });
            var box = Choice(values);
            box.SetBounds(164, y, 206, 34);
            box.SelectedItem = value;
            dialog.Controls.Add(box);
            return box;
        }
        var format = video ? Field("Formato", 0, _settings.VideoFormat, "mp4", "mkv")
            : Field("Formato", 0, _settings.AudioFormat, "mp3", "m4a");
        var quality = video ? _videoQuality : _audioQuality;
        var value = Field(video ? "Resolução" : "Taxa de bits", 1, quality.Text, quality.Items.Cast<string>().ToArray());
        var rate = video ? null : Field("Amostragem (Hz)", 2, _settings.SampleRate.ToString(), "44100", "48000");
        var channels = video ? null : Field("Canais", 3, _settings.Channels == 2 ? "Estéreo" : "Mono", "Mono", "Estéreo");
        var apply = new Button { DialogResult = DialogResult.OK, Bounds = new Rectangle(204, dialog.ClientSize.Height - 60, 166, 40) };
        StyleButton(apply, "Aplicar", _video.BackColor, Color.Black);
        dialog.Controls.Add(apply);
        dialog.AcceptButton = apply;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        quality.SelectedIndex = value.SelectedIndex;
        _settings = video ? _settings with { VideoFormat = format.Text }
            : _settings with { AudioFormat = format.Text, SampleRate = int.Parse(rate!.Text), Channels = channels!.SelectedIndex + 1 };
        ShowFormats();
    }

    private void Import()
    {
        if (_links != null)
        {
            _lastFile = null;
            _files = [];
            _progress.Value = 0;
            _links = null;
            _import.Text = "Importar .txt";
            _queue.Items.Clear();
            _status.Text = "Cole um link ou importe outra lista.";
            SetBusy(false);
            return;
        }
        using var dialog = new OpenFileDialog { Filter = "Lista de links (*.txt)|*.txt" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var (links, invalid) = LinkList.Parse(File.ReadLines(dialog.FileName));
            _status.Text = $"{links.Count} link(s) · {invalid} entrada(s) inválida(s) ignorada(s).";
            if (links.Count == 0) return;
            _links = links;
            _import.Text = "Remover lista";
            _url.Clear();
            _progress.Value = 0;
            ResetQueue(links);
            SetBusy(false);
        }
        catch (Exception ex) { _status.Text = ex.Message; }
    }

    private void ResetQueue(List<string> links)
    {
        _lastFile = null;
        _files = new string?[links.Count];
        _queue.Items.Clear();
        _queue.Items.AddRange(links.Select((link, i) => $"{i + 1} · Aguardando · {link}").ToArray());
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

        var links = _links;
        if (links == null)
        {
            if (!UrlGuard.TryNormalize(_url.Text, out var url, out var error))
            {
                _status.Text = error;
                return;
            }
            links = [url];
        }

        var settings = _settings with
        {
            Resolution = DownloadSettings.Resolutions[_videoQuality.SelectedIndex],
            Bitrate = DownloadSettings.Bitrates[_audioQuality.SelectedIndex],
            Normalize = _normalize.Checked
        };
        ResetQueue(links);
        using var cts = _cts = new CancellationTokenSource();
        SetBusy(true);
        _video.Text = "Cancelar fila";
        var done = 0;
        int i = 0;
        try
        {
            for (; i < links.Count; i++)
            {
                cts.Token.ThrowIfCancellationRequested();
                var index = i;
                var prefix = $"{i + 1}/{links.Count} · ";
                _progress.Value = 0;
                _queue.SelectedIndex = i;
                _status.Text = prefix + "Preparando…";
                _queue.Items[i] = $"{i + 1} · Baixando · {links[i]}";
                var progress = new Progress<DownloadProgress>(p =>
                {
                    if (_cts != cts || i != index || IsDisposed) return;
                    if (p.Percent >= 0) _progress.Value = Math.Clamp((int)p.Percent, 0, 100);
                    _status.Text = prefix + p.Message;
                });
                try
                {
                    var path = await _engine.DownloadAsync(links[i], mode, progress, cts.Token, settings);
                    _files[i] = path;
                    _queue.Items[i] = $"{i + 1} · 100% · {Path.GetFileName(path)}";
                    done++;
                    _progress.Value = 100;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _queue.Items[i] = $"{i + 1} · Falha · {ex.Message} · {links[i]}";
                    _status.Text = ex.Message;
                }
            }
            if (links.Count > 1 || done > 0)
                _status.Text = $"Fila finalizada · {done} concluído(s) · {links.Count - done} falha(s).";
        }
        catch (OperationCanceledException)
        {
            for (; i < links.Count; i++) _queue.Items[i] = $"{i + 1} · Cancelado · {links[i]}";
            _status.Text = $"Fila cancelada · {done} concluído(s).";
        }
        finally
        {
            _cts = null;
            _queue.SelectedIndex = Array.FindLastIndex(_files, f => f != null);
            _lastFile = _files.LastOrDefault(f => f != null);
            ShowFormats();
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _url.Enabled = _paste.Enabled = _ready && !busy && _links == null;
        _videoMore.Enabled = _audioMore.Enabled = _videoQuality.Enabled = _audioQuality.Enabled =
            _import.Enabled = _normalize.Enabled = _audio.Enabled = _ready && !busy;
        _video.Enabled = _ready;
        UpdateFileButtons();
        if (status is not null) _status.Text = status;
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

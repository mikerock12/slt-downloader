using System.Diagnostics;

namespace SLTDownloader;

internal sealed class MainForm : Form
{
    private readonly TextBox _url = new();
    private readonly Button _paste = new();
    private readonly Button _video = new();
    private readonly Button _audio = new();
    private readonly Button _image = new();
    private readonly Button _open = new();
    private readonly Button _openFile = new();
    private readonly Button _share = new();
    private readonly ProgressBar _progress = new();
    private readonly Label _status = new();
    private readonly Label _hint = new();
    private readonly PluginManager _plugins = new();
    private readonly CookieStore _cookies = new();
    private readonly Button _accounts = new();
    private readonly Button _chooseFolder = new(), _resetFolder = new();
    private readonly Label _folderLabel = new() { AutoEllipsis = true, UseMnemonic = false };
    private string _directory = DownloadEngine.DefaultOutputDirectory;
    private CancellationTokenSource? _cts;
    private string? _lastFile;

    private readonly ComboBox _videoQuality = Choice("Baixa · 360p", "Média · 720p", "Alta · máxima", "480p", "1080p", "1440p", "2160p");
    private readonly ComboBox _audioQuality = Choice("Baixa · 96 kbps", "Média · 192 kbps", "Alta · 320 kbps", "128 kbps", "160 kbps", "224 kbps", "256 kbps");
    private readonly ComboBox _imageQuality = Choice("Baixa · 720p", "Média · 1080p", "Alta · original", "1440p", "2160p");
    private readonly CheckBox _normalize = new() { Text = "Normalizar o áudio da lista  ·  −16 LUFS", AutoSize = true };
    private readonly Button _import = new(), _videoMore = new(), _audioMore = new(), _imageMore = new();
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
        Text = "SLT Downloader";
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(18, 18, 18);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10.5f);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(640, 682);
        ClientSize = new Size(720, 712);
        AutoScroll = true;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var orange = Color.FromArgb(255, 122, 26);
        var gold = Color.FromArgb(255, 186, 92);
        var cyan = Color.FromArgb(92, 200, 255);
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
        StyleButton(_imageMore, "•••", gray, Color.White);
        _videoMore.AccessibleName = "Ajustes de vídeo";
        _audioMore.AccessibleName = "Ajustes de áudio";
        _imageMore.AccessibleName = "Ajustes de imagem";
        _videoQuality.AccessibleName = "Qualidade de vídeo";
        _audioQuality.AccessibleName = "Qualidade de áudio";
        _imageQuality.AccessibleName = "Qualidade de imagem";
        _videoQuality.SelectedIndex = _audioQuality.SelectedIndex = _imageQuality.SelectedIndex = 2;
        _audioQuality.SelectedIndexChanged += (_, _) =>
        {
            if (_audioQuality.SelectedIndex < 3)
                _settings = _settings with { SampleRate = _audioQuality.SelectedIndex == 2 ? 48000 : 44100, Channels = 2 };
            ShowFormats();
        };
        _imageQuality.SelectedIndexChanged += (_, _) =>
        {
            if (_imageQuality.SelectedIndex < 3)
                _settings = _settings with { ImageQuality = _imageQuality.SelectedIndex switch { 0 => 75, 1 => 85, _ => 92 } };
            ShowFormats();
        };
        _paste.Click += (_, _) => PasteUrl();
        _import.Click += (_, _) => Import();
        _videoMore.Click += (_, _) => Advanced(DownloadMode.Video);
        _audioMore.Click += (_, _) => Advanced(DownloadMode.Audio);
        _imageMore.Click += (_, _) => Advanced(DownloadMode.Image);
        StyleButton(_video, "", orange, Color.Black);
        StyleButton(_audio, "", gold, Color.Black);
        StyleButton(_image, "", cyan, Color.Black);
        ShowFormats();
        _video.Click += async (_, _) => await StartAsync(DownloadMode.Video);
        _audio.Click += async (_, _) => await StartAsync(DownloadMode.Audio);
        _image.Click += async (_, _) => await StartAsync(DownloadMode.Image);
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
        var about = new Button();
        StyleButton(about, "Sobre", gray, Color.White);
        about.Click += (_, _) => ShowAbout();
        StyleButton(_accounts, "Contas", gray, Color.White);
        _accounts.Click += (_, _) => ShowAccounts();
        UpdateAccountsButton();
        StyleButton(_chooseFolder, "Escolher pasta", gray, Color.White);
        StyleButton(_resetFolder, "Padrão", gray, Color.White);
        _chooseFolder.Click += (_, _) =>
        {
            using var picker = new FolderBrowserDialog
            {
                Description = "Onde salvar os próximos downloads?",
                UseDescriptionForTitle = true, ShowNewFolderButton = true, SelectedPath = _directory
            };
            if (picker.ShowDialog(this) == DialogResult.OK) SetDirectory(picker.SelectedPath);
        };
        _resetFolder.Click += (_, _) => SetDirectory(DownloadEngine.DefaultOutputDirectory);
        try { _directory = DownloadFolder.Load(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Não foi possível ler a pasta salva"); }
        _folderLabel.Text = "Salvar em  ·  " + _directory;
        _hint.ForeColor = Color.Silver;
        _hint.Text = "YouTube, redes sociais, Spotify, Deezer, Apple Music, TIDAL e outros streamings.\nUse apenas conteúdo que você tem direito de baixar para backups pessoais.";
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
        Put(_accounts, 476, 28, 108, 34, right);
        Put(about, 592, 28, 100, 34, right);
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
        Put(_imageQuality, 28, 266, 268, 32, stretch);
        Put(_imageMore, 304, 263, 48, 34, right);
        Put(_image, 368, 261, 324, 42, right);
        Put(_normalize, 28, 315, 520, 28);
        Put(_folderLabel, 28, 357, 427, 26, stretch);
        Put(_chooseFolder, 464, 350, 138, 36, right);
        Put(_resetFolder, 610, 350, 82, 36, right);
        Put(_progress, 28, 400, 664, 12, stretch);
        Put(_status, 28, 421, 664, 45, stretch);
        Put(_queue, 28, 470, 664, 116, stretch | AnchorStyles.Bottom);
        Put(_openFile, 28, 600, 160, 40, bottom);
        Put(_share, 198, 600, 160, 40, bottom);
        Put(_open, 368, 600, 160, 40, bottom);
        Put(_hint, 28, 652, 664, 54, bottom | AnchorStyles.Right);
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
        var imgFmt = _settings.ImageFormat.ToUpperInvariant();
        _image.Text = imgFmt == "PNG"
            ? $"Baixar imagem · {imgFmt}"
            : $"Baixar imagem · {imgFmt} · {_settings.ImageQuality}%";
    }

    private void Advanced(DownloadMode mode)
    {
        using var dialog = new Form
        {
            Text = mode switch
            {
                DownloadMode.Video => "Ajustes de vídeo",
                DownloadMode.Audio => "Ajustes de áudio",
                _ => "Ajustes de imagem"
            },
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96),
            Font = Font, BackColor = BackColor, ForeColor = ForeColor,
            ClientSize = new Size(390, mode switch { DownloadMode.Video => 184, DownloadMode.Image => 232, _ => 280 })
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
        var format = mode switch
        {
            DownloadMode.Video => Field("Formato", 0, _settings.VideoFormat, "mp4", "mkv"),
            DownloadMode.Audio => Field("Formato", 0, _settings.AudioFormat, "mp3", "m4a"),
            _ => Field("Formato", 0, _settings.ImageFormat, "jpg", "png", "webp")
        };
        var quality = mode switch
        {
            DownloadMode.Video => _videoQuality,
            DownloadMode.Audio => _audioQuality,
            _ => _imageQuality
        };
        var value = Field(mode == DownloadMode.Audio ? "Taxa de bits" : "Resolução", 1, quality.Text, quality.Items.Cast<string>().ToArray());
        var rate = mode == DownloadMode.Audio ? Field("Amostragem (Hz)", 2, _settings.SampleRate.ToString(), "44100", "48000") : null;
        var channels = mode == DownloadMode.Audio ? Field("Canais", 3, _settings.Channels == 2 ? "Estéreo" : "Mono", "Mono", "Estéreo") : null;
        var imgQual = mode == DownloadMode.Image ? Field("Qualidade (%)", 2, $"{_settings.ImageQuality}%", "75%", "85%", "92%", "100%") : null;
        var apply = new Button { DialogResult = DialogResult.OK, Bounds = new Rectangle(204, dialog.ClientSize.Height - 60, 166, 40) };
        StyleButton(apply, "Aplicar", _video.BackColor, Color.Black);
        dialog.Controls.Add(apply);
        dialog.AcceptButton = apply;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        quality.SelectedIndex = value.SelectedIndex;
        _settings = mode switch
        {
            DownloadMode.Video => _settings with { VideoFormat = format.Text },
            DownloadMode.Audio => _settings with { AudioFormat = format.Text, SampleRate = int.Parse(rate!.Text), Channels = channels!.SelectedIndex + 1 },
            _ => _settings with { ImageFormat = format.Text, ImageQuality = int.Parse(imgQual!.Text.TrimEnd('%')) }
        };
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

    private void ResetQueue(IReadOnlyList<DownloadTarget> targets)
    {
        _lastFile = null;
        _files = new string?[targets.Count];
        _queue.Items.Clear();
        _queue.Items.AddRange(targets.Select((target, i) => $"{i + 1} · Aguardando · {target.QueueText}").ToArray());
    }

    private void ResetQueue(List<string> links) =>
        ResetQueue(links.Select(l => new DownloadTarget(l)).ToList());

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
        SetBusy(true, "Verificando atualização dos plugins...");
        string? finalMessage = null;
        try
        {
            var progress = new Progress<UpdateProgress>(update =>
            {
                ShowUpdate(update);
                if (update.Done)
                    finalMessage = update.Message;
            });
            await _plugins.EnsureAsync(progress, CancellationToken.None);
            _ready = true;
            _progress.Value = 100;
            _status.Text = "✓ " + (finalMessage ?? "Todos os plugins atualizados. O app pode ser usado.");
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

        var fromList = _links != null;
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

        var engine = new DownloadEngine(_plugins, _directory, _cookies);
        var settings = _settings with
        {
            Resolution = DownloadSettings.Resolutions[_videoQuality.SelectedIndex],
            Bitrate = DownloadSettings.Bitrates[_audioQuality.SelectedIndex],
            ImageResolution = DownloadSettings.ImageResolutions[_imageQuality.SelectedIndex],
            Normalize = _normalize.Checked
        };
        using var cts = _cts = new CancellationTokenSource();
        SetBusy(true);
        _video.Text = "Cancelar fila";

        var targets = new List<DownloadTarget>();
        try
        {
            foreach (var rawLink in links)
            {
                cts.Token.ThrowIfCancellationRequested();
                var link = rawLink;
                if (UrlResolver.NeedsResolution(link))
                {
                    _status.Text = "Resolvendo link compartilhado…";
                    link = await UrlResolver.ResolveAsync(link, cts.Token, cookies: _cookies);
                }

                if (mode == DownloadMode.Image)
                {
                    _status.Text = "Procurando imagens no link…";
                    var inspection = await ImageExtractor.ExtractAsync(
                        link,
                        (u, tok) => engine.DumpSingleJsonAsync(u, tok),
                        cts.Token,
                        galleryDlDumpFallback: (u, tok) => engine.DumpGalleryDlJsonAsync(u, tok),
                        cookies: _cookies);
                    if (inspection.Entries.Count == 0)
                        throw new InvalidOperationException(
                            _cookies.HasActiveSession
                                ? "Nenhuma imagem encontrada neste link."
                                : "Nenhuma imagem pública encontrada. Se o post ou story exigir login, clique em Contas para conectar sua conta.");
                    IReadOnlyList<CarouselEntry> chosen;
                    if (inspection.Entries.Count > 1 && !fromList)
                    {
                        using var picker = new CarouselPickerDialog(inspection);
                        if (picker.ShowDialog(this) != DialogResult.OK || picker.SelectedEntries.Count == 0)
                        {
                            _cts = null;
                            _status.Text = "Seleção cancelada.";
                            ShowFormats();
                            SetBusy(false);
                            return;
                        }
                        chosen = picker.SelectedEntries;
                    }
                    else
                    {
                        chosen = inspection.Entries;
                    }
                    targets.AddRange(chosen.Select(entry =>
                        new DownloadTarget(
                            inspection.CanonicalUrl ?? link,
                            entry.PlaylistIndex,
                            $"{entry.Summary} · {entry.Title}",
                            entry.DirectMediaUrl ?? entry.ThumbnailUrl,
                            entry.Title)));
                }
                else if (DownloadEngine.IsAudioCollectionUrl(link))
                {
                    _status.Text = "Lendo faixas do álbum/playlist…";
                    var tracks = await engine.ExpandCollectionAsync(link, cts.Token);
                    if (tracks.Count > 0) targets.AddRange(tracks.Select(t => new DownloadTarget(t)));
                    else targets.Add(new DownloadTarget(link));
                }
                else if (MediaCarousel.MayContainMultipleVideos(link))
                {
                    _status.Text = "Analisando vídeos do carrossel / story…";
                    var inspection = await engine.InspectCarouselAsync(link, cts.Token);
                    var resolvedUrl = UrlResolver.NormalizeCanonical(inspection.CanonicalUrl ?? link);
                    if (inspection.IsMultiItem && inspection.Entries.Count == 1)
                    {
                        var only = inspection.Entries[0];
                        targets.Add(new DownloadTarget(resolvedUrl, only.PlaylistIndex, $"{only.Summary} · {only.Title}", only.DirectMediaUrl, only.Title));
                    }
                    else if (inspection.IsMultiItem && inspection.Entries.Count > 1)
                    {
                        IReadOnlyList<CarouselEntry> chosen;
                        if (!fromList)
                        {
                            using var picker = new CarouselPickerDialog(inspection);
                            if (picker.ShowDialog(this) != DialogResult.OK || picker.SelectedEntries.Count == 0)
                            {
                                _cts = null;
                                _status.Text = "Seleção cancelada.";
                                ShowFormats();
                                SetBusy(false);
                                return;
                            }
                            chosen = picker.SelectedEntries;
                        }
                        else
                        {
                            chosen = inspection.Entries;
                        }
                        targets.AddRange(chosen.Select(entry =>
                            new DownloadTarget(resolvedUrl, entry.PlaylistIndex, $"{entry.Summary} · {entry.Title}", entry.DirectMediaUrl, entry.Title)));
                    }
                    else
                    {
                        targets.Add(new DownloadTarget(resolvedUrl));
                    }
                }
                else
                {
                    targets.Add(new DownloadTarget(link));
                }
            }
        }
        catch (OperationCanceledException)
        {
            _cts = null;
            _status.Text = "Análise cancelada.";
            ShowFormats();
            SetBusy(false);
            return;
        }
        catch (Exception ex)
        {
            _cts = null;
            _status.Text = ex.Message;
            ShowFormats();
            SetBusy(false);
            return;
        }

        ResetQueue(targets);
        var done = 0;
        int i = 0;
        try
        {
            for (; i < targets.Count; i++)
            {
                cts.Token.ThrowIfCancellationRequested();
                var target = targets[i];
                var index = i;
                var prefix = $"{i + 1}/{targets.Count} · ";
                _progress.Value = 0;
                _queue.SelectedIndex = i;
                _status.Text = prefix + "Preparando…";
                _queue.Items[i] = $"{i + 1} · Baixando · {target.QueueText}";
                var progress = new Progress<DownloadProgress>(p =>
                {
                    if (_cts != cts || i != index || IsDisposed) return;
                    if (p.Percent >= 0) _progress.Value = Math.Clamp((int)p.Percent, 0, 100);
                    _status.Text = prefix + p.Message;
                });
                try
                {
                    var path = mode == DownloadMode.Image
                        ? await engine.DownloadImageAsync(target, progress, cts.Token, settings)
                        : await engine.DownloadAsync(target.Url, mode, progress, cts.Token, settings, target.PlaylistIndex, target.DirectMediaUrl, target.SuggestedTitle);
                    _files[i] = path;
                    _queue.Items[i] = $"{i + 1} · 100% · {Path.GetFileName(path)}";
                    done++;
                    _progress.Value = 100;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _queue.Items[i] = $"{i + 1} · Falha · {ex.Message} · {target.QueueText}";
                    _status.Text = ex.Message;
                }
            }
            if (targets.Count > 1 || done > 0)
                _status.Text = $"Fila finalizada · {done} concluído(s) · {targets.Count - done} falha(s).";
        }
        catch (OperationCanceledException)
        {
            for (; i < targets.Count; i++) _queue.Items[i] = $"{i + 1} · Cancelado · {targets[i].QueueText}";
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
        _videoMore.Enabled = _audioMore.Enabled = _imageMore.Enabled =
            _videoQuality.Enabled = _audioQuality.Enabled = _imageQuality.Enabled =
            _import.Enabled = _normalize.Enabled = _audio.Enabled = _image.Enabled = _ready && !busy;
        _chooseFolder.Enabled = _cts == null;
        _resetFolder.Enabled = _chooseFolder.Enabled && _directory != DownloadEngine.DefaultOutputDirectory;
        _video.Enabled = _ready;
        UpdateFileButtons();
        if (status is not null) _status.Text = status;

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


    private void SetDirectory(string path)
    {
        try
        {
            DownloadFolder.Store(path);
            _directory = path;
            _folderLabel.Text = "Salvar em  ·  " + path;
            _resetFolder.Enabled = path != DownloadEngine.DefaultOutputDirectory;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Não foi possível salvar a pasta");
        }
    }

    private void OpenOutput()
    {
        try
        {
            Directory.CreateDirectory(_directory);
            if (_lastFile is not null && File.Exists(_lastFile) &&
                string.Equals(Path.GetDirectoryName(_lastFile), _directory, StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_lastFile}\"") { UseShellExecute = true });
            }
            else Process.Start(new ProcessStartInfo(_directory) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Não foi possível abrir a pasta"); }
    }

    private void ShowAbout()
    {
        using var dialog = new Form
        {
            Text = "Sobre o SLT Downloader", StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96),
            Font = Font, BackColor = BackColor, ForeColor = ForeColor, ClientSize = new Size(490, 330)
        };
        using var cancel = new CancellationTokenSource();
        dialog.FormClosed += (_, _) => cancel.Cancel();
        var info = new Label
        {
            Bounds = new Rectangle(22, 20, 448, 144),
            Text = $"SLT Downloader  {AppUpdate.Current}  ·  Windows x64\n" +
                "Smells Like Tech  ·  GPL-3.0\n\n" +
                "Downloads de vídeo, áudio e imagens com yt-dlp, gallery-dl, FFmpeg, Deno e plugins extratores.\n" +
                "Todos os plugins são atualizados na abertura. Use Contas para baixar backups da sua própria rede."
        };
        var result = new Label { Bounds = new Rectangle(22, 167, 448, 56), ForeColor = _audio.BackColor };
        var check = new Button { Bounds = new Rectangle(22, 225, 446, 42) };
        StyleButton(check, "Verificar atualizações", _video.BackColor, Color.Black);
        var project = new Button { Bounds = new Rectangle(22, 277, 216, 36) };
        var portal = new Button { Bounds = new Rectangle(250, 277, 218, 36) };
        StyleButton(project, "Código e licença", Color.FromArgb(48, 48, 48), Color.White);
        StyleButton(portal, "Portal de downloads", project.BackColor, Color.White);
        void Browse(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { result.Text = ex.Message; }
        }
        project.Click += (_, _) => Browse(AppUpdate.Project);
        portal.Click += (_, _) => Browse(AppUpdate.Portal);
        check.Click += async (_, _) =>
        {
            check.Enabled = false;
            result.Text = "Consultando a versão do aplicativo…";
            try
            {
                var latest = await AppUpdate.LatestAsync(cancel.Token);
                if (cancel.IsCancellationRequested) return;
                result.Text = latest > AppUpdate.Current
                    ? $"Versão {latest} disponível. Abra o portal para baixar."
                    : $"Nenhuma atualização disponível. Versão publicada: {latest}.";
            }
            catch (Exception)
            {
                if (!cancel.IsCancellationRequested) result.Text = "Não foi possível consultar o portal. Tente novamente.";
            }
            finally { if (!cancel.IsCancellationRequested) check.Enabled = true; }
        };
        dialog.Controls.AddRange([info, result, check, project, portal]);
        dialog.ShowDialog(this);
    }

    private void UpdateAccountsButton()
    {
        if (_cookies.HasActiveSession)
        {
            _accounts.Text = "Contas · ✓";
            _accounts.ForeColor = Color.FromArgb(125, 218, 138);
        }
        else
        {
            _accounts.Text = "Contas";
            _accounts.ForeColor = Color.White;
        }
    }

    private void ShowAccounts()
    {
        using var dialog = new Form
        {
            Text = "Contas e Sessão (Backups pessoais)",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            AutoScaleMode = AutoScaleMode.Dpi,
            AutoScaleDimensions = new SizeF(96, 96),
            Font = Font,
            BackColor = BackColor,
            ForeColor = ForeColor,
            ClientSize = new Size(520, 355)
        };

        var statusLbl = new Label
        {
            Bounds = new Rectangle(22, 18, 476, 26),
            ForeColor = _cookies.HasActiveSession ? Color.FromArgb(125, 218, 138) : Color.Silver,
            Text = "Status: " + _cookies.StatusSummary
        };

        var desc = new Label
        {
            Bounds = new Rectangle(22, 50, 476, 62),
            ForeColor = Color.Gainsboro,
            Text = "Para baixar posts privados, stories, destaques ou reels da sua própria conta (Instagram, Facebook, X, TikTok, Threads, YouTube), conecte a sessão do seu navegador ou importe um cookies.txt."
        };

        var browserLbl = new Label
        {
            Bounds = new Rectangle(22, 122, 220, 24),
            Text = "Ler sessão do navegador:"
        };
        var browserBox = Choice(CookieStore.SupportedBrowsers.Select(b => b.Label).ToArray());
        browserBox.SetBounds(22, 148, 476, 34);
        var currentIdx = CookieStore.SupportedBrowsers
            .Select((b, i) => (b.Id, i))
            .FirstOrDefault(x => x.Id.Equals(_cookies.Browser, StringComparison.OrdinalIgnoreCase)).i;
        browserBox.SelectedIndex = currentIdx;

        var tip = new Label
        {
            Bounds = new Rectangle(22, 188, 476, 44),
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.Silver,
            Text = "Dica: o Firefox permite leitura direta mesmo aberto. No Chrome/Edge, se o navegador bloquear cookies enquanto aberto, exporte com a extensão \"Get cookies.txt LOCALLY\" e importe abaixo."
        };

        var importBtn = new Button { Bounds = new Rectangle(22, 242, 232, 38) };
        var clearBtn = new Button { Bounds = new Rectangle(266, 242, 232, 38) };
        StyleButton(importBtn, "Importar cookies.txt", Color.FromArgb(92, 200, 255), Color.Black);
        StyleButton(clearBtn, "Limpar sessões", Color.FromArgb(48, 48, 48), Color.White);

        var saveBtn = new Button { Bounds = new Rectangle(332, 298, 166, 40), DialogResult = DialogResult.OK };
        StyleButton(saveBtn, "Salvar", _video.BackColor, Color.Black);
        var privacy = new Label
        {
            Bounds = new Rectangle(22, 298, 300, 42),
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = Color.Gray,
            Text = "Os cookies ficam apenas neste PC.\nNenhuma senha é lida ou armazenada."
        };

        void RefreshStatus()
        {
            statusLbl.Text = "Status: " + _cookies.StatusSummary;
            statusLbl.ForeColor = _cookies.HasActiveSession ? Color.FromArgb(125, 218, 138) : Color.Silver;
            UpdateAccountsButton();
        }

        importBtn.Click += (_, _) =>
        {
            using var open = new OpenFileDialog
            {
                Title = "Selecionar arquivo cookies.txt (formato Netscape)",
                Filter = "Cookies Netscape (*.txt)|*.txt|Todos os arquivos (*.*)|*.*"
            };
            if (open.ShowDialog(dialog) != DialogResult.OK) return;
            try
            {
                var count = _cookies.ImportCookiesFile(open.FileName);
                RefreshStatus();
                MessageBox.Show(dialog, $"{count} cookie(s) importado(s) com sucesso.", "Contas", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(dialog, ex.Message, "Erro ao importar cookies", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        clearBtn.Click += (_, _) =>
        {
            _cookies.ClearAll();
            browserBox.SelectedIndex = 0;
            RefreshStatus();
        };

        saveBtn.Click += (_, _) =>
        {
            var chosen = CookieStore.SupportedBrowsers[Math.Max(0, browserBox.SelectedIndex)].Id;
            _cookies.SetBrowser(chosen);
            UpdateAccountsButton();
        };

        dialog.AcceptButton = saveBtn;
        dialog.Controls.AddRange([statusLbl, desc, browserLbl, browserBox, tip, importBtn, clearBtn, privacy, saveBtn]);
        dialog.ShowDialog(this);
        UpdateAccountsButton();
    }
}

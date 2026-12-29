using System.Net.Http.Headers;

namespace SLTDownloader;

internal sealed class CarouselPickerDialog : Form
{
    private static readonly HttpClient PreviewHttp = CreatePreviewClient();

    private readonly List<(CarouselEntry Entry, CheckBox Check)> _items = [];
    private readonly Button _download = new();
    private readonly CancellationTokenSource _thumbCts = new();
    private readonly List<Image> _loadedImages = [];

    private readonly bool _isImages;

    public IReadOnlyList<CarouselEntry> SelectedEntries { get; private set; } = [];

    public CarouselPickerDialog(CarouselInspection inspection)
    {
        _isImages = inspection.IsImageCollection;
        Text = _isImages ? "Escolher imagens para baixar" : "Escolher vídeos para baixar";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        BackColor = Color.FromArgb(18, 18, 18);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10f);
        MinimumSize = new Size(560, 440);
        ClientSize = new Size(640, 540);

        var orange = Color.FromArgb(255, 122, 26);
        var gray = Color.FromArgb(48, 48, 48);
        var cardBg = Color.FromArgb(30, 30, 30);

        var skippedNote = inspection.SkippedNonVideoCount switch
        {
            1 => " · 1 imagem ignorada",
            > 1 => $" · {inspection.SkippedNonVideoCount} imagens ignoradas",
            _ => ""
        };
        var noun = _isImages ? "imagens encontradas" : "vídeos encontrados";
        var header = new Label
        {
            Text = $"{inspection.Entries.Count} {noun}{skippedNote}.\nMarque quais você quer baixar:",
            ForeColor = Color.White,
            AutoSize = false,
            Bounds = new Rectangle(18, 14, 604, 46),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        var selectAll = MakeButton("Selecionar todos", gray, Color.White);
        selectAll.SetBounds(18, 66, 146, 32);
        var clearAll = MakeButton("Desmarcar todos", gray, Color.White);
        clearAll.SetBounds(172, 66, 146, 32);

        var list = new FlowLayoutPanel
        {
            Bounds = new Rectangle(18, 108, 604, 366),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.FromArgb(24, 24, 24),
            Padding = new Padding(8)
        };

        foreach (var entry in inspection.Entries)
        {
            var card = new Panel
            {
                Width = 562,
                Height = 112,
                BackColor = cardBg,
                Margin = new Padding(0, 0, 0, 8),
                Cursor = Cursors.Hand
            };

            var check = new CheckBox
            {
                Checked = true,
                AutoSize = true,
                Location = new Point(12, 46)
            };
            check.CheckedChanged += (_, _) => UpdateConfirmButton();

            var thumb = new PictureBox
            {
                Bounds = new Rectangle(40, 10, 118, 92),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.FromArgb(44, 44, 44)
            };

            var placeholder = new Label
            {
                Text = string.IsNullOrWhiteSpace(entry.ThumbnailUrl) ? "Sem prévia" : "Carregando…",
                ForeColor = Color.Silver,
                Font = new Font("Segoe UI", 8.5f),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill
            };
            thumb.Controls.Add(placeholder);

            var meta = new Label
            {
                Text = entry.Summary,
                ForeColor = Color.FromArgb(255, 186, 92),
                Font = new Font("Segoe UI Semibold", 9.5f),
                Bounds = new Rectangle(170, 14, 380, 24),
                AutoEllipsis = true,
                UseMnemonic = false
            };

            var title = new Label
            {
                Text = entry.Title,
                ForeColor = Color.White,
                Bounds = new Rectangle(170, 42, 380, 56),
                AutoEllipsis = true,
                UseMnemonic = false
            };

            void Toggle(object? sender, EventArgs args) => check.Checked = !check.Checked;
            card.Click += Toggle;
            thumb.Click += Toggle;
            placeholder.Click += Toggle;
            meta.Click += Toggle;
            title.Click += Toggle;

            card.Controls.AddRange([check, thumb, meta, title]);
            list.Controls.Add(card);
            _items.Add((entry, check));

            if (!string.IsNullOrWhiteSpace(entry.ThumbnailUrl))
                _ = LoadThumbnailAsync(entry.ThumbnailUrl, thumb, placeholder, _thumbCts.Token);
        }

        selectAll.Click += (_, _) =>
        {
            foreach (var (_, check) in _items) check.Checked = true;
        };
        clearAll.Click += (_, _) =>
        {
            foreach (var (_, check) in _items) check.Checked = false;
        };

        var cancel = MakeButton("Cancelar", gray, Color.White);
        cancel.DialogResult = DialogResult.Cancel;
        cancel.SetBounds(316, 486, 120, 38);
        cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;

        StyleButton(_download, "", orange, Color.Black);
        _download.SetBounds(444, 486, 178, 38);
        _download.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _download.Click += (_, _) =>
        {
            SelectedEntries = _items.Where(i => i.Check.Checked).Select(i => i.Entry).ToList();
            if (SelectedEntries.Count == 0) return;
            DialogResult = DialogResult.OK;
            Close();
        };

        UpdateConfirmButton();
        Controls.AddRange([header, selectAll, clearAll, list, cancel, _download]);
        AcceptButton = _download;
        CancelButton = cancel;

        FormClosed += (_, _) =>
        {
            _thumbCts.Cancel();
            _thumbCts.Dispose();
            foreach (var img in _loadedImages)
                img.Dispose();
            _loadedImages.Clear();
        };
    }

    private void UpdateConfirmButton()
    {
        var count = _items.Count(i => i.Check.Checked);
        if (_isImages)
            _download.Text = count == 1 ? "Baixar 1 imagem" : $"Baixar {count} imagens";
        else
            _download.Text = count == 1 ? "Baixar 1 vídeo" : $"Baixar {count} vídeos";
        _download.Enabled = count > 0;
    }

    private async Task LoadThumbnailAsync(string url, PictureBox box, Label placeholder, CancellationToken token)
    {
        try
        {
            var bytes = await PreviewHttp.GetByteArrayAsync(url, token).ConfigureAwait(false);
            using var stream = new MemoryStream(bytes);
            using var decoded = Image.FromStream(stream);
            var copy = new Bitmap(decoded);
            if (token.IsCancellationRequested || IsDisposed)
            {
                copy.Dispose();
                return;
            }
            BeginInvoke(() =>
            {
                if (IsDisposed || token.IsCancellationRequested)
                {
                    copy.Dispose();
                    return;
                }
                _loadedImages.Add(copy);
                box.Image = copy;
                placeholder.Visible = false;
            });
        }
        catch
        {
            if (token.IsCancellationRequested || IsDisposed) return;
            try
            {
                BeginInvoke(() =>
                {
                    if (!IsDisposed) placeholder.Text = "Sem prévia";
                });
            }
            catch { }
        }
    }

    private static Button MakeButton(string text, Color back, Color fore)
    {
        var button = new Button();
        StyleButton(button, text, back, fore);
        return button;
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

    private static HttpClient CreatePreviewClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("image/*"));
        return client;
    }
}

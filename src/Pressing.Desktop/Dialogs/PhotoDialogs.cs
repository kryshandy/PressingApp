using System.Drawing.Drawing2D;
using Pressing.Client;
using Pressing.Core.Dtos;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>
/// Photos de l'état d'un article au dépôt : vignettes, ajout par sélection de fichiers ou glisser-déposer,
/// légende, agrandissement et (Manager / Admin) suppression.
/// </summary>
public sealed class PhotosDialog : DialogForm
{
    private const long MaxBytes = 5L * 1024 * 1024;
    private const int MaxPerItem = 10;

    private readonly PressingApiClient _api;
    private readonly OrderDto _order;
    private readonly OrderItemDto _item;
    private readonly InputBox _caption;
    private readonly PhotoGrid _grid = new();
    private readonly FlatButton _enlarge;
    private readonly FlatButton? _delete;

    public PhotosDialog(PressingApiClient api, OrderDto order, OrderItemDto item, bool canDelete)
        : base("Photos de l'état au dépôt",
            $"{order.TicketNumber} · {item.CategoryName}" + (string.IsNullOrWhiteSpace(item.Description) ? string.Empty : " — " + item.Description),
            760, 600)
    {
        _api = api;
        _order = order;
        _item = item;
        Primary.Text = "Ajouter des photos…";
        Primary.IconGlyph = Icons.Add;
        Secondary.Text = "Fermer";
        _enlarge = AddExtraButton("Agrandir", ButtonKind.Secondary, Icons.Search);
        if (canDelete)
        {
            _delete = AddExtraButton("Supprimer", ButtonKind.Danger, Icons.Delete);
            _delete.Click += async (_, _) => await DeleteSelectedAsync();
        }

        _caption = new InputBox { PlaceholderText = "ex. tache de vin, accroc au niveau de la manche" };
        FormGrid form = new(1);
        form.AddField("Légende des prochaines photos (facultative)", _caption, 1,
            $"JPEG, PNG ou WEBP, 5 Mo maximum, {MaxPerItem} photos par article. Glissez des fichiers dans cette fenêtre pour les ajouter.");
        Body.Controls.Add(form);
        _grid.Height = Theme.S(330);
        Body.Controls.Add(_grid);

        AllowDrop = true;
        _grid.AllowDrop = true;
        DragEnter += OnDragEnter;
        DragDrop += async (_, e) => await OnDropAsync(e);
        _grid.DragEnter += OnDragEnter;
        _grid.DragDrop += async (_, e) => await OnDropAsync(e);
        _grid.OpenRequested += (_, _) => Enlarge();
        _grid.SelectionChanged += (_, _) => UpdateButtons();

        Primary.Click += (_, _) => PickFiles();
        _enlarge.Click += (_, _) => Enlarge();
        Shown += async (_, _) => await LoadAsync();
        UpdateButtons();
    }

    /// <summary>Vrai si des photos ont été ajoutées ou supprimées (le détail de commande se recharge alors).</summary>
    public bool Changed { get; private set; }

    public int PhotoCount => _grid.Count;

    public async Task LoadAsync()
    {
        await UiRun.RunAsync(this, async () =>
        {
            List<ItemPhotoDto> photos = await _api.GetItemPhotosAsync(_order.Id, _item.Id) ?? new List<ItemPhotoDto>();
            List<PhotoTile> tiles = new();
            foreach (ItemPhotoDto dto in photos)
            {
                PhotoContent content = await _api.GetPhotoAsync(dto.Id);
                tiles.Add(new PhotoTile(dto, PhotoGrid.MakeThumbnail(content.Bytes)));
            }

            _grid.SetTiles(tiles);
        }, "Chargement des photos impossible");
        UpdateButtons();
    }

    private void PickFiles()
    {
        using OpenFileDialog dialog = new()
        {
            Title = "Choisir des photos",
            Filter = "Photos (*.jpg;*.jpeg;*.png;*.webp)|*.jpg;*.jpeg;*.png;*.webp",
            Multiselect = true
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _ = AddFilesAsync(dialog.FileNames);
        }
    }

    private static void OnDragEnter(object? sender, DragEventArgs e) =>
        e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;

    private async Task OnDropAsync(DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            await AddFilesAsync(files);
        }
    }

    /// <summary>Envoie les fichiers un par un ; un refus (format, taille, maximum atteint) est affiché sans arrêter la suite.</summary>
    public async Task AddFilesAsync(IReadOnlyList<string> paths)
    {
        string? caption = string.IsNullOrWhiteSpace(_caption.Text) ? null : _caption.Text.Trim();
        List<string> errors = new();
        foreach (string path in paths)
        {
            try
            {
                FileInfo info = new(path);
                if (!info.Exists)
                {
                    errors.Add($"{info.Name} : fichier introuvable.");
                    continue;
                }

                if (info.Length > MaxBytes)
                {
                    errors.Add($"{info.Name} : photo trop lourde (5 Mo maximum).");
                    continue;
                }

                if (_grid.Count >= MaxPerItem)
                {
                    errors.Add($"Maximum atteint : {MaxPerItem} photos par article.");
                    break;
                }

                byte[] bytes = await File.ReadAllBytesAsync(path);
                bool ok = await UiRun.RunAsync(this, async () =>
                {
                    ItemPhotoDto? dto = await _api.UploadItemPhotoAsync(_order.Id, _item.Id, bytes, info.Name, caption);
                    if (dto is not null)
                    {
                        _grid.AddTile(new PhotoTile(dto, PhotoGrid.MakeThumbnail(bytes)));
                        Changed = true;
                    }
                }, info.Name);
                if (!ok)
                {
                    errors.Add($"{info.Name} : envoi refusé.");
                }
            }
            catch (IOException ex)
            {
                errors.Add($"{Path.GetFileName(path)} : {ex.Message}");
            }
            catch (UnauthorizedAccessException)
            {
                errors.Add($"{Path.GetFileName(path)} : accès refusé.");
            }
        }

        ShowError(errors.Count == 0 ? null : string.Join(" ", errors));
        UpdateButtons();
    }

    private void Enlarge()
    {
        PhotoTile? tile = _grid.Selected;
        if (tile is null)
        {
            return;
        }

        _ = EnlargeAsync(tile);
    }

    private async Task EnlargeAsync(PhotoTile tile)
    {
        byte[]? bytes = null;
        bool ok = await UiRun.RunAsync(this, async () => bytes = (await _api.GetPhotoAsync(tile.Dto.Id)).Bytes, "Photo introuvable");
        if (!ok || bytes is null || IsDisposed)
        {
            return;
        }

        using PhotoViewerDialog viewer = new(_order.TicketNumber, tile.Dto, PhotoGrid.Decode(bytes));
        viewer.ShowDialog(this);
    }

    private async Task DeleteSelectedAsync()
    {
        PhotoTile? tile = _grid.Selected;
        if (tile is null || !AppDialogs.Confirm(this, "Supprimer la photo", "Cette photo sera supprimée définitivement.", "Supprimer", danger: true))
        {
            return;
        }

        bool ok = await UiRun.RunAsync(this, async () =>
        {
            await _api.DeletePhotoAsync(tile.Dto.Id);
            _grid.Remove(tile);
            Changed = true;
        }, "Suppression impossible");
        if (ok)
        {
            ShowError(null);
        }

        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _enlarge.Enabled = _grid.Selected is not null;
        if (_delete is not null)
        {
            _delete.Enabled = _grid.Selected is not null;
        }

        Primary.Enabled = _grid.Count < MaxPerItem;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _grid.DisposeTiles();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Vignette d'une photo (image réduite ; <c>null</c> quand le format n'est pas affichable, ex. WEBP).</summary>
public sealed class PhotoTile
{
    public PhotoTile(ItemPhotoDto dto, Bitmap? thumbnail)
    {
        Dto = dto;
        Thumbnail = thumbnail;
    }

    public ItemPhotoDto Dto { get; }

    public Bitmap? Thumbnail { get; }
}

/// <summary>Grille de vignettes dessinée à la main (thème sombre, défilement à la molette).</summary>
public sealed class PhotoGrid : Control
{
    private const int TilePx = 128;
    private const int CaptionPx = 24;
    private const int GapPx = 12;

    private readonly List<PhotoTile> _tiles = new();
    private int _selected = -1;
    private int _scroll;

    public PhotoGrid()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        BackColor = Theme.Surface;
        Font = Theme.F(8.5f);
        Margin = Padding.Empty;
        AccessibleName = "Photos de l'article";
    }

    public event EventHandler? SelectionChanged;

    public event EventHandler? OpenRequested;

    public int Count => _tiles.Count;

    public PhotoTile? Selected => _selected >= 0 && _selected < _tiles.Count ? _tiles[_selected] : null;

    public void SetTiles(IEnumerable<PhotoTile> tiles)
    {
        DisposeTiles();
        _tiles.AddRange(tiles);
        _selected = _tiles.Count > 0 ? 0 : -1;
        _scroll = 0;
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void AddTile(PhotoTile tile)
    {
        _tiles.Add(tile);
        _selected = _tiles.Count - 1;
        EnsureVisible(_selected);
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Remove(PhotoTile tile)
    {
        int index = _tiles.IndexOf(tile);
        if (index < 0)
        {
            return;
        }

        _tiles.RemoveAt(index);
        tile.Thumbnail?.Dispose();
        _selected = _tiles.Count == 0 ? -1 : Math.Min(index, _tiles.Count - 1);
        ClampScroll();
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DisposeTiles()
    {
        foreach (PhotoTile tile in _tiles)
        {
            tile.Thumbnail?.Dispose();
        }

        _tiles.Clear();
    }

    /// <summary>Vignette carrée (recadrée) d'une image ; <c>null</c> si le format n'est pas décodable par GDI+ (WEBP).</summary>
    public static Bitmap? MakeThumbnail(byte[] bytes)
    {
        using Image? source = Decode(bytes);
        if (source is null)
        {
            return null;
        }

        int px = Theme.S(TilePx);
        Bitmap thumb = new(px, px);
        using Graphics g = Graphics.FromImage(thumb);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.Clear(Theme.SurfaceAlt);
        float scale = Math.Max(px / (float)source.Width, px / (float)source.Height);
        float w = source.Width * scale;
        float h = source.Height * scale;
        g.DrawImage(source, (px - w) / 2f, (px - h) / 2f, w, h);
        return thumb;
    }

    public static Image? Decode(byte[] bytes)
    {
        try
        {
            using MemoryStream stream = new(bytes);
            using Image image = Image.FromStream(stream);
            return new Bitmap(image);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (OutOfMemoryException)
        {
            return null;
        }
    }

    private int Cell => Theme.S(TilePx) + Theme.S(CaptionPx);

    private int Columns => Math.Max(1, (Width - Theme.S(GapPx)) / (Theme.S(TilePx) + Theme.S(GapPx)));

    private Rectangle TileRect(int index)
    {
        int cols = Columns;
        int gap = Theme.S(GapPx);
        int tile = Theme.S(TilePx);
        int x = gap + index % cols * (tile + gap);
        int y = gap + index / cols * (Cell + gap) - _scroll;
        return new Rectangle(x, y, tile, tile);
    }

    private int ContentHeight => _tiles.Count == 0 ? 0 : Theme.S(GapPx) + (int)Math.Ceiling(_tiles.Count / (double)Columns) * (Cell + Theme.S(GapPx));

    private void ClampScroll() => _scroll = Math.Clamp(_scroll, 0, Math.Max(0, ContentHeight - Height));

    private void EnsureVisible(int index)
    {
        Rectangle r = TileRect(index);
        if (r.Top < 0)
        {
            _scroll += r.Top - Theme.S(GapPx);
        }
        else if (r.Top + Cell > Height)
        {
            _scroll += r.Top + Cell - Height + Theme.S(GapPx);
        }

        ClampScroll();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Theme.BackOf(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle frame = new(0, 0, Width - 1, Height - 1);
        using (GraphicsPath path = Theme.RoundedRect(frame, Theme.S(12)))
        using (SolidBrush fill = new(Theme.Surface))
        using (Pen border = new(Theme.Border))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
            g.SetClip(path);
        }

        if (_tiles.Count == 0)
        {
            TextRenderer.DrawText(g, "Aucune photo pour cet article.\nGlissez des images ici ou cliquez sur « Ajouter des photos… ».",
                Theme.F(10f), ClientRectangle, Theme.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }

        for (int i = 0; i < _tiles.Count; i++)
        {
            Rectangle r = TileRect(i);
            if (r.Bottom + Theme.S(CaptionPx) < 0 || r.Top > Height)
            {
                continue;
            }

            PhotoTile tile = _tiles[i];
            using GraphicsPath tilePath = Theme.RoundedRect(r, Theme.S(8));
            using (SolidBrush back = new(Theme.SurfaceAlt))
            {
                g.FillPath(back, tilePath);
            }

            if (tile.Thumbnail is not null)
            {
                g.SetClip(tilePath, CombineMode.Intersect);
                g.DrawImage(tile.Thumbnail, r);
                g.ResetClip();
                using GraphicsPath outer = Theme.RoundedRect(frame, Theme.S(12));
                g.SetClip(outer);
            }
            else
            {
                TextRenderer.DrawText(g, "Aperçu\nindisponible", Theme.F(8.5f), r, Theme.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            }

            using Pen pen = new(i == _selected ? Theme.Accent : Theme.Border, i == _selected ? 2.5f : 1f);
            g.DrawPath(pen, tilePath);

            string caption = string.IsNullOrWhiteSpace(tile.Dto.Caption) ? Fmt.DateTime(tile.Dto.CreatedAt) : tile.Dto.Caption!;
            TextRenderer.DrawText(g, caption, Font, new Rectangle(r.X, r.Bottom + Theme.S(3), r.Width, Theme.S(CaptionPx) - Theme.S(3)),
                string.IsNullOrWhiteSpace(tile.Dto.Caption) ? Theme.TextFaint : Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
    }

    private int HitTest(Point p)
    {
        for (int i = 0; i < _tiles.Count; i++)
        {
            Rectangle r = TileRect(i);
            r.Height = Cell;
            if (r.Contains(p))
            {
                return i;
            }
        }

        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        int index = HitTest(e.Location);
        if (index >= 0 && index != _selected)
        {
            _selected = index;
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (HitTest(e.Location) >= 0)
        {
            OpenRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _scroll -= Math.Sign(e.Delta) * Cell / 2;
        ClampScroll();
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_tiles.Count == 0)
        {
            return;
        }

        int cols = Columns;
        int next = e.KeyCode switch
        {
            Keys.Left => _selected - 1,
            Keys.Right => _selected + 1,
            Keys.Up => _selected - cols,
            Keys.Down => _selected + cols,
            _ => _selected
        };
        if (e.KeyCode == Keys.Enter)
        {
            OpenRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (next != _selected && next >= 0 && next < _tiles.Count)
        {
            _selected = next;
            EnsureVisible(next);
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ClampScroll();
    }
}

/// <summary>Agrandissement d'une photo (ajustée à la fenêtre).</summary>
public sealed class PhotoViewerDialog : DialogForm
{
    private readonly Image? _image;

    public PhotoViewerDialog(string ticket, ItemPhotoDto photo, Image? image)
        : base("Photo de l'état au dépôt",
            $"{ticket} · " + (string.IsNullOrWhiteSpace(photo.Caption) ? Fmt.DateTime(photo.CreatedAt) : photo.Caption), 760, 600)
    {
        _image = image;
        Primary.Visible = false;
        Secondary.Text = "Fermer";
        AcceptButton = Secondary;
        Body.Controls.Add(new ImageView(image) { Height = Theme.S(440) });
        string who = string.IsNullOrWhiteSpace(photo.TakenByName) ? string.Empty : $" par {photo.TakenByName}";
        Body.Controls.Add(new TextLabel
        {
            Text = $"Prise le {Fmt.DateTime(photo.CreatedAt)}{who} · {photo.SizeBytes / 1024:N0} Ko",
            ForeColor = Theme.TextMuted,
            Font = Theme.F(9f),
            AutoSize = true
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _image?.Dispose();
        }

        base.Dispose(disposing);
    }

    private sealed class ImageView : Control
    {
        private readonly Image? _image;

        public ImageView(Image? image)
        {
            _image = image;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.SurfaceAlt;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.BackOf(this));
            Rectangle frame = new(0, 0, Width - 1, Height - 1);
            using GraphicsPath path = Theme.RoundedRect(frame, Theme.S(12));
            using SolidBrush back = new(Theme.SurfaceAlt);
            using Pen border = new(Theme.Border);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillPath(back, path);
            g.DrawPath(border, path);
            if (_image is null)
            {
                TextRenderer.DrawText(g, "Aperçu indisponible pour ce format (WEBP).", Theme.F(10f), ClientRectangle, Theme.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            g.SetClip(path);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            Rectangle area = Rectangle.Inflate(ClientRectangle, -Theme.S(8), -Theme.S(8));
            float scale = Math.Min(area.Width / (float)_image.Width, area.Height / (float)_image.Height);
            scale = Math.Min(scale, 1f);
            float w = _image.Width * scale;
            float h = _image.Height * scale;
            g.DrawImage(_image, area.X + (area.Width - w) / 2f, area.Y + (area.Height - h) / 2f, w, h);
        }
    }
}

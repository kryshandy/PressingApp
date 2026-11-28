using System.Drawing.Drawing2D;
using Pressing.Client;
using Pressing.Core.Hosting;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>Configuration du poste : serveur du pressing, ou poste qui se connecte à un serveur (adresse + port).</summary>
public sealed class StationConfigDialog : DialogForm
{
    private readonly StationModeChoice _choice = new();
    private readonly InputBox _host = new() { PlaceholderText = "ex. 192.168.1.20 ou CAISSE-PC" };
    private readonly InputBox _port = new() { PlaceholderText = "5180", Text = StationConfig.DefaultPort.ToString() };
    private readonly FlatButton _test = new() { Text = "Tester la connexion", Kind = ButtonKind.Secondary, Height = Theme.S(40) };
    private readonly TextLabel _result = new() { Wrap = true, Font = Theme.F(9.5f), ForeColor = Theme.TextMuted };
    private readonly FormGrid _grid = new(2);

    public StationConfigDialog(StationConfig? current, string? envOverrideUrl = null)
        : base("Configuration du poste", "Indiquez le rôle de cet ordinateur dans le pressing.", 560, 560)
    {
        Primary.Text = "Enregistrer et continuer";
        Primary.IconGlyph = Icons.Save;

        bool server = current is null || current.Mode == StationMode.Server;
        _choice.ServerSelected = server;
        if (current is { Mode: StationMode.Client })
        {
            _host.Text = current.Host;
            _port.Text = current.Port.ToString();
        }

        _grid.AddField("Adresse IP ou nom du serveur *", _host);
        _grid.AddField("Port de l'API", _port);

        // Le corps empile les blocs du dernier ajouté (en haut) au premier : on ajoute donc de bas en haut.
        if (!string.IsNullOrWhiteSpace(envOverrideUrl))
        {
            Body.Controls.Add(new TextLabel
            {
                Wrap = true,
                Font = Theme.F(9.5f),
                ForeColor = Theme.Amber,
                Text = $"Le fichier .env impose l'adresse {envOverrideUrl} (PRESSING_PUBLIC_API_URL) : elle reste prioritaire pour la connexion. Retirez cette ligne du .env pour utiliser ce choix."
            });
        }

        Body.Controls.Add(_result);
        Body.Controls.Add(_test);
        Body.Controls.Add(_grid);
        Body.Controls.Add(_choice);

        _choice.SelectionChanged += (_, _) => ApplyMode();
        _test.Click += async (_, _) => await TestAsync();
        Primary.Click += (_, _) => Submit();
        ApplyMode();
    }

    public StationConfig? Result { get; private set; }

    private void ApplyMode()
    {
        bool client = !_choice.ServerSelected;
        _host.Enabled = client;
        _port.Enabled = client;
        _test.Enabled = client;
        _result.Text = client
            ? string.Empty
            : "Au lancement, ce poste démarre l'API et le site (et ngrok si NGROK_ENABLED=true dans le .env) puis s'y connecte.";
        _result.ForeColor = Theme.TextMuted;
        ShowError(null);
    }

    private async Task TestAsync()
    {
        string? error = StationInput.Validate(_host.Text, _port.Text);
        if (error is not null)
        {
            _result.ForeColor = Theme.Red;
            _result.Text = error;
            return;
        }

        string url = $"http://{_host.Text.Trim()}:{_port.Text.Trim()}";
        _result.ForeColor = Theme.TextMuted;
        _result.Text = "Test en cours…";
        _test.Enabled = false;
        try
        {
            using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(5), BaseAddress = new Uri(url + "/") };
            using PressingApiClient api = new(http);
            var health = await api.GetHealthAsync();
            if (IsDisposed)
            {
                return;
            }

            _result.ForeColor = Theme.Green;
            _result.Text = $"Serveur joint : {health?.ShopName ?? "Pressing Éclat"} · version {health?.Version}.";
        }
        catch (Exception ex)
        {
            if (IsDisposed)
            {
                return;
            }

            _result.ForeColor = Theme.Red;
            _result.Text = ex is ApiException api && !string.IsNullOrWhiteSpace(api.Message)
                ? api.Message
                : $"Aucune réponse de {url}. Vérifiez l'adresse, que le serveur est allumé et que le pare-feu autorise le port.";
        }
        finally
        {
            if (!IsDisposed)
            {
                _test.Enabled = !_choice.ServerSelected;
            }
        }
    }

    private void Submit()
    {
        if (_choice.ServerSelected)
        {
            Result = StationConfig.ServerStation(StationConfig.DefaultPort);
            DialogResult = DialogResult.OK;
            return;
        }

        string? error = StationInput.Validate(_host.Text, _port.Text);
        if (error is not null)
        {
            ShowError(error);
            _host.Focus();
            return;
        }

        Result = new StationConfig(StationMode.Client, _host.Text.Trim(), int.Parse(_port.Text.Trim()));
        DialogResult = DialogResult.OK;
    }
}

/// <summary>Deux grandes options exclusives (serveur / poste client), dessinées au thème.</summary>
public sealed class StationModeChoice : Control
{
    private bool _server = true;

    public StationModeChoice()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
                 | ControlStyles.Selectable, true);
        Height = Theme.S(212);
        TabStop = true;
        AccessibleRole = AccessibleRole.RadioButton;
        AccessibleName = "Rôle de ce poste";
        Cursor = Cursors.Hand;
    }

    public event EventHandler? SelectionChanged;

    public bool ServerSelected
    {
        get => _server;
        set
        {
            if (_server != value)
            {
                _server = value;
                Invalidate();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private Rectangle CardRect(int index)
    {
        int gap = Theme.S(12);
        int height = (Height - gap) / 2;
        return new Rectangle(0, index * (height + gap), Width - 1, height - 1);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        Focus();
        ServerSelected = CardRect(0).Contains(e.Location);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Up)
        {
            ServerSelected = true;
        }
        else if (e.KeyCode == Keys.Down)
        {
            ServerSelected = false;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Theme.BackOf(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        DrawCard(g, CardRect(0), _server, "Ce poste est le serveur du pressing",
            "Il démarre l'API, le site web et, si activé, ngrok. Les autres postes se connectent à lui.");
        DrawCard(g, CardRect(1), !_server, "Se connecter au serveur",
            "Ce poste du comptoir utilise le serveur d'un autre ordinateur : saisissez son adresse ci-dessous.");
    }

    private void DrawCard(Graphics g, Rectangle rect, bool selected, string title, string description)
    {
        using GraphicsPath path = Theme.RoundedRect(rect, Theme.S(10));
        using SolidBrush fill = new(selected ? Theme.Mix(Theme.Surface, Theme.Accent, 0.10f) : Theme.SurfaceAlt);
        g.FillPath(fill, path);
        using Pen border = new(selected ? Theme.Accent : Theme.Border, selected ? 1.6f : 1f);
        g.DrawPath(border, path);

        int dot = Theme.S(18);
        Rectangle radio = new(rect.X + Theme.S(18), rect.Y + Theme.S(20), dot, dot);
        using Pen ring = new(selected ? Theme.Accent : Theme.TextFaint, 1.6f);
        g.DrawEllipse(ring, radio);
        if (selected)
        {
            using SolidBrush core = new(Theme.Accent);
            int inset = Theme.S(4);
            g.FillEllipse(core, radio.X + inset, radio.Y + inset, dot - 2 * inset, dot - 2 * inset);
        }

        int textX = radio.Right + Theme.S(14);
        int width = rect.Right - textX - Theme.S(16);
        TextRenderer.DrawText(g, title, Theme.F(10.5f, FontStyle.Bold), new Rectangle(textX, rect.Y + Theme.S(16), width, Theme.S(26)),
            Theme.TitleText, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, description, Theme.F(9.5f), new Rectangle(textX, rect.Y + Theme.S(46), width, rect.Height - Theme.S(54)),
            Theme.TextMuted, TextFormatFlags.NoPadding | TextFormatFlags.WordBreak);
    }
}

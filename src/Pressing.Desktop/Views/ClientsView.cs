using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Desktop.Dialogs;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

/// <summary>Liste paginée des clients avec recherche.</summary>
public sealed class ClientsView : BaseView
{
    private const int PageSize = 25;

    private readonly InputBox _search = new() { IconGlyph = Icons.Search, PlaceholderText = "Filtrer les clients : nom, téléphone ou e-mail…" };
    private readonly ToggleBox _inactive = new() { Text = "Inclure les clients inactifs" };
    private readonly GridCard _card = new("Aucun client ne correspond à cette recherche.");
    private readonly PagerBar _pager = new();
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 400 };
    private int _page = 1;
    private int _version;
    private bool _suspend;

    public ClientsView(IAppHost host) : base(host)
    {
        PageHeader header = new("Clients", "Fichier client, historique et accès web");
        header.AddAction("Actualiser", ButtonKind.Secondary, Icons.Refresh, async (_, _) => await RunAsync(RefreshAsync));
        if (Session.IsManagerOrAdmin)
        {
            header.AddAction("Importer (Excel/CSV)", ButtonKind.Secondary, Icons.Inbox, async (_, _) => await ImportAsync());
        }
        header.AddAction("Nouveau client", ButtonKind.Primary, Icons.Add, async (_, _) => await CreateAsync());

        GridRow filters = new GridRow().Add(_search, 6);

        ThemedGrid grid = _card.Grid;
        grid.AddText("name", "CLIENT", nameof(ClientRow.Name), 45, minWidth: 150);
        grid.AddText("phone", "TÉLÉPHONE", nameof(ClientRow.Phone), fixedWidth: 184);
        grid.AddText("email", "E-MAIL", nameof(ClientRow.Email), 55, minWidth: 160);
        grid.AddText("orders", "COMMANDES", nameof(ClientRow.Orders), right: true, fixedWidth: 116);
        grid.AddText("points", "POINTS", nameof(ClientRow.Points), right: true, fixedWidth: 92);
        grid.AddText("balance", "SOLDE DÛ", nameof(ClientRow.Balance), right: true, fixedWidth: 116);
        grid.AddPill("status", "STATUT", fixedWidth: 128);
        grid.CellDoubleClick += (_, e) => OpenRow(e.RowIndex);
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                OpenRow(grid.CurrentRow?.Index ?? -1);
                e.Handled = true;
            }
        };

        TitledCard list = new("Fichier client", _card, "Double-clic ou Entrée pour ouvrir la fiche", flushContent: true);
        list.AddAction(_inactive);
        SetPage(header, new VStack(16).Add(list, StackSize.Fill).Add(_pager), toolbar: filters);

        _pager.PageRequested += async (_, page) =>
        {
            _page = page;
            await RunAsync(QueryAsync);
        };
        _debounce.Tick += async (_, _) =>
        {
            _debounce.Stop();
            _page = 1;
            await RunAsync(QueryAsync);
        };
        _search.TextChanged += (_, _) =>
        {
            if (!_suspend)
            {
                _debounce.Stop();
                _debounce.Start();
            }
        };
        _inactive.CheckedChanged += async (_, _) =>
        {
            _page = 1;
            await RunAsync(QueryAsync);
        };
    }

    public override string Title => "Clients";

    private bool _createAfterLoad;

    public override void ApplyParameter(object? parameter)
    {
        if (parameter is VoiceCreateRequest)
        {
            // Écran déjà affiché : création immédiate ; sinon après le premier chargement.
            if (IsHandleCreated) BeginInvoke(async () => await CreateAsync());
            else _createAfterLoad = true;
            return;
        }

        if (parameter is string text)
        {
            _suspend = true;
            _search.Text = text;
            _suspend = false;
        }
    }

    public override async Task LoadAsync()
    {
        await QueryAsync();
        if (_createAfterLoad && Alive)
        {
            _createAfterLoad = false;
            BeginInvoke(async () => await CreateAsync());
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _debounce.Dispose();
        }

        base.Dispose(disposing);
    }

    private void OpenRow(int rowIndex)
    {
        ThemedGrid grid = _card.Grid;
        if (rowIndex >= 0 && rowIndex < grid.Rows.Count && grid.Rows[rowIndex].DataBoundItem is ClientRow row)
        {
            Host.OpenClient(row.Id);
        }
    }

    private async Task CreateAsync()
    {
        using ClientEditDialog dialog = new(Api);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK && dialog.Result is { } created)
        {
            Host.Toast($"Client « {created.FullName} » créé.");
            Host.OpenClient(created.Id);
        }

        await Task.CompletedTask;
    }

    private async Task QueryAsync()
    {
        int version = ++_version;
        PagedResult<ClientDto>? result = await Api.SearchClientsAsync(
            string.IsNullOrWhiteSpace(_search.Text) ? null : _search.Text.Trim(), _page, PageSize, _inactive.Checked);
        if (!Alive || version != _version || result is null)
        {
            return;
        }

        _card.Grid.SetRows(result.Items.Select(c => new ClientRow(c)).ToList());
        _card.UpdateEmpty();
        _pager.Update(result.Page, result.TotalPages, result.Total, "client");
    }

    /// <summary>
    /// Import d'un fichier CSV (enregistré depuis Excel) : simulation, confirmation, puis import réel.
    /// Les clients importés ne reçoivent aucun rappel tant qu'ils n'ont pas donné leur consentement.
    /// </summary>
    private async Task ImportAsync()
    {
        using OpenFileDialog dialog = new()
        {
            Title = "Choisir le fichier de clients (CSV)",
            Filter = "Fichier CSV (*.csv;*.txt)|*.csv;*.txt|Tous les fichiers (*.*)|*.*"
        };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        if (new FileInfo(dialog.FileName).Length > Pressing.Core.Services.ClientImportService.MaxLength)
        {
            AppDialogs.Error(this, "Fichier trop volumineux (2 Mo au plus) : découpez-le en plusieurs fichiers.");
            return;
        }

        string csv = ReadCsv(dialog.FileName);
        await RunAsync(async () =>
        {
            var simulation = await Api.ImportClientsAsync(csv, dryRun: true);
            if (simulation is null || !Alive) return;
            string details = string.Join(Environment.NewLine, simulation.Lines.Where(l => l.Status != "ok").Take(8)
                .Select(l => $"Ligne {l.Line} · {l.Name} : {l.Message}"));
            string blank = Environment.NewLine + Environment.NewLine;
            string message = $"{simulation.Created} client(s) à créer, {simulation.Duplicates} doublon(s) ignoré(s), {simulation.Errors} ligne(s) en erreur." +
                             (details.Length > 0 ? blank + details : string.Empty) +
                             blank + "Les clients importés ne recevront de rappels qu'après avoir donné leur consentement.";
            if (simulation.Created == 0)
            {
                AppDialogs.Info(this, "Rien à importer", message, MessageKind.Warning);
                return;
            }

            if (!AppDialogs.Confirm(this, "Importer les clients", message, $"Importer {simulation.Created} client(s)")) return;
            var result = await Api.ImportClientsAsync(csv, dryRun: false);
            Host.Toast($"{result?.Created ?? 0} client(s) importé(s).");
            await RefreshAsync();
        });
    }

    /// <summary>Excel enregistre souvent en Windows-1252 : on lit en UTF-8 et on bascule si des caractères sont invalides.</summary>
    private static string ReadCsv(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        string utf8 = new System.Text.UTF8Encoding(false, false).GetString(bytes);
        if (!utf8.Contains('�')) return utf8;
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        return System.Text.Encoding.GetEncoding(1252).GetString(bytes);
    }
}

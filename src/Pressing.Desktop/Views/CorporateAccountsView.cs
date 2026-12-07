using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Desktop.Dialogs;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

/// <summary>
/// Comptes entreprises : liste des comptes et de leur encours, puis, pour le compte sélectionné, ses factures
/// (PDF, encaissement, annulation), ses dépôts non encore facturés et ses clients rattachés.
/// </summary>
public sealed class CorporateAccountsView : BaseView
{
    private sealed class AccountRow(CorporateAccountDto a) : IPillRow, ITintRow
    {
        public CorporateAccountDto Source { get; } = a;
        public string Name { get; } = a.Name;
        public string Terms { get; } = (a.DiscountPercent > 0 ? $"−{a.DiscountPercent:0.##} % · " : string.Empty) +
                                       (a.PaymentTermsDays > 0 ? $"{a.PaymentTermsDays} j" : "à réception");
        public string Outstanding { get; } = Fmt.Money(a.Outstanding);
        public string Unbilled { get; } = a.Unbilled > 0 ? Fmt.Money(a.Unbilled) : "—";
        public string Limit { get; } = a.CreditLimit > 0 ? Fmt.Money(a.CreditLimit) : "Sans plafond";
        public string Clients { get; } = a.ClientCount.ToString();

        public (string Text, Color Color)? GetPill(string columnName) => columnName != "state" ? null
            : !Source.IsActive ? ("Suspendu", Theme.Slate)
            : Source.Overdue > 0 ? ("Échu " + Fmt.Money(Source.Overdue), Theme.Red)
            : Source.CreditLimit > 0 && Source.Outstanding >= Source.CreditLimit ? ("Plafond atteint", Theme.Amber)
            : ("À jour", Theme.Green);

        public Color? GetTint(string columnName) => !Source.IsActive ? Theme.TextFaint : columnName == "outstanding" && Source.Outstanding > 0 ? Theme.Amber : null;
    }

    private sealed class InvoiceRow(CorporateInvoiceDto i) : IPillRow
    {
        public CorporateInvoiceDto Source { get; } = i;
        public string Number { get; } = i.Number;
        public string Period { get; } = $"{Fmt.Date(i.PeriodStart)} → {Fmt.Date(i.PeriodEnd)}";
        public string Due { get; } = Fmt.Date(i.DueDate);
        public string Total { get; } = Fmt.Money(i.Total);
        public string Balance { get; } = i.Balance > 0 ? Fmt.Money(i.Balance) : "—";

        public (string Text, Color Color)? GetPill(string columnName) => columnName != "status" ? null
            : Source.IsOverdue ? ("Échue", Theme.Red)
            : Source.Status switch
            {
                CorporateInvoiceStatus.Paid => (Source.StatusLabel, Theme.Green),
                CorporateInvoiceStatus.Cancelled => (Source.StatusLabel, Theme.Slate),
                _ => ("À régler", Theme.Amber)
            };
    }

    private sealed class LineRow(CorporateOrderLineDto o)
    {
        public CorporateOrderLineDto Source { get; } = o;
        public string Ticket { get; } = o.TicketNumber;
        public string Date { get; } = Fmt.Date(o.CreatedAt);
        public string Client { get; } = o.ClientName;
        public string Total { get; } = Fmt.Money(o.Total);
        public string Balance { get; } = Fmt.Money(o.Balance);
    }

    private readonly StatCard _outstanding = new("Encours total", "—", Theme.Amber, "Dépôts sur compte non réglés");
    private readonly StatCard _overdue = new("Factures échues", "—", Theme.Red, "Reste dû après l'échéance");
    private readonly StatCard _unbilled = new("À facturer", "—", Theme.Blue, "Dépôts sans facture");
    private readonly StatCard _count = new("Comptes actifs", "—", Theme.Accent, "Entreprises clientes");
    private readonly GridCard _accounts = new("Aucun compte entreprise. Créez le premier avec « Nouveau compte ».");
    private readonly GridCard _invoices = new("Aucune facture pour ce compte.");
    private readonly GridCard _unbilledGrid = new("Aucun dépôt à facturer.");
    private readonly InfoList _clients = new();
    private readonly TitledCard _invoicesCard;
    private readonly TitledCard _unbilledCard;
    private readonly FlatButton _edit = new() { Text = "Modifier", Kind = ButtonKind.Secondary, IconGlyph = Icons.Edit, Enabled = false };
    private readonly FlatButton _invoice = new() { Text = "Facturer", Kind = ButtonKind.Secondary, IconGlyph = Icons.Pdf, Enabled = false };
    private readonly FlatButton _pdf = new() { Text = "PDF", Kind = ButtonKind.Secondary, IconGlyph = Icons.Print, Enabled = false };
    private readonly FlatButton _pay = new() { Text = "Encaisser", Kind = ButtonKind.Secondary, IconGlyph = Icons.Money, Enabled = false };
    private readonly FlatButton _cancel = new() { Text = "Annuler", Kind = ButtonKind.Secondary, IconGlyph = Icons.Cancel, Enabled = false };
    private CorporateStatementDto? _statement;
    private int? _selectedId;

    public CorporateAccountsView(IAppHost host) : base(host)
    {
        PageHeader header = new("Comptes entreprises", "Hôtels, restaurants, cliniques : dépôts sur compte, remise négociée et facture mensuelle");
        header.AddAction("Actualiser", ButtonKind.Secondary, Icons.Refresh, async (_, _) => await RunAsync(LoadAsync));
        header.AddAction("Nouveau compte", ButtonKind.Primary, Icons.Add, async (_, _) => await EditAsync(null));

        ThemedGrid grid = _accounts.Grid;
        grid.AddText("name", "COMPTE", nameof(AccountRow.Name), 40, minWidth: 180);
        grid.AddText("terms", "CONDITIONS", nameof(AccountRow.Terms), 20, minWidth: 130);
        grid.AddText("clients", "CLIENTS", nameof(AccountRow.Clients), right: true, fixedWidth: 88);
        grid.AddText("outstanding", "ENCOURS", nameof(AccountRow.Outstanding), right: true, fixedWidth: 124);
        grid.AddText("unbilled", "À FACTURER", nameof(AccountRow.Unbilled), right: true, fixedWidth: 124);
        grid.AddText("limit", "PLAFOND", nameof(AccountRow.Limit), right: true, fixedWidth: 124);
        grid.AddPill("state", "", fixedWidth: 150);
        grid.SetOptional("limit", "terms", "clients");
        grid.SelectionChanged += async (_, _) => await SelectAccountAsync();
        grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await EditAsync(grid.SelectedItem<AccountRow>()?.Source); };
        _accounts.AutoHeightRows = 3;
        _accounts.MaxRows = 8;

        TitledCard accountsCard = new("Comptes", _accounts, "Sélectionnez un compte pour voir ses factures · double-clic : modifier", flushContent: true);
        accountsCard.AddAction(_edit);
        accountsCard.AddAction(_invoice);
        _edit.Click += async (_, _) => await EditAsync(_accounts.Grid.SelectedItem<AccountRow>()?.Source);
        _invoice.Click += async (_, _) => await InvoiceAsync();

        ThemedGrid inv = _invoices.Grid;
        inv.AddText("number", "FACTURE", nameof(InvoiceRow.Number), 30, minWidth: 130);
        inv.AddText("period", "PÉRIODE", nameof(InvoiceRow.Period), 40, minWidth: 180);
        inv.AddText("due", "ÉCHÉANCE", nameof(InvoiceRow.Due), fixedWidth: 112);
        inv.AddText("total", "FACTURÉ", nameof(InvoiceRow.Total), right: true, fixedWidth: 120);
        inv.AddText("balance", "RESTE", nameof(InvoiceRow.Balance), right: true, fixedWidth: 120);
        inv.AddPill("status", "", fixedWidth: 120);
        inv.SetOptional("period");
        inv.SelectionChanged += (_, _) => UpdateInvoiceActions();
        _invoices.AutoHeightRows = 3;
        _invoices.MaxRows = 8;
        _invoicesCard = new TitledCard("Factures", _invoices, null, flushContent: true);
        _invoicesCard.AddAction(_cancel);
        _invoicesCard.AddAction(_pdf);
        _invoicesCard.AddAction(_pay);
        _pdf.Click += async (_, _) => await PdfAsync();
        _pay.Click += async (_, _) => await PayAsync();
        _cancel.Click += async (_, _) => await CancelAsync();

        ThemedGrid lines = _unbilledGrid.Grid;
        lines.AddText("ticket", "TICKET", nameof(LineRow.Ticket), 40, minWidth: 140);
        lines.AddText("date", "DATE", nameof(LineRow.Date), fixedWidth: 112);
        lines.AddText("client", "DÉPOSÉ PAR", nameof(LineRow.Client), 60, minWidth: 140);
        lines.AddText("balance", "RESTE", nameof(LineRow.Balance), right: true, fixedWidth: 120);
        lines.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && lines.Rows[e.RowIndex].DataBoundItem is LineRow row) Host.OpenOrder(row.Source.OrderId);
        };
        _unbilledGrid.AutoHeightRows = 3;
        _unbilledGrid.MaxRows = 8;
        _unbilledCard = new TitledCard("Dépôts à facturer", _unbilledGrid, "Double-clic pour ouvrir la commande", flushContent: true);

        VStack page = new VStack()
            .Add(new GridRow().Add(_outstanding, 3).Add(_overdue, 3).Add(_unbilled, 3).Add(_count, 3))
            .Add(accountsCard)
            .Add(new GridRow { StackBelow = 1100 }.Add(_invoicesCard, 8).Add(new TitledCard("Clients rattachés", _clients,
                "Rattachez un client depuis sa fiche (« Compte entreprise »)", false, true), 4))
            .Add(_unbilledCard);
        SetPage(header, page, scroll: true);
    }

    public override string Title => "Comptes entreprises";

    public override async Task LoadAsync()
    {
        List<CorporateAccountDto>? accounts = await Api.GetCorporateAccountsAsync(includeInactive: true);
        if (!Alive) return;
        List<CorporateAccountDto> list = accounts ?? [];
        _outstanding.Set(Fmt.Money(list.Sum(a => a.Outstanding)));
        _overdue.Set(Fmt.Money(list.Sum(a => a.Overdue)), list.Count(a => a.Overdue > 0) + " compte(s) en retard");
        _unbilled.Set(Fmt.Money(list.Sum(a => a.Unbilled)));
        _count.Set(list.Count(a => a.IsActive).ToString(), $"{list.Sum(a => a.ClientCount)} client(s) rattaché(s)");

        int? keep = _selectedId;
        _accounts.Grid.SetRows(list.Select(a => new AccountRow(a)).ToList());
        _accounts.UpdateEmpty();
        if (keep is int id)
        {
            foreach (DataGridViewRow row in _accounts.Grid.Rows)
            {
                if (row.DataBoundItem is AccountRow r && r.Source.Id == id)
                {
                    _accounts.Grid.CurrentCell = row.Cells[0];
                    break;
                }
            }
        }

        await SelectAccountAsync(force: true);
    }

    private async Task SelectAccountAsync(bool force = false)
    {
        CorporateAccountDto? account = _accounts.Grid.SelectedItem<AccountRow>()?.Source;
        _edit.Enabled = account is not null;
        _invoice.Enabled = account is { Unbilled: > 0 };
        if (account is null)
        {
            _selectedId = null;
            _statement = null;
            BindStatement();
            return;
        }

        if (!force && _selectedId == account.Id && _statement is not null) return;
        _selectedId = account.Id;
        CorporateStatementDto? statement = null;
        await RunAsync(async () => statement = await Api.GetCorporateStatementAsync(account.Id), "Relevé du compte");
        if (!Alive || _selectedId != account.Id) return;
        _statement = statement;
        BindStatement();
    }

    private void BindStatement()
    {
        CorporateStatementDto? s = _statement;
        _invoicesCard.TitleText = s is null ? "Factures" : $"Factures · {s.Account.Name}";
        _invoices.Grid.SetRows((s?.Invoices ?? []).Select(i => new InvoiceRow(i)).ToList());
        _invoices.UpdateEmpty();
        _unbilledGrid.Grid.SetRows((s?.UnbilledOrders ?? []).Select(o => new LineRow(o)).ToList());
        _unbilledGrid.UpdateEmpty();
        _clients.Clear();
        if (s is null || s.Clients.Count == 0) _clients.Add("Aucun client rattaché", "—");
        foreach (CorporateClientDto c in s?.Clients ?? [])
        {
            _clients.Add(c.FullName, c.Phone);
        }

        _clients.RequestPageLayout();
        UpdateInvoiceActions();
    }

    private void UpdateInvoiceActions()
    {
        CorporateInvoiceDto? invoice = _invoices.Grid.SelectedItem<InvoiceRow>()?.Source;
        _pdf.Enabled = invoice is not null;
        _pay.Enabled = invoice is { Status: CorporateInvoiceStatus.Issued, Balance: > 0 };
        _cancel.Enabled = invoice is { Status: CorporateInvoiceStatus.Issued } && invoice.Balance >= invoice.Total;
    }

    private async Task EditAsync(CorporateAccountDto? account)
    {
        using CorporateAccountDialog dialog = new(Api, account);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Host.Toast(account is null ? "Compte entreprise créé." : "Compte entreprise enregistré.");
            _selectedId = dialog.Result?.Id ?? _selectedId;
            await RunAsync(LoadAsync);
        }
    }

    private async Task InvoiceAsync()
    {
        CorporateAccountDto? account = _accounts.Grid.SelectedItem<AccountRow>()?.Source;
        if (account is null) return;
        using CorporateInvoiceDialog dialog = new(Api, account);
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK || dialog.Result is null) return;
        Host.Toast($"Facture {dialog.Result.Number} émise : {Fmt.Money(dialog.Result.Total)}.");
        await RunAsync(LoadAsync);
        await OpenPdfAsync(dialog.Result);
    }

    private async Task PdfAsync()
    {
        CorporateInvoiceDto? invoice = _invoices.Grid.SelectedItem<InvoiceRow>()?.Source;
        if (invoice is not null) await OpenPdfAsync(invoice);
    }

    private Task OpenPdfAsync(CorporateInvoiceDto invoice) =>
        RunAsync(async () => await PdfFiles.OpenAsync(await Api.GetCorporateInvoicePdfAsync(invoice.Id), $"facture-{invoice.Number}.pdf"),
            "Ouverture de la facture");

    private async Task PayAsync()
    {
        CorporateInvoiceDto? invoice = _invoices.Grid.SelectedItem<InvoiceRow>()?.Source;
        if (invoice is null) return;
        using CorporatePaymentDialog dialog = new(Api, invoice);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Host.Toast($"Règlement de la facture {invoice.Number} enregistré.");
            await RunAsync(LoadAsync);
        }
    }

    private async Task CancelAsync()
    {
        CorporateInvoiceDto? invoice = _invoices.Grid.SelectedItem<InvoiceRow>()?.Source;
        if (invoice is null) return;
        if (!AppDialogs.Confirm(this, "Annuler la facture",
                $"Annuler la facture {invoice.Number} ({Fmt.Money(invoice.Total)}) ? Ses dépôts redeviendront « à facturer ».", "Annuler la facture", danger: true))
            return;
        await RunAsync(async () =>
        {
            await Api.CancelCorporateInvoiceAsync(invoice.Id);
            Host.Toast($"Facture {invoice.Number} annulée.");
            await LoadAsync();
        });
    }
}

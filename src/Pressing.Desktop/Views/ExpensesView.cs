using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Desktop.Dialogs;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

/// <summary>
/// Dépenses du pressing : saisie (tout le personnel, pour les sorties de caisse), liste des 30 derniers jours et,
/// pour les managers, résultat du mois (encaissé − dépensé) avec la répartition par catégorie.
/// </summary>
public sealed class ExpensesView : BaseView
{
    private sealed class ExpenseRow(ExpenseDto e) : IPillRow
    {
        public ExpenseDto Source { get; } = e;
        public string Date { get; } = Fmt.Date(e.Date);
        public string Category { get; } = e.Category;
        public string Label { get; } = string.IsNullOrWhiteSpace(e.Supplier) ? e.Label : $"{e.Label} · {e.Supplier}";
        public string Amount { get; } = Fmt.Money(e.Amount);
        public string Method { get; } = e.Method.Label();
        public string By { get; } = e.CreatedBy;

        public (string Text, Color Color)? GetPill(string columnName) =>
            columnName == "till" ? (Source.FromTill ? ("Caisse", Theme.Amber) : ("Hors caisse", Theme.Slate)) : null;
    }

    private readonly StatCard _revenue = new("Encaissé ce mois", "—", Theme.Blue, "Paiements nets des remboursements");
    private readonly StatCard _spent = new("Dépensé ce mois", "—", Theme.Amber, "Toutes catégories");
    private readonly StatCard _result = new("Résultat du mois", "—", Theme.Accent, "Encaissé − dépensé");
    private readonly InfoList _byCategory = new();
    private readonly GridCard _card = new("Aucune dépense sur les 30 derniers jours. Enregistrez la première avec « Nouvelle dépense ».");
    private readonly FlatButton _delete = new() { Text = "Supprimer", Kind = ButtonKind.Secondary, IconGlyph = Icons.Delete, Enabled = false };
    private readonly bool _manager;

    public ExpensesView(IAppHost host) : base(host)
    {
        _manager = Session.IsManagerOrAdmin;
        PageHeader header = new("Dépenses", "Achats, charges et sorties de caisse : suivez ce que coûte le pressing");
        header.AddAction("Actualiser", ButtonKind.Secondary, Icons.Refresh, async (_, _) => await RunAsync(LoadAsync));
        header.AddAction("Nouvelle dépense", ButtonKind.Primary, Icons.Add, async (_, _) => await CreateAsync());

        ThemedGrid grid = _card.Grid;
        grid.AddText("date", "DATE", nameof(ExpenseRow.Date), fixedWidth: 110);
        grid.AddText("category", "CATÉGORIE", nameof(ExpenseRow.Category), 30, minWidth: 150);
        grid.AddText("label", "LIBELLÉ", nameof(ExpenseRow.Label), 70, minWidth: 180);
        grid.AddText("amount", "MONTANT", nameof(ExpenseRow.Amount), right: true, fixedWidth: 120);
        grid.AddText("method", "MODE", nameof(ExpenseRow.Method), fixedWidth: 120);
        grid.AddPill("till", "TIROIR", fixedWidth: 112);
        grid.AddText("by", "PAR", nameof(ExpenseRow.By), fixedWidth: 140);
        grid.SetOptional("by", "method");
        grid.SelectionChanged += (_, _) => _delete.Enabled = _manager && grid.SelectedItem<ExpenseRow>() is not null;

        TitledCard list = new("30 derniers jours", _card,
            "Une dépense « Caisse » a été payée avec les espèces du tiroir : elle est déduite à la clôture du jour.", flushContent: true);
        if (_manager) list.AddAction(_delete);
        _delete.Click += async (_, _) => await DeleteAsync();

        VStack page = new();
        if (_manager)
        {
            page.Add(new GridRow().Add(_revenue, 4).Add(_spent, 4).Add(_result, 4))
                .Add(new GridRow().Add(list, 8).Add(new TitledCard("Par catégorie", _byCategory, "Mois en cours", false, true), 4));
        }
        else
        {
            page.Add(list);
        }

        SetPage(header, page, scroll: true);
    }

    public override string Title => "Dépenses";

    private bool _createAfterLoad;

    public override void ApplyParameter(object? parameter)
    {
        if (parameter is not VoiceCreateRequest) return;
        if (IsHandleCreated) BeginInvoke(async () => await CreateAsync());
        else _createAfterLoad = true;
    }

    public override async Task LoadAsync()
    {
        List<ExpenseDto>? rows = await Api.GetExpensesAsync(DateTime.Today.AddDays(-29), DateTime.Today);
        ExpenseSummaryDto? summary = _manager
            ? await Api.GetExpenseSummaryAsync(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), DateTime.Today)
            : null;
        if (!Alive) return;

        if (_createAfterLoad)
        {
            _createAfterLoad = false;
            BeginInvoke(async () => await CreateAsync());
        }

        _card.Grid.SetRows((rows ?? []).Select(r => new ExpenseRow(r)).ToList());
        _card.UpdateEmpty();
        _delete.Enabled = false;

        if (summary is not null)
        {
            _revenue.Set(Fmt.Money(summary.Revenue));
            _spent.Set(Fmt.Money(summary.Expenses), $"{summary.ByCategory.Sum(c => c.Count)} dépense(s)");
            _result.Set(Fmt.Money(summary.Result), summary.Result >= 0 ? "Bénéfice de trésorerie" : "Déficit de trésorerie");
            _result.SetAccent(summary.Result >= 0 ? Theme.Green : Theme.Red);
            _byCategory.Clear();
            if (summary.ByCategory.Count == 0) _byCategory.Add("Aucune dépense", "—");
            foreach (ExpenseCategoryTotalDto c in summary.ByCategory)
            {
                decimal share = summary.Expenses == 0 ? 0 : c.Amount / summary.Expenses * 100;
                _byCategory.Add(c.Category, $"{Fmt.Money(c.Amount)} · {share:0} %");
            }

            _byCategory.RequestPageLayout();
        }
    }

    private async Task CreateAsync()
    {
        using ExpenseDialog dialog = new(Api);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Host.Toast("Dépense enregistrée.");
            await RunAsync(LoadAsync);
        }
    }

    private async Task DeleteAsync()
    {
        ExpenseRow? row = _card.Grid.SelectedItem<ExpenseRow>();
        if (row is null) return;
        if (!AppDialogs.Confirm(this, "Supprimer la dépense",
                $"Supprimer « {row.Label} » ({row.Amount}) du {row.Date} ? L'opération est inscrite au journal d'audit.", "Supprimer", danger: true))
            return;

        await RunAsync(async () =>
        {
            await Api.DeleteExpenseAsync(row.Source.Id);
            Host.Toast("Dépense supprimée.");
            await LoadAsync();
        });
    }
}

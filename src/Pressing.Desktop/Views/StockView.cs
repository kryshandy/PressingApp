using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Desktop.Dialogs;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

/// <summary>
/// Stock de consommables : valeur du stock, articles à racheter, consommation du mois, liste des articles
/// (jours de stock restants) et derniers mouvements. Tout le personnel saisit les mouvements ; les fiches
/// articles sont réservées aux managers.
/// </summary>
public sealed class StockView : BaseView
{
    private sealed class ItemRow(StockItemDto i) : IPillRow, ITintRow
    {
        public StockItemDto Source { get; } = i;
        public string Name { get; } = i.Name;
        public string Category { get; } = i.Category;
        public string Quantity { get; } = $"{i.Quantity:0.##} {i.Unit}";
        public string Threshold { get; } = i.AlertThreshold > 0 ? $"{i.AlertThreshold:0.##} {i.Unit}" : "—";
        public string DaysLeft { get; } = i.DaysLeft is int d ? (d > 365 ? "> 1 an" : $"{d} j") : "—";
        public string Value { get; } = Fmt.Money(i.Value);

        public (string Text, Color Color)? GetPill(string columnName) => columnName != "state" ? null
            : !Source.IsActive ? ("Archivé", Theme.Slate)
            : Source.IsLow ? ("À racheter", Theme.Red)
            : ("OK", Theme.Green);

        public Color? GetTint(string columnName) => columnName == "quantity" && Source.IsLow ? Theme.Red : !Source.IsActive ? Theme.TextFaint : null;
    }

    private sealed class MovementRow(StockMovementDto m) : ITintRow
    {
        public string Date { get; } = Fmt.DateTime(m.CreatedAt);
        public string Item { get; } = m.ItemName;
        public string Type { get; } = m.TypeLabel;
        public string Quantity { get; } = $"{m.Quantity:+0.##;-0.##;0} {m.Unit}";
        public string After { get; } = $"{m.QuantityAfter:0.##}";
        public string Detail { get; } = string.Join(" · ", new[] { m.ExpenseId is null ? null : "dépense enregistrée", m.Note, m.StaffName }
            .Where(v => !string.IsNullOrWhiteSpace(v)));
        public decimal Raw { get; } = m.Quantity;

        public Color? GetTint(string columnName) => columnName == "quantity" ? (Raw >= 0 ? Theme.Green : Theme.Amber) : null;
    }

    private readonly StatCard _value = new("Valeur du stock", "—", Theme.Accent, "Au dernier coût d'achat");
    private readonly StatCard _low = new("À racheter", "—", Theme.Red, "Articles au seuil d'alerte");
    private readonly StatCard _purchased = new("Achats du mois", "—", Theme.Blue, "Entrées valorisées");
    private readonly StatCard _used = new("Consommé ce mois", "—", Theme.Amber, "Consommations et pertes");
    private readonly GridCard _items = new("Aucun article suivi. Ajoutez vos détergents, cintres et housses avec « Nouvel article ».");
    private readonly GridCard _movements = new("Aucun mouvement sur les 30 derniers jours.");
    private readonly FlatButton _use = new() { Text = "Consommer", Kind = ButtonKind.Secondary, IconGlyph = Icons.Refund, Enabled = false };
    private readonly FlatButton _buy = new() { Text = "Achat", Kind = ButtonKind.Secondary, IconGlyph = Icons.Add, Enabled = false };
    private readonly FlatButton _count = new() { Text = "Inventaire", Kind = ButtonKind.Secondary, IconGlyph = Icons.Check, Enabled = false };
    private readonly FlatButton _edit = new() { Text = "Modifier", Kind = ButtonKind.Secondary, IconGlyph = Icons.Edit, Enabled = false };
    private readonly bool _manager;

    public StockView(IAppHost host) : base(host)
    {
        _manager = Session.IsManagerOrAdmin;
        PageHeader header = new("Stock", "Consommables du pressing : ce qu'il reste, ce qu'il faut racheter, ce que ça coûte");
        header.AddAction("Actualiser", ButtonKind.Secondary, Icons.Refresh, async (_, _) => await RunAsync(LoadAsync));
        if (_manager) header.AddAction("Nouvel article", ButtonKind.Primary, Icons.Add, async (_, _) => await EditAsync(null));

        ThemedGrid grid = _items.Grid;
        grid.AddText("name", "ARTICLE", nameof(ItemRow.Name), 40, minWidth: 160);
        grid.AddText("category", "CATÉGORIE", nameof(ItemRow.Category), 25, minWidth: 140);
        grid.AddText("quantity", "EN STOCK", nameof(ItemRow.Quantity), right: true, fixedWidth: 120);
        grid.AddText("threshold", "SEUIL", nameof(ItemRow.Threshold), right: true, fixedWidth: 110);
        grid.AddText("days", "RESTE ENV.", nameof(ItemRow.DaysLeft), right: true, fixedWidth: 104);
        grid.AddText("value", "VALEUR", nameof(ItemRow.Value), right: true, fixedWidth: 120);
        grid.AddPill("state", "", fixedWidth: 120);
        grid.SetOptional("category", "days", "value");
        grid.SelectionChanged += (_, _) => UpdateActions();
        grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await MoveAsync(StockMovementType.Usage); };
        TitledCard itemsCard = new("Articles", _items, "Double-clic : consommer · « Reste env. » = jours de stock au rythme des 30 derniers jours", flushContent: true);
        if (_manager) itemsCard.AddAction(_edit);
        foreach (FlatButton b in new[] { _count, _buy, _use }) itemsCard.AddAction(b);
        _use.Click += async (_, _) => await MoveAsync(StockMovementType.Usage);
        _buy.Click += async (_, _) => await MoveAsync(StockMovementType.Purchase);
        _count.Click += async (_, _) => await MoveAsync(StockMovementType.Adjustment);
        _edit.Click += async (_, _) => await EditAsync(_items.Grid.SelectedItem<ItemRow>()?.Source);

        ThemedGrid moves = _movements.Grid;
        moves.AddText("date", "DATE", nameof(MovementRow.Date), fixedWidth: 140);
        moves.AddText("item", "ARTICLE", nameof(MovementRow.Item), 35, minWidth: 140);
        moves.AddText("type", "MOUVEMENT", nameof(MovementRow.Type), 20, minWidth: 120);
        moves.AddText("quantity", "QUANTITÉ", nameof(MovementRow.Quantity), right: true, fixedWidth: 120);
        moves.AddText("after", "STOCK APRÈS", nameof(MovementRow.After), right: true, fixedWidth: 110);
        moves.AddText("detail", "DÉTAIL", nameof(MovementRow.Detail), 45, minWidth: 140);
        moves.SetOptional("detail", "after");
        _movements.AutoHeightRows = 3;
        _movements.MaxRows = 10;

        VStack page = new VStack()
            .Add(new GridRow().Add(_value, 3).Add(_low, 3).Add(_purchased, 3).Add(_used, 3))
            .Add(itemsCard)
            .Add(new TitledCard("Derniers mouvements", _movements, "30 derniers jours", flushContent: true));
        SetPage(header, page, scroll: true);
    }

    public override string Title => "Stock";

    public override async Task LoadAsync()
    {
        List<StockItemDto>? items = await Api.GetStockAsync(includeInactive: _manager);
        StockSummaryDto? summary = await Api.GetStockSummaryAsync();
        List<StockMovementDto>? moves = await Api.GetStockMovementsAsync(null, DateTime.Today.AddDays(-29), DateTime.Today);
        if (!Alive) return;
        if (summary is not null)
        {
            _value.Set(Fmt.Money(summary.StockValue));
            _low.Set(summary.LowCount.ToString(), summary.LowCount > 0 ? "à commander rapidement" : "tout est en stock");
            _low.SetAccent(summary.LowCount > 0 ? Theme.Red : Theme.Green);
            _purchased.Set(Fmt.Money(summary.PurchasedThisMonth));
            _used.Set(Fmt.Money(summary.UsedValueThisMonth));
        }

        _items.Grid.SetRows((items ?? []).OrderByDescending(i => i.IsLow).ThenBy(i => i.Category).ThenBy(i => i.Name).Select(i => new ItemRow(i)).ToList());
        _items.UpdateEmpty();
        _movements.Grid.SetRows((moves ?? []).Select(m => new MovementRow(m)).ToList());
        _movements.UpdateEmpty();
        UpdateActions();
    }

    private void UpdateActions()
    {
        StockItemDto? item = _items.Grid.SelectedItem<ItemRow>()?.Source;
        bool active = item is { IsActive: true };
        _use.Enabled = active && item!.Quantity > 0;
        _buy.Enabled = active;
        _count.Enabled = active;
        _edit.Enabled = item is not null;
    }

    private async Task EditAsync(StockItemDto? item)
    {
        using StockItemDialog dialog = new(Api, item);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Host.Toast(item is null ? "Article ajouté au stock." : "Article enregistré.");
            await RunAsync(LoadAsync);
        }
    }

    private async Task MoveAsync(StockMovementType type)
    {
        StockItemDto? item = _items.Grid.SelectedItem<ItemRow>()?.Source;
        if (item is not { IsActive: true }) return;
        using StockMovementDialog dialog = new(Api, item, type);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK && dialog.Result is not null)
        {
            Host.Toast(dialog.Result.IsLow
                ? $"{item.Name} : {dialog.Result.Quantity:0.##} {item.Unit} restant(s), pensez à racheter."
                : $"{type.Label()} enregistré(e).", dialog.Result.IsLow ? MessageKind.Warning : MessageKind.Success);
            await RunAsync(LoadAsync);
        }
    }
}

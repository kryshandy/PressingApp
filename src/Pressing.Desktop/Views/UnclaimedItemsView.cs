using Pressing.Core.Dtos;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

public sealed class UnclaimedItemsView : BaseView
{
    private sealed class UnclaimedRow : IPillRow, ITintRow
    {
        public UnclaimedRow(UnclaimedItemDto item)
        {
            Source = item;
            Ticket = item.TicketNumber;
            Client = item.ClientName;
            Phone = item.ClientPhone;
            Category = item.CategoryName;
            Description = string.IsNullOrWhiteSpace(item.Description) ? "—" : item.Description;
            DueDate = item.DueDate.ToString("dd/MM/yyyy HH:mm");
            Delay = $"{item.DaysOverdue} jour(s)";
            Quantity = item.Quantity.ToString();
            PickedUp = item.PickedUpQuantity.ToString();
            Remaining = item.RemainingQuantity.ToString();
        }

        public UnclaimedItemDto Source { get; }
        public string Ticket { get; }
        public string Client { get; }
        public string Phone { get; }
        public string Category { get; }
        public string Description { get; }
        public string DueDate { get; }
        public string Delay { get; }
        public string Quantity { get; }
        public string PickedUp { get; }
        public string Remaining { get; }

        public (string Text, Color Color)? GetPill(string columnName) =>
            columnName == "delay"
                ? (Delay, Source.DaysOverdue >= 7 ? Theme.Red : Theme.Amber)
                : null;

        public Color? GetTint(string columnName) =>
            columnName == "ticket" ? Theme.Accent : null;
    }

    private readonly GridCard _card = new("Aucun vêtement en retard de récupération.");
    private readonly StatCard _total = new("Articles à récupérer", "—", Theme.Blue);
    private readonly StatCard _remaining = new("Quantités restantes", "—", Theme.Amber);
    private readonly StatCard _oldest = new("Retard le plus ancien", "—", Theme.Red);

    public UnclaimedItemsView(IAppHost host) : base(host)
    {
        PageHeader header = new(
            "Vêtements non récupérés",
            "Suivi des articles en retard, y compris les commandes partiellement retirées");

        header.AddAction(
            "Actualiser",
            ButtonKind.Secondary,
            Icons.Refresh,
            async (_, _) => await RunAsync(LoadAsync));

        ThemedGrid grid = _card.Grid;
        grid.AddText("ticket", "TICKET", nameof(UnclaimedRow.Ticket), fixedWidth: 140);
        grid.AddText("client", "CLIENT", nameof(UnclaimedRow.Client), 100, minWidth: 150);
        grid.AddText("phone", "TÉLÉPHONE", nameof(UnclaimedRow.Phone), fixedWidth: 125);
        grid.AddText("category", "ARTICLE", nameof(UnclaimedRow.Category), 80, minWidth: 120);
        grid.AddText("description", "DESCRIPTION", nameof(UnclaimedRow.Description), 100, minWidth: 150);
        grid.AddText("due", "DATE PRÉVUE", nameof(UnclaimedRow.DueDate), fixedWidth: 140);
        grid.AddPill("delay", "RETARD", fixedWidth: 115);
        grid.AddText("quantity", "DÉPOSÉ", nameof(UnclaimedRow.Quantity), right: true, fixedWidth: 85);
        grid.AddText("picked", "RETIRÉ", nameof(UnclaimedRow.PickedUp), right: true, fixedWidth: 85);
        grid.AddText("remaining", "RESTANT", nameof(UnclaimedRow.Remaining), right: true, fixedWidth: 90);

        grid.SetOptional("description", "phone");

        grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 &&
                grid.Rows[e.RowIndex].DataBoundItem is UnclaimedRow row)
            {
                Host.OpenOrder(row.Source.OrderId);
            }
        };

        TitledCard list = new(
            "Liste des articles à récupérer",
            _card,
            "Double-cliquez sur une ligne pour ouvrir la commande",
            flushContent: true);

        VStack page = new VStack(16)
            .Add(new GridRow()
                .Add(_total, 4)
                .Add(_remaining, 4)
                .Add(_oldest, 4))
            .Add(list, StackSize.Fill);

        SetPage(header, page);
    }

    public override string Title => "Vêtements non récupérés";

    public override Task LoadAsync() => QueryAsync();

    public override Task ReactivateAsync() => LoadAsync();

    private async Task QueryAsync()
    {
        List<UnclaimedItemDto>? result = await Api.GetUnclaimedItemsAsync(200);

        if (!Alive || result is null)
            return;

        _card.Grid.SetRows(result.Select(item => new UnclaimedRow(item)).ToList());
        _card.UpdateEmpty();

        _total.Set(result.Count.ToString(), "articles en attente");

        int remaining = result.Sum(item => item.RemainingQuantity);
        _remaining.Set(remaining.ToString(), "pièces à remettre aux clients");

        int oldest = result.Count == 0 ? 0 : result.Max(item => item.DaysOverdue);
        _oldest.Set(
            result.Count == 0 ? "—" : $"{oldest} jours",
            result.Count == 0 ? "aucun retard" : "retard maximal");
    }
}


using Pressing.Core.Dtos;
using Pressing.Desktop.Dialogs;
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
            Notice = item.NoticeSentAt is DateTime n ? n.ToString("dd/MM/yyyy") : "—";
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
        public string Notice { get; }

        public (string Text, Color Color)? GetPill(string columnName) => columnName switch
        {
            "delay" => (Delay, Source.DaysOverdue >= 7 ? Theme.Red : Theme.Amber),
            "exit" => Source.CanDispose
                ? ("Sortie possible", Theme.Green)
                : Source.NoticeSentAt is null
                    ? ("Avis à donner", Theme.Slate)
                    : ($"Dès le {Source.DisposableFrom:dd/MM/yyyy}", Theme.Blue),
            _ => null
        };

        public Color? GetTint(string columnName) =>
            columnName == "ticket" ? Theme.Accent : null;
    }

    private readonly GridCard _card = new("Aucun vêtement en retard de récupération.");
    private readonly StatCard _total = new("Articles à récupérer", "—", Theme.Blue);
    private readonly StatCard _remaining = new("Quantités restantes", "—", Theme.Amber);
    private readonly StatCard _oldest = new("Retard le plus ancien", "—", Theme.Red);
    private readonly FlatButton _notice = new() { Text = "Dernier avis", Kind = ButtonKind.Secondary, IconGlyph = Icons.Bell, Enabled = false };
    private readonly FlatButton _manualNotice = new() { Text = "Avis donné", Kind = ButtonKind.Secondary, IconGlyph = Icons.Phone, Enabled = false };
    private readonly FlatButton _dispose = new() { Text = "Sortie", Kind = ButtonKind.Secondary, IconGlyph = Icons.Check, Enabled = false };
    private UnclaimedPolicyDto? _policy;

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
        if (Session.IsManagerOrAdmin)
        {
            header.AddAction("Registre des sorties", ButtonKind.Secondary, Icons.Reports, (_, _) =>
            {
                using UnclaimedHistoryDialog dialog = new(Api);
                dialog.ShowDialog(FindForm());
            });
        }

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
        grid.AddText("notice", "DERNIER AVIS", nameof(UnclaimedRow.Notice), fixedWidth: 120);
        grid.AddPill("exit", "SORTIE", fixedWidth: 150);

        grid.SetOptional("description", "phone", "picked", "quantity");
        grid.SelectionChanged += (_, _) => UpdateActions();
        _notice.Click += async (_, _) => await RunAsync(() => NoticeAsync(manual: false), "Dernier avis");
        _manualNotice.Click += async (_, _) => await RunAsync(() => NoticeAsync(manual: true), "Avis donné");
        _dispose.Click += async (_, _) => await DisposeAsync();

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
        if (Session.IsManagerOrAdmin) list.AddAction(_dispose);
        list.AddAction(_manualNotice);
        list.AddAction(_notice);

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
        _policy ??= await Api.GetUnclaimedPolicyAsync();
        List<UnclaimedItemDto>? result = await Api.GetUnclaimedAsync(200);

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
        UpdateActions();
    }

    private void UpdateActions()
    {
        UnclaimedItemDto? item = _card.Grid.SelectedItem<UnclaimedRow>()?.Source;
        _notice.Enabled = item is not null;
        _manualNotice.Enabled = item is not null;
        _dispose.Enabled = item is { CanDispose: true };
    }

    private async Task NoticeAsync(bool manual)
    {
        UnclaimedItemDto? item = _card.Grid.SelectedItem<UnclaimedRow>()?.Source;
        if (item is null) return;
        string policy = _policy is null ? string.Empty
            : $" Les articles pourront sortir {_policy.NoticeDays} jours après l'avis, et au plus tôt {_policy.DisposalDays} jours après la date prévue.";
        string? note = null;
        if (manual)
        {
            note = AppDialogs.Prompt(this, "Avis donné au client", "Comment le client a-t-il été prévenu ?", "Enregistrer",
                $"{item.TicketNumber} · {item.ClientName} · {item.ClientPhone}." + policy, initial: "Appel téléphonique");
            if (string.IsNullOrWhiteSpace(note)) return;
        }
        else if (!AppDialogs.Confirm(this, "Dernier avis",
                     $"Envoyer à {item.ClientName} le dernier avis avant sortie pour le ticket {item.TicketNumber} ?" + policy, "Envoyer"))
        {
            return;
        }

        UnclaimedNoticeResultDto? result = await Api.SendUnclaimedNoticeAsync(item.OrderId, new UnclaimedNoticeRequest(manual, note));
        if (!Alive || result is null) return;
        Host.Toast($"Avis enregistré ({result.Channel}) · sortie possible à partir du {result.DisposableFrom:dd/MM/yyyy}.");
        await LoadAsync();   // déjà dans RunAsync : pas de second appel imbriqué
    }

    private async Task DisposeAsync()
    {
        UnclaimedItemDto? item = _card.Grid.SelectedItem<UnclaimedRow>()?.Source;
        if (item is not { CanDispose: true }) return;
        using UnclaimedDisposeDialog dialog = new(Api, item);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Host.Toast("Sortie enregistrée au registre.");
            await RunAsync(LoadAsync);
        }
    }
}


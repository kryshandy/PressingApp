using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Desktop.Dialogs;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

/// <summary>
/// Collectes et livraisons : demandes du site à confirmer, tournée du jour par créneau et par livreur,
/// planification, départ, clôture avec preuve de remise, échec ou annulation, et feuille de tournée PDF.
/// </summary>
public sealed class DeliveriesView : BaseView
{
    private sealed class MissionRow(DeliveryMissionDto m) : IPillRow, ITintRow
    {
        public DeliveryMissionDto Source { get; } = m;
        public string When { get; } = (m.Slot switch { DeliverySlot.Morning => "Matin", DeliverySlot.Afternoon => "Après-midi", _ => "Soir" }) +
                                      (m.Sequence > 0 ? $" · n° {m.Sequence}" : string.Empty);
        public string Date { get; } = Fmt.Date(m.ScheduledDate);
        public string Client { get; } = $"{m.ClientName} · {m.ContactPhone}";
        public string Address { get; } = string.IsNullOrWhiteSpace(m.Landmark) ? m.Address : $"{m.Address} ({m.Landmark})";
        public string Courier { get; } = m.CourierName ?? "Non attribué";
        public string Collect { get; } = m.AmountToCollect > 0 ? Fmt.Money(m.AmountToCollect) : "—";

        public (string Text, Color Color)? GetPill(string columnName) => columnName switch
        {
            "kind" => (Source.KindLabel, Source.Kind == DeliveryKind.Delivery ? Theme.Green : Theme.Amber),
            "status" => (Source.StatusLabel, Source.Status switch
            {
                DeliveryStatus.Requested => Theme.Violet,
                DeliveryStatus.Scheduled => Theme.Blue,
                DeliveryStatus.OnTheWay => Theme.Amber,
                DeliveryStatus.Done => Theme.Green,
                DeliveryStatus.Failed => Theme.Red,
                _ => Theme.Slate
            }),
            _ => null
        };

        public Color? GetTint(string columnName) => columnName switch
        {
            "courier" when Source.CourierId is null => Theme.Amber,
            "collect" when Source.AmountToCollect > 0 => Theme.Accent,
            _ => Source.IsOpen ? null : Theme.TextMuted
        };
    }

    private readonly DateBox _day = new();
    private readonly StatCard _pending = new("À confirmer", "—", Theme.Violet, "Demandes reçues du site");
    private readonly StatCard _today = new("Missions du jour", "—", Theme.Blue, "Collectes et livraisons");
    private readonly StatCard _done = new("Terminées", "—", Theme.Green, "Ce jour-là");
    private readonly StatCard _collect = new("À encaisser", "—", Theme.Accent, "Par les livreurs ce jour-là");
    private readonly GridCard _requests = new("Aucune demande à confirmer.");
    private readonly GridCard _missions = new("Aucune mission ce jour-là. Planifiez une collecte, ou une livraison depuis une commande prête.");
    private readonly TitledCard _requestsCard;
    private readonly TitledCard _missionsCard;
    private readonly FlatButton _plan = new() { Text = "Planifier", Kind = ButtonKind.Secondary, IconGlyph = Icons.Edit, Enabled = false };
    private readonly FlatButton _start = new() { Text = "En route", Kind = ButtonKind.Secondary, IconGlyph = Icons.ChevronRight, Enabled = false };
    private readonly FlatButton _complete = new() { Text = "Terminer", Kind = ButtonKind.Secondary, IconGlyph = Icons.Check, Enabled = false };
    private readonly FlatButton _fail = new() { Text = "Échec", Kind = ButtonKind.Secondary, IconGlyph = Icons.Warning, Enabled = false };
    private readonly FlatButton _cancel = new() { Text = "Annuler", Kind = ButtonKind.Secondary, IconGlyph = Icons.Cancel, Enabled = false };
    private readonly FlatButton _confirm = new() { Text = "Planifier la demande", Kind = ButtonKind.Secondary, IconGlyph = Icons.Check, Enabled = false };
    private bool _loading;

    public DeliveriesView(IAppHost host) : base(host)
    {
        PageHeader header = new("Collectes et livraisons", "Demandes du site, tournées par créneau et par livreur, preuve de remise");
        header.AddAction("Feuille de tournée", ButtonKind.Secondary, Icons.Print, async (_, _) => await RunSheetAsync());
        if (Session.IsManagerOrAdmin)
        {
            header.AddAction("Zones et livreurs", ButtonKind.Secondary, Icons.Settings, async (_, _) =>
            {
                using DeliverySetupDialog dialog = new(Api);
                dialog.ShowDialog(FindForm());
                await RunAsync(LoadAsync);
            });
        }

        header.AddAction("Nouvelle collecte", ButtonKind.Primary, Icons.Add, async (_, _) => await NewCollectionAsync());

        _day.Value = DateTime.Today;
        _day.ValueChanged += async (_, _) => { if (!_loading) await RunAsync(LoadAsync); };
        FlatButton previous = new() { Text = "Veille", Kind = ButtonKind.Secondary, IconGlyph = Icons.ChevronLeft };
        FlatButton today = new() { Text = "Aujourd'hui", Kind = ButtonKind.Secondary };
        FlatButton next = new() { Text = "Lendemain", Kind = ButtonKind.Secondary, IconGlyph = Icons.ChevronRight };
        previous.Click += (_, _) => _day.Value = _day.Value.AddDays(-1);
        today.Click += (_, _) => _day.Value = DateTime.Today;
        next.Click += (_, _) => _day.Value = _day.Value.AddDays(1);

        ThemedGrid req = _requests.Grid;
        req.AddText("date", "JOUR", nameof(MissionRow.Date), fixedWidth: 110);
        req.AddText("when", "CRÉNEAU", nameof(MissionRow.When), fixedWidth: 120);
        req.AddPill("kind", "TYPE", fixedWidth: 110);
        req.AddText("client", "CLIENT", nameof(MissionRow.Client), 40, minWidth: 160);
        req.AddText("address", "ADRESSE", nameof(MissionRow.Address), 60, minWidth: 180);
        req.SelectionChanged += (_, _) => _confirm.Enabled = req.SelectedItem<MissionRow>() is not null;
        req.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await PlanAsync(req.SelectedItem<MissionRow>()?.Source); };
        _requests.AutoHeightRows = 2;
        _requests.MaxRows = 5;
        _requestsCard = new TitledCard("Demandes à confirmer", _requests, "Reçues depuis l'espace client · double-clic : planifier", flushContent: true);
        _requestsCard.AddAction(_confirm);
        _confirm.Click += async (_, _) => await PlanAsync(_requests.Grid.SelectedItem<MissionRow>()?.Source);

        ThemedGrid grid = _missions.Grid;
        grid.AddText("when", "CRÉNEAU", nameof(MissionRow.When), fixedWidth: 130);
        grid.AddPill("kind", "TYPE", fixedWidth: 110);
        grid.AddText("client", "CLIENT", nameof(MissionRow.Client), 35, minWidth: 160);
        grid.AddText("address", "ADRESSE", nameof(MissionRow.Address), 45, minWidth: 180);
        grid.AddText("courier", "LIVREUR", nameof(MissionRow.Courier), 20, minWidth: 120);
        grid.AddText("collect", "À ENCAISSER", nameof(MissionRow.Collect), right: true, fixedWidth: 124);
        grid.AddPill("status", "STATUT", fixedWidth: 120);
        grid.SetOptional("courier", "collect");
        grid.SelectionChanged += (_, _) => UpdateActions();
        grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await PlanAsync(grid.SelectedItem<MissionRow>()?.Source); };
        _missionsCard = new TitledCard("Tournée", _missions, "Double-clic : planifier (livreur, ordre de passage, créneau)", flushContent: true);
        foreach (FlatButton b in new[] { _cancel, _fail, _plan, _start, _complete }) _missionsCard.AddAction(b);
        _plan.Click += async (_, _) => await PlanAsync(Selected());
        _start.Click += async (_, _) => await ActAsync(m => Api.StartDeliveryAsync(m.Id), "Mission partie en tournée.");
        _complete.Click += async (_, _) => await CompleteAsync();
        _fail.Click += async (_, _) => await ReasonAsync("Échec de la mission", "Motif (client absent, adresse introuvable…)", (m, r) => Api.FailDeliveryAsync(m.Id, r), "Échec enregistré : replanifiez la mission.");
        _cancel.Click += async (_, _) => await ReasonAsync("Annuler la mission", "Motif de l'annulation", (m, r) => Api.CancelDeliveryAsync(m.Id, r), "Mission annulée.");

        GridRow filters = new GridRow().Add(new FieldBox("Jour de la tournée", _day), 3).Add(previous, 2).Add(today, 2).Add(next, 2);
        VStack page = new VStack()
            .Add(new GridRow().Add(_pending, 3).Add(_today, 3).Add(_done, 3).Add(_collect, 3))
            .Add(filters)
            .Add(_requestsCard)
            .Add(_missionsCard);
        SetPage(header, page, scroll: true);
    }

    public override string Title => "Collectes et livraisons";

    /// <summary>Paramètre : commande à livrer (ouvre directement la planification).</summary>
    public override void ApplyParameter(object? parameter)
    {
        if (parameter is OrderDto order)
        {
            if (IsHandleCreated) BeginInvoke(async () => await PlanDeliveryAsync(order));
            else HandleCreated += async (_, _) => await PlanDeliveryAsync(order);
        }
    }

    public override async Task LoadAsync()
    {
        DateTime day = _day.Value.Date;
        List<DeliveryMissionDto>? missions = await Api.GetDeliveriesAsync(day, day);
        List<DeliveryMissionDto>? requests = await Api.GetDeliveryRequestsAsync();
        if (!Alive) return;
        _loading = true;
        List<DeliveryMissionDto> list = missions ?? [];
        List<DeliveryMissionDto> pending = requests ?? [];
        _pending.Set(pending.Count.ToString(), pending.Count > 0 ? "à planifier" : "aucune en attente");
        _today.Set(list.Count(m => m.Status != DeliveryStatus.Cancelled).ToString(),
            $"{list.Count(m => m.Kind == DeliveryKind.Collection && m.Status != DeliveryStatus.Cancelled)} collecte(s) · " +
            $"{list.Count(m => m.Kind == DeliveryKind.Delivery && m.Status != DeliveryStatus.Cancelled)} livraison(s)");
        _done.Set(list.Count(m => m.Status == DeliveryStatus.Done).ToString(),
            list.Any(m => m.Status == DeliveryStatus.Failed) ? $"{list.Count(m => m.Status == DeliveryStatus.Failed)} échec(s)" : "aucun échec");
        _collect.Set(Fmt.Money(list.Where(m => m.IsOpen).Sum(m => m.AmountToCollect)));
        _missionsCard.TitleText = day == DateTime.Today ? "Tournée d'aujourd'hui" : $"Tournée du {Fmt.Date(day)}";
        _requests.Grid.SetRows(pending.Select(m => new MissionRow(m)).ToList());
        _requests.UpdateEmpty();
        _requestsCard.Visible = pending.Count > 0;
        _missions.Grid.SetRows(list.Select(m => new MissionRow(m)).ToList());
        _missions.UpdateEmpty();
        _confirm.Enabled = false;
        UpdateActions();
        _loading = false;
        _requestsCard.RequestPageLayout();
    }

    private DeliveryMissionDto? Selected() => _missions.Grid.SelectedItem<MissionRow>()?.Source;

    private void UpdateActions()
    {
        DeliveryMissionDto? m = Selected();
        _plan.Enabled = m is { IsOpen: true } || m is { Status: DeliveryStatus.Failed };
        _start.Enabled = m is { Status: DeliveryStatus.Scheduled, CourierId: not null };
        _complete.Enabled = m is { Status: DeliveryStatus.Scheduled or DeliveryStatus.OnTheWay };
        _fail.Enabled = _complete.Enabled;
        _cancel.Enabled = m is { IsOpen: true } || m is { Status: DeliveryStatus.Failed };
    }

    private async Task<(List<DeliveryZoneDto> Zones, List<CourierDto> Couriers)?> SetupDataAsync()
    {
        List<DeliveryZoneDto>? zones = null;
        List<CourierDto>? couriers = null;
        bool ok = await RunAsync(async () =>
        {
            zones = await Api.GetDeliveryZonesAsync();
            couriers = await Api.GetCouriersAsync();
        }, "Zones et livreurs");
        return ok ? (zones ?? [], couriers ?? []) : null;
    }

    private async Task PlanAsync(DeliveryMissionDto? mission)
    {
        if (mission is null) return;
        if (await SetupDataAsync() is not { } data) return;
        using DeliveryMissionDialog dialog = new(Api, data.Zones, data.Couriers, existing: mission);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Host.Toast("Mission planifiée.");
            await RunAsync(LoadAsync);
        }
    }

    private async Task PlanDeliveryAsync(OrderDto order)
    {
        if (await SetupDataAsync() is not { } data) return;
        using DeliveryMissionDialog dialog = new(Api, data.Zones, data.Couriers, order: order);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK && dialog.Result is not null)
        {
            Host.Toast($"Livraison planifiée le {Fmt.Date(dialog.Result.ScheduledDate)}.");
            _day.Value = dialog.Result.ScheduledDate;
            await RunAsync(LoadAsync);
        }
    }

    private async Task NewCollectionAsync()
    {
        string? search = AppDialogs.Prompt(this, "Nouvelle collecte", "Client : nom ou téléphone", "Rechercher");
        if (string.IsNullOrWhiteSpace(search)) return;
        PagedResult<ClientDto>? found = null;
        if (!await RunAsync(async () => found = await Api.SearchClientsAsync(search.Trim(), 1, 20), "Recherche du client")) return;
        List<ClientDto> clients = found?.Items.Where(c => c.IsActive).ToList() ?? [];
        if (clients.Count == 0)
        {
            AppDialogs.Info(this, "Aucun client", "Aucun client actif ne correspond. Créez-le d'abord dans l'écran Clients.", MessageKind.Warning);
            return;
        }

        ClientDto client = clients[0];
        if (clients.Count > 1)
        {
            using ClientChoiceDialog choice = new(clients);
            if (choice.ShowDialog(FindForm()) != DialogResult.OK || choice.Result is null) return;
            client = choice.Result;
        }

        if (await SetupDataAsync() is not { } data) return;
        using DeliveryMissionDialog dialog = new(Api, data.Zones, data.Couriers, client: client);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK && dialog.Result is not null)
        {
            Host.Toast($"Collecte planifiée le {Fmt.Date(dialog.Result.ScheduledDate)}.");
            _day.Value = dialog.Result.ScheduledDate;
            await RunAsync(LoadAsync);
        }
    }

    private async Task CompleteAsync()
    {
        DeliveryMissionDto? m = Selected();
        if (m is null) return;
        using DeliveryCompleteDialog dialog = new(Api, m);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Host.Toast(m.Kind == DeliveryKind.Delivery ? "Livraison clôturée : commande retirée." : "Collecte clôturée : créez maintenant le dépôt.");
            await RunAsync(LoadAsync);
            if (m.Kind == DeliveryKind.Collection && m.ClientId > 0)
            {
                ClientDetailDto? detail = null;
                await RunAsync(async () => detail = await Api.GetClientAsync(m.ClientId), "Client");
                if (detail is not null) Host.StartNewOrder(detail.Client);
            }
        }
    }

    private async Task ActAsync(Func<DeliveryMissionDto, Task<DeliveryMissionDto?>> action, string message)
    {
        DeliveryMissionDto? m = Selected();
        if (m is null) return;
        if (await RunAsync(async () => await action(m), "Mission"))
        {
            Host.Toast(message);
            await RunAsync(LoadAsync);
        }
    }

    private async Task ReasonAsync(string title, string label, Func<DeliveryMissionDto, string, Task<DeliveryMissionDto?>> action, string message)
    {
        DeliveryMissionDto? m = Selected();
        if (m is null) return;
        string? reason = AppDialogs.Prompt(this, title, label, "Valider", $"{m.KindLabel} · {m.ClientName}", danger: true);
        if (string.IsNullOrWhiteSpace(reason)) return;
        if (await RunAsync(async () => await action(m, reason.Trim()), title))
        {
            Host.Toast(message);
            await RunAsync(LoadAsync);
        }
    }

    private Task RunSheetAsync() =>
        RunAsync(async () =>
        {
            DateTime day = _day.Value.Date;
            await PdfFiles.OpenAsync(await Api.GetRunSheetPdfAsync(day), $"tournee-{day:yyyyMMdd}.pdf");
        }, "Feuille de tournée");
}

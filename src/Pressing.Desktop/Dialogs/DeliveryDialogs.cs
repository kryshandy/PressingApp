using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>
/// Création ou planification d'une mission : client (ou commande à livrer), adresse et repère, jour et créneau,
/// zone (frais repris de la zone), livreur et ordre de passage.
/// </summary>
public sealed class DeliveryMissionDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly DeliveryMissionDto? _existing;
    private readonly OrderDto? _order;
    private readonly ClientDto? _client;
    private readonly SelectBox _kind = new();
    private readonly InputBox _address = new() { PlaceholderText = "Quartier, rue, immeuble…", MaxLength = 300 };
    private readonly InputBox _landmark = new() { PlaceholderText = "ex. face pharmacie du carrefour", MaxLength = 200 };
    private readonly InputBox _phone = new() { MaxLength = 30 };
    private readonly DateBox _date = new();
    private readonly SelectBox _slot = new();
    private readonly SelectBox _zone = new();
    private readonly SelectBox _courier = new();
    private readonly InputBox _fee = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true, Text = "0" };
    private readonly InputBox _sequence = new() { TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true, Text = "0" };
    private readonly InputBox _notes = new() { PlaceholderText = "Consignes (étage, horaires, code…)", MaxLength = 500 };
    private readonly TextLabel _slotHint = new() { Wrap = true, ForeColor = Theme.TextMuted, Font = Theme.F(9f) };
    private List<DeliverySlotDto> _slots = [];

    /// <summary>Mission existante (planification) ou nouvelle mission pour une commande ou un client.</summary>
    public DeliveryMissionDialog(PressingApiClient api, IReadOnlyList<DeliveryZoneDto> zones, IReadOnlyList<CourierDto> couriers,
        DeliveryMissionDto? existing = null, OrderDto? order = null, ClientDto? client = null)
        : base(existing is null ? (order is null ? "Nouvelle collecte" : "Planifier la livraison") : $"{existing.KindLabel} n° {existing.Id}",
            existing is not null ? $"{existing.ClientName} · {existing.StatusLabel}"
            : order is not null ? $"{order.TicketNumber} · {order.ClientName} · reste {Fmt.Money(order.Balance)}"
            : client?.FullName ?? "Collecte chez le client", 760, 660)
    {
        _api = api;
        _existing = existing;
        _order = order;
        _client = client;
        Primary.Text = existing is null ? "Planifier" : "Enregistrer";
        Primary.IconGlyph = Icons.Save;

        _kind.SetChoices(Enum.GetValues<DeliveryKind>().Select(k => new Choice<DeliveryKind>(k, k.Label())),
            existing?.Kind ?? (order is null ? DeliveryKind.Collection : DeliveryKind.Delivery));
        _kind.Enabled = false;
        _slot.SetChoices(Enum.GetValues<DeliverySlot>().Select(s => new Choice<DeliverySlot>(s, s.Label())), existing?.Slot ?? DefaultSlot());
        var zoneChoices = new List<Choice<int>> { new(0, "Aucune zone") };
        zoneChoices.AddRange(zones.Where(z => z.IsActive || z.Id == existing?.ZoneId).Select(z => new Choice<int>(z.Id, $"{z.Name} · {Fmt.Money(z.Fee)}")));
        _zone.SetChoices(zoneChoices, existing?.ZoneId ?? 0);
        var courierChoices = new List<Choice<int>> { new(0, "Non attribué") };
        courierChoices.AddRange(couriers.Where(c => c.IsActive || c.Id == existing?.CourierId)
            .Select(c => new Choice<int>(c.Id, c.MissionsToday > 0 ? $"{c.Name} ({c.MissionsToday} aujourd'hui)" : c.Name)));
        _courier.SetChoices(courierChoices, existing?.CourierId ?? 0);
        _zone.SelectedIndexChanged += (_, _) =>
        {
            int id = _zone.SelectedValue<int>();
            DeliveryZoneDto? z = zones.FirstOrDefault(x => x.Id == id);
            if (z is not null) _fee.AmountValue = z.Fee;
        };
        _date.ValueChanged += (_, _) => UpdateSlotHint();
        _slot.SelectedIndexChanged += (_, _) => UpdateSlotHint();

        _date.Value = existing?.ScheduledDate ?? (DateTime.Now.Hour >= 16 ? DateTime.Today.AddDays(1) : DateTime.Today);
        _address.Text = existing?.Address ?? order?.DeliveryAddress ?? order?.ClientAddress ?? client?.Address ?? string.Empty;
        _landmark.Text = existing?.Landmark ?? string.Empty;
        _phone.Text = existing?.ContactPhone ?? order?.ClientPhone ?? client?.Phone ?? string.Empty;
        _fee.AmountValue = existing?.Fee ?? order?.DeliveryFee ?? 0;
        _sequence.Text = (existing?.Sequence ?? 0).ToString();
        _notes.Text = existing?.Notes ?? string.Empty;

        FormGrid grid = new(3);
        grid.AddField("Type", _kind);
        grid.AddField("Jour *", _date);
        grid.AddField("Créneau *", _slot);
        grid.Add(_slotHint, 3);
        grid.AddField("Adresse *", _address, 2);
        grid.AddField("Téléphone *", _phone);
        grid.AddField("Point de repère", _landmark, 2);
        grid.AddField("Zone", _zone);
        grid.AddField("Livreur", _courier);
        grid.AddField("Frais prévus", _fee, 1, "Indicatifs : les frais facturés sont ceux de la commande.");
        grid.AddField("Ordre de passage", _sequence);
        grid.AddField("Consignes", _notes, 3);
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
        Shown += async (_, _) => await LoadSlotsAsync();
    }

    public DeliveryMissionDto? Result { get; private set; }

    private static DeliverySlot DefaultSlot() => DateTime.Now.Hour switch
    {
        < 11 => DeliverySlot.Morning,
        < 15 => DeliverySlot.Afternoon,
        < 16 => DeliverySlot.Evening,
        _ => DeliverySlot.Morning
    };

    private async Task LoadSlotsAsync()
    {
        try
        {
            _slots = await _api.GetDeliverySlotsAsync(DateTime.Today, 31) ?? [];
        }
        catch (ApiException)
        {
            _slots = [];
        }

        UpdateSlotHint();
    }

    private void UpdateSlotHint()
    {
        DeliverySlotDto? slot = _slots.FirstOrDefault(s => s.Date.Date == _date.Value.Date && s.Slot == _slot.SelectedValue<DeliverySlot>());
        _slotHint.Text = slot is null ? string.Empty
            : slot.Capacity <= 0 ? $"{slot.Booked} mission(s) déjà sur ce créneau."
            : $"{slot.Booked} / {slot.Capacity} mission(s) sur ce créneau" + (slot.Available ? "." : " : complet ou passé.");
        _slotHint.ForeColor = slot is { Available: false } ? Theme.Red : Theme.TextMuted;
    }

    private async Task SubmitAsync()
    {
        if (string.IsNullOrWhiteSpace(_address.Text) || string.IsNullOrWhiteSpace(_phone.Text))
        {
            ShowError("L'adresse et le téléphone de contact sont obligatoires.");
            return;
        }

        if (!Theme.TryParseAmount(_fee.Text, out decimal fee) || fee < 0)
        {
            ShowError("Les frais doivent être positifs.");
            return;
        }

        int sequence = int.TryParse(_sequence.Text.Trim(), out int s) ? s : 0;
        int? zone = _zone.SelectedValue<int>() is int z and > 0 ? z : null;
        int? courier = _courier.SelectedValue<int>() is int c and > 0 ? c : null;
        string? landmark = string.IsNullOrWhiteSpace(_landmark.Text) ? null : _landmark.Text.Trim();
        string? notes = string.IsNullOrWhiteSpace(_notes.Text) ? null : _notes.Text.Trim();
        ShowError(null);

        bool ok = await UiRun.RunAsync(this, async () =>
        {
            if (_existing is not null)
            {
                Result = await _api.UpdateDeliveryAsync(_existing.Id, new UpdateDeliveryRequest(_date.Value.Date, _slot.SelectedValue<DeliverySlot>(),
                    zone, courier, fee, _address.Text.Trim(), landmark, _phone.Text.Trim(), notes, sequence));
            }
            else
            {
                int clientId = _order?.ClientId ?? _client?.Id ?? throw new InvalidOperationException("Choisissez un client.");
                Result = await _api.CreateDeliveryAsync(new CreateDeliveryRequest(_kind.SelectedValue<DeliveryKind>(), clientId, _order?.Id,
                    _address.Text.Trim(), landmark, _phone.Text.Trim(), _date.Value.Date, _slot.SelectedValue<DeliverySlot>(), zone, courier, fee, notes));
                if (Result is not null && sequence > 0)
                {
                    Result = await _api.UpdateDeliveryAsync(Result.Id, new UpdateDeliveryRequest(Result.ScheduledDate, Result.Slot, zone, courier, fee,
                        Result.Address, landmark, Result.ContactPhone, notes, sequence));
                }
            }
        }, "Planification impossible");
        if (ok) DialogResult = DialogResult.OK;
    }
}

/// <summary>Clôture d'une mission : preuve de remise et somme encaissée par le livreur.</summary>
public sealed class DeliveryCompleteDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly DeliveryMissionDto _mission;
    private readonly InputBox _recipient = new() { PlaceholderText = "Nom de la personne qui a reçu", MaxLength = 120 };
    private readonly InputBox _amount = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true };
    private readonly SelectBox _method = new();
    private readonly InputBox _note = new() { PlaceholderText = "Facultatif : remarque, état du linge…", MaxLength = 300 };

    public DeliveryCompleteDialog(PressingApiClient api, DeliveryMissionDto mission)
        : base(mission.Kind == DeliveryKind.Delivery ? "Livraison effectuée" : "Collecte effectuée",
            $"{mission.ClientName} · {mission.Address}", 620, mission.Kind == DeliveryKind.Delivery ? 500 : 400)
    {
        _api = api;
        _mission = mission;
        Primary.Text = "Clôturer";
        Primary.IconGlyph = Icons.Check;
        _recipient.Text = mission.ClientName;
        _amount.AmountValue = mission.AmountToCollect;
        _method.SetChoices(Choices.PaymentMethods(), PaymentMethod.Cash);

        FormGrid grid = new(2);
        grid.AddField("Remis à / collecté auprès de *", _recipient, 2);
        if (mission.Kind == DeliveryKind.Delivery)
        {
            grid.Add(Summary.Strip(("Commande", mission.TicketNumber ?? "—", null), ("Reste à payer", Fmt.Money(mission.AmountToCollect), Theme.Amber)), 2);
            grid.AddField("Somme encaissée", _amount);
            grid.AddField("Mode", _method);
        }

        grid.AddField("Note", _note, 2,
            mission.Kind == DeliveryKind.Delivery ? "Les articles prêts sont enregistrés comme retirés, comme au comptoir." : "Créez ensuite le dépôt au comptoir.");
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
    }

    private async Task SubmitAsync()
    {
        if (string.IsNullOrWhiteSpace(_recipient.Text))
        {
            ShowError("Indiquez qui a reçu le linge.");
            return;
        }

        decimal amount = 0;
        if (_mission.Kind == DeliveryKind.Delivery && (!Theme.TryParseAmount(_amount.Text, out amount) || amount < 0 || amount > _mission.AmountToCollect))
        {
            ShowError($"La somme encaissée doit être comprise entre 0 et {Fmt.Money(_mission.AmountToCollect)}.");
            return;
        }

        ShowError(null);
        var request = new CompleteDeliveryRequest(_recipient.Text.Trim(), string.IsNullOrWhiteSpace(_note.Text) ? null : _note.Text.Trim(),
            amount, _method.SelectedValue<PaymentMethod>());
        if (await UiRun.RunAsync(this, async () => await _api.CompleteDeliveryAsync(_mission.Id, request), "Clôture impossible"))
            DialogResult = DialogResult.OK;
    }
}

/// <summary>Zones desservies (frais) et livreurs.</summary>
public sealed class DeliverySetupDialog : DialogForm
{
    private sealed class ZoneRow(DeliveryZoneDto z) : IPillRow
    {
        public DeliveryZoneDto Source { get; } = z;
        public string Name { get; } = z.Name;
        public string Fee { get; } = Fmt.Money(z.Fee);
        public (string Text, Color Color)? GetPill(string c) => c == "state" ? (Source.IsActive ? ("Desservie", Theme.Green) : ("Inactive", Theme.Slate)) : null;
    }

    private sealed class CourierRow(CourierDto c) : IPillRow
    {
        public CourierDto Source { get; } = c;
        public string Name { get; } = c.Name;
        public string Phone { get; } = c.Phone ?? "—";
        public (string Text, Color Color)? GetPill(string col) => col == "state" ? (Source.IsActive ? ("Actif", Theme.Green) : ("Inactif", Theme.Slate)) : null;
    }

    private readonly PressingApiClient _api;
    private readonly GridCard _zones = new("Aucune zone. Ajoutez vos quartiers et leurs frais.");
    private readonly GridCard _couriers = new("Aucun livreur.");

    public DeliverySetupDialog(PressingApiClient api)
        : base("Zones et livreurs", "Les frais de la zone sont proposés automatiquement à la planification.", 820, 640)
    {
        _api = api;
        Primary.Text = "Fermer";
        Primary.DialogResult = DialogResult.OK;
        Secondary.Visible = false;
        CancelButton = Primary;

        ThemedGrid zg = _zones.Grid;
        zg.AddText("name", "ZONE", nameof(ZoneRow.Name), 100, minWidth: 160);
        zg.AddText("fee", "FRAIS", nameof(ZoneRow.Fee), right: true, fixedWidth: 120);
        zg.AddPill("state", "", fixedWidth: 110);
        zg.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await EditZoneAsync(zg.SelectedItem<ZoneRow>()?.Source); };
        _zones.AutoHeightRows = 3;
        _zones.MaxRows = 6;
        ThemedGrid cg = _couriers.Grid;
        cg.AddText("name", "LIVREUR", nameof(CourierRow.Name), 60, minWidth: 160);
        cg.AddText("phone", "TÉLÉPHONE", nameof(CourierRow.Phone), 40, minWidth: 130);
        cg.AddPill("state", "", fixedWidth: 110);
        cg.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await EditCourierAsync(cg.SelectedItem<CourierRow>()?.Source); };
        _couriers.AutoHeightRows = 3;
        _couriers.MaxRows = 6;

        FlatButton addZone = new() { Text = "Ajouter une zone", Kind = ButtonKind.Secondary, IconGlyph = Icons.Add };
        FlatButton addCourier = new() { Text = "Ajouter un livreur", Kind = ButtonKind.Secondary, IconGlyph = Icons.Add };
        addZone.Click += async (_, _) => await EditZoneAsync(null);
        addCourier.Click += async (_, _) => await EditCourierAsync(null);
        TitledCard zoneCard = new("Zones desservies", _zones, "Double-clic : modifier", flushContent: true) { Dock = DockStyle.Top };
        zoneCard.AddAction(addZone);
        TitledCard courierCard = new("Livreurs", _couriers, "Double-clic : modifier", flushContent: true) { Dock = DockStyle.Fill };
        courierCard.AddAction(addCourier);
        Body.Controls.Add(courierCard);
        Body.Controls.Add(zoneCard);
        Shown += async (_, _) => await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        List<DeliveryZoneDto>? zones = null;
        List<CourierDto>? couriers = null;
        if (!await UiRun.RunAsync(this, async () =>
            {
                zones = await _api.GetDeliveryZonesAsync(includeInactive: true);
                couriers = await _api.GetCouriersAsync(includeInactive: true);
            }, "Zones et livreurs")) return;
        _zones.Grid.SetRows((zones ?? []).Select(z => new ZoneRow(z)).ToList());
        _zones.UpdateEmpty();
        _couriers.Grid.SetRows((couriers ?? []).Select(c => new CourierRow(c)).ToList());
        _couriers.UpdateEmpty();
    }

    private async Task EditZoneAsync(DeliveryZoneDto? zone)
    {
        string? name = AppDialogs.Prompt(this, zone is null ? "Nouvelle zone" : "Modifier la zone", "Nom de la zone (quartier, commune)", "Continuer",
            initial: zone?.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        string? feeText = AppDialogs.Prompt(this, "Frais de la zone", "Frais de collecte / livraison (F)", "Continuer", initial: ((int)(zone?.Fee ?? 0)).ToString());
        if (feeText is null || !Theme.TryParseAmount(feeText, out decimal fee) || fee < 0)
        {
            if (feeText is not null) AppDialogs.Error(this, "Frais invalides.");
            return;
        }

        bool active = zone is null || AppDialogs.Confirm(this, "Zone desservie ?", $"La zone « {name.Trim()} » est-elle desservie ?", "Oui, desservie");
        if (await UiRun.RunAsync(this, async () => await _api.SaveDeliveryZoneAsync(zone?.Id, new SaveDeliveryZoneRequest(name.Trim(), fee, zone?.SortOrder ?? 0, active)),
                "Enregistrement de la zone impossible"))
            await ReloadAsync();
    }

    private async Task EditCourierAsync(CourierDto? courier)
    {
        string? name = AppDialogs.Prompt(this, courier is null ? "Nouveau livreur" : "Modifier le livreur", "Nom du livreur", "Continuer", initial: courier?.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        string? phone = AppDialogs.Prompt(this, "Téléphone du livreur", "Téléphone (facultatif)", "Continuer", required: false, initial: courier?.Phone);
        bool active = courier is null || AppDialogs.Confirm(this, "Livreur actif ?", $"« {name.Trim()} » fait-il encore des tournées ?", "Oui, actif");
        if (await UiRun.RunAsync(this, async () => await _api.SaveCourierAsync(courier?.Id, new SaveCourierRequest(name.Trim(), string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(), active)),
                "Enregistrement du livreur impossible"))
            await ReloadAsync();
    }
}

/// <summary>Choix d'un client parmi les résultats d'une recherche.</summary>
public sealed class ClientChoiceDialog : DialogForm
{
    private readonly SelectBox _client = new();

    public ClientChoiceDialog(IReadOnlyList<ClientDto> clients)
        : base("Choisir le client", $"{clients.Count} client(s) trouvé(s)", 560, 320)
    {
        Primary.Text = "Choisir";
        _client.SetChoices(clients.Select(c => new Choice<ClientDto>(c, $"{c.FullName} · {c.Phone}")), clients[0]);
        FormGrid grid = new(1);
        grid.AddField("Client", _client);
        Body.Controls.Add(grid);
        Primary.Click += (_, _) =>
        {
            Result = _client.SelectedValue<ClientDto>();
            DialogResult = Result is null ? DialogResult.None : DialogResult.OK;
        };
    }

    public ClientDto? Result { get; private set; }
}

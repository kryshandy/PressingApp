using Pressing.Core.Dtos;
using Pressing.Core.Entities.Complaints;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

public sealed class ComplaintsView : BaseView
{
    private sealed class ComplaintRow : IPillRow
    {
        public ComplaintRow(ComplaintDto source)
        {
            Source = source;
            Ticket = source.TicketNumber;
            Client = source.ClientName;
            Type = source.Type.ToString();
            Description = source.Description;
            Status = source.Status.ToString();
            Assigned = source.AssignedStaffName ?? "Non affectée";
            Created = source.CreatedAt.ToString("dd/MM/yyyy HH:mm");
            HistoryCount = source.History.Count.ToString();
        }

        public ComplaintDto Source { get; }
        public string Ticket { get; }
        public string Client { get; }
        public string Type { get; }
        public string Description { get; }
        public string Status { get; }
        public string Assigned { get; }
        public string Created { get; }
        public string HistoryCount { get; }

        public (string Text, Color Color)? GetPill(string columnName) =>
            columnName == "status" ? (Status, Source.Status switch
            {
                ComplaintStatus.New => Theme.Amber,
                ComplaintStatus.InProgress => Theme.Blue,
                ComplaintStatus.Resolved => Theme.Green,
                _ => Theme.Red
            }) : null;
    }

    private readonly GridCard _card = new("Aucune réclamation enregistrée.");

    public ComplaintsView(IAppHost host) : base(host)
    {
        PageHeader header = new(
            "Gestion des réclamations",
            "Suivi des incidents clients, affectations et historique");

        header.AddAction("Actualiser", ButtonKind.Secondary, Icons.Refresh,
            async (_, _) => await RunAsync(LoadAsync));

        header.AddAction("Nouvelle réclamation", ButtonKind.Primary, Icons.Add,
            async (_, _) => await RunAsync(CreateAsync));

        ThemedGrid grid = _card.Grid;
        grid.AddText("ticket", "TICKET", nameof(ComplaintRow.Ticket), fixedWidth: 130);
        grid.AddText("client", "CLIENT", nameof(ComplaintRow.Client), 100, minWidth: 130);
        grid.AddText("type", "TYPE", nameof(ComplaintRow.Type), fixedWidth: 105);
        grid.AddText("description", "DESCRIPTION", nameof(ComplaintRow.Description), 150, minWidth: 180);
        grid.AddPill("status", "STATUT", fixedWidth: 110);
        grid.AddText("assigned", "RESPONSABLE", nameof(ComplaintRow.Assigned), 100, minWidth: 130);
        grid.AddText("created", "CRÉÉE LE", nameof(ComplaintRow.Created), fixedWidth: 130);
        grid.AddText("history", "HISTORIQUE", nameof(ComplaintRow.HistoryCount), right: true, fixedWidth: 85);

        grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 &&
                grid.Rows[e.RowIndex].DataBoundItem is ComplaintRow row)
                ShowHistory(row.Source);
        };

        TitledCard list = new(
            "Réclamations enregistrées",
            _card,
            "Double-cliquez sur une réclamation pour consulter son historique",
            flushContent: true);

        SetPage(header, list);
    }

    public override string Title => "Réclamations";

    public override Task LoadAsync() => RefreshListAsync();

    public override Task ReactivateAsync() => LoadAsync();

    private async Task RefreshListAsync()
    {
        List<ComplaintDto>? complaints = await Api.GetComplaintsAsync();

        if (!Alive || complaints is null)
            return;

        _card.Grid.SetRows(complaints.Select(c => new ComplaintRow(c)).ToList());
        _card.UpdateEmpty();
    }

    private async Task CreateAsync()
    {
        string? ticket = AppDialogs.Prompt(
            this, "Nouvelle réclamation", "Numéro du ticket de commande");

        if (string.IsNullOrWhiteSpace(ticket))
            return;

        OrderDto? order = await Api.GetOrderByTicketAsync(ticket.Trim());

        if (order is null)
        {
            AppDialogs.Error(this, "Aucune commande ne correspond à ce ticket.");
            return;
        }

        string? typeText = AppDialogs.Prompt(
            this, "Nature du problème",
            "Saisissez : Stain, Damaged, Lost, Late, MissingItem ou Other");

        if (string.IsNullOrWhiteSpace(typeText) ||
            !Enum.TryParse(typeText.Trim(), true, out ComplaintType type))
        {
            AppDialogs.Info(this, "Saisie invalide", "Le type de réclamation n'est pas reconnu.");
            return;
        }

        string? description = AppDialogs.Prompt(
            this, "Description", "Décrivez le problème",
            multiline: true);

        if (string.IsNullOrWhiteSpace(description))
            return;

        List<Pressing.Core.Dtos.StaffUserDto>? staff = await Api.GetStaffAsync();
        int? assignedId = null;

        if (staff is { Count: > 0 })
        {
            string names = string.Join(", ", staff
                .Where(s => s.IsActive)
                .Select(s => s.FullName));

            string? assignedName = AppDialogs.Prompt(
                this, "Affectation",
                "Nom exact de l'employé responsable (laisser vide pour ne pas affecter)",
                required: false,
                initial: "");

            if (!string.IsNullOrWhiteSpace(assignedName))
            {
                var selected = staff.FirstOrDefault(s =>
                    s.IsActive && string.Equals(
                        s.FullName, assignedName.Trim(),
                        StringComparison.OrdinalIgnoreCase));

                if (selected is null)
                {
                    AppDialogs.Info(this, "Employé introuvable",
                        "Nom non reconnu. Réclamation créée sans affectation. Employés disponibles : " + names);
                }
                else
                {
                    assignedId = selected.Id;
                }
            }
        }

        ComplaintDto? created = await Api.CreateComplaintAsync(
            new CreateComplaintRequest(
                order.Id, null, type, description.Trim(),
                assignedId, "Réclamation créée depuis l'application Desktop."));

        if (created is not null)
        {
            AppDialogs.Info(this, "Réclamation créée",
                $"La réclamation #{created.Id} a été enregistrée.");
            await RefreshListAsync();
        }
    }

    private async void ShowHistory(ComplaintDto complaint)
    {
        string history = complaint.History.Count == 0
            ? "Aucun historique."
            : string.Join(Environment.NewLine + Environment.NewLine,
                complaint.History.OrderByDescending(h => h.CreatedAt).Select(h =>
                    $"{h.CreatedAt:dd/MM/yyyy HH:mm} — {h.NewStatus}" +
                    $"{Environment.NewLine}Employé : {h.StaffName ?? "Non renseigné"}" +
                    $"{Environment.NewLine}{h.Comment ?? ""}"));

        string? action = AppDialogs.Prompt(
            this,
            $"Réclamation #{complaint.Id} — {complaint.TicketNumber}",
            $"Client : {complaint.ClientName}\nType : {complaint.Type}\nDescription : {complaint.Description}\nStatut : {complaint.Status}\nRésolution : {complaint.Resolution ?? "Aucune"}\n\nHISTORIQUE\n{history}\n\nPour modifier, saisissez le nouveau statut : New, InProgress, Resolved ou Rejected.\nLaissez vide pour fermer.",
            required: false,
            multiline: true);

        if (string.IsNullOrWhiteSpace(action))
            return;

        if (!Enum.TryParse(action.Trim(), true, out ComplaintStatus status))
        {
            AppDialogs.Info(this, "Statut invalide",
                "Utilisez New, InProgress, Resolved ou Rejected.");
            return;
        }

        string? resolution = complaint.Resolution;

        if (status == ComplaintStatus.Resolved)
        {
            resolution = AppDialogs.Prompt(
                this, "Résolution de la réclamation",
                "Indiquez la solution apportée",
                multiline: true,
                initial: complaint.Resolution);

            if (string.IsNullOrWhiteSpace(resolution))
                return;
        }

        string? comment = AppDialogs.Prompt(
            this, "Commentaire de suivi",
            "Commentaire à ajouter à l'historique",
            required: false,
            multiline: true);

        ComplaintDto? updated = await Api.UpdateComplaintAsync(
            complaint.Id,
            new UpdateComplaintRequest(
                status,
                resolution,
                complaint.AssignedStaffId,
                comment));

        if (updated is not null)
        {
            AppDialogs.Info(this, "Réclamation mise à jour",
                "Le nouveau statut et son historique ont été enregistrés.");
            await RefreshListAsync();
        }
    }
}

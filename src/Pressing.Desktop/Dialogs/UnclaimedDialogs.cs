using Pressing.Client;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>Sortie d'un article non réclamé (manager) : don, vente ou destruction, tracée et irréversible.</summary>
public sealed class UnclaimedDisposeDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly UnclaimedItemDto _item;
    private readonly SelectBox _method = new();
    private readonly StepperBox _quantity = new();
    private readonly InputBox _amount = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true };
    private readonly InputBox _recipient = new() { MaxLength = 160, PlaceholderText = "Association, acheteur ou prestataire" };
    private readonly InputBox _note = new() { MaxLength = 500, PlaceholderText = "Facultatif" };

    public UnclaimedDisposeDialog(PressingApiClient api, UnclaimedItemDto item)
        : base("Sortie d'un article non réclamé", $"{item.TicketNumber} · {item.CategoryName} · {item.ClientName}", 640, 460)
    {
        _api = api;
        _item = item;
        Primary.Text = "Enregistrer la sortie";
        Primary.Kind = ButtonKind.Danger;
        Primary.IconGlyph = Icons.Check;
        _method.SetChoices(new[]
        {
            new Choice<DisposalMethod>(DisposalMethod.Donated, "Don à une association"),
            new Choice<DisposalMethod>(DisposalMethod.Sold, "Vente"),
            new Choice<DisposalMethod>(DisposalMethod.Destroyed, "Destruction (article inutilisable)")
        }, DisposalMethod.Donated);
        _quantity.Minimum = 1;
        _quantity.Maximum = Math.Max(1, item.RemainingQuantity);
        _quantity.Number = item.RemainingQuantity;
        _amount.Enabled = false;
        _method.SelectedIndexChanged += (_, _) =>
        {
            bool sold = _method.SelectedValue<DisposalMethod>() == DisposalMethod.Sold;
            _amount.Enabled = sold;
            if (!sold) _amount.Text = string.Empty;
        };

        FormGrid grid = new(2);
        grid.Add(new TextLabel
        {
            Text = $"Retard : {item.DaysOverdue} jours · dernier avis le {item.NoticeSentAt:dd/MM/yyyy}. " +
                   "La sortie est définitive et inscrite au journal (date, employé, bénéficiaire).",
            Wrap = true, ForeColor = Theme.TextMuted, Font = Theme.F(9.5f), Height = Theme.S(44)
        }, 2);
        grid.AddField("Mode de sortie", _method);
        grid.AddField("Quantité", _quantity, 1, $"{item.RemainingQuantity} pièce(s) restante(s).");
        grid.AddField("Bénéficiaire / acheteur", _recipient, 2);
        grid.AddField("Montant de la vente", _amount);
        grid.AddField("Note", _note);
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
    }

    private async Task SubmitAsync()
    {
        DisposalMethod method = _method.SelectedValue<DisposalMethod>();
        decimal amount = 0;
        if (method == DisposalMethod.Sold && (!Theme.TryParseAmount(_amount.Text, out amount) || amount <= 0))
        {
            ShowError("Indiquez le montant de la vente.");
            return;
        }

        if (method == DisposalMethod.Donated && string.IsNullOrWhiteSpace(_recipient.Text))
        {
            ShowError("Indiquez qui reçoit le don.");
            return;
        }

        if (!AppDialogs.Confirm(this, "Sortie définitive",
                $"Confirmer la sortie de {_quantity.Number} × {_item.CategoryName} du ticket {_item.TicketNumber} ? Elle ne pourra pas être annulée.",
                "Confirmer", danger: true))
            return;

        ShowError(null);
        var request = new DisposeItemRequest(_quantity.Number, method, amount, _recipient.Text.Trim(), _note.Text.Trim());
        if (await UiRun.RunAsync(this, async () => await _api.DisposeUnclaimedAsync(_item.OrderItemId, request), "Sortie impossible"))
            DialogResult = DialogResult.OK;
    }
}

/// <summary>Registre des sorties d'articles non réclamés (90 derniers jours).</summary>
public sealed class UnclaimedHistoryDialog : DialogForm
{
    private sealed class Row(UnclaimedDisposalDto d)
    {
        public string Date { get; } = d.CreatedAt.ToString("dd/MM/yyyy HH:mm");
        public string Ticket { get; } = d.TicketNumber;
        public string Item { get; } = $"{d.Quantity} × {d.CategoryName}";
        public string Client { get; } = d.ClientName;
        public string Method { get; } = d.Method == DisposalMethod.Sold ? $"{d.MethodLabel} · {Fmt.Money(d.Amount)}" : d.MethodLabel;
        public string Detail { get; } = string.Join(" · ", new[] { d.Recipient, d.Note, d.StaffName }.Where(v => !string.IsNullOrWhiteSpace(v)));
    }

    private readonly PressingApiClient _api;
    private readonly GridCard _grid = new("Aucune sortie sur les 90 derniers jours.");

    public UnclaimedHistoryDialog(PressingApiClient api)
        : base("Registre des sorties", "Articles non réclamés donnés, vendus ou détruits · 90 derniers jours", 760, 560)
    {
        _api = api;
        Primary.Text = "Fermer";
        Primary.DialogResult = DialogResult.OK;
        Secondary.Visible = false;
        ThemedGrid grid = _grid.Grid;
        grid.AddText("date", "DATE", nameof(Row.Date), fixedWidth: 130);
        grid.AddText("ticket", "TICKET", nameof(Row.Ticket), fixedWidth: 130);
        grid.AddText("item", "ARTICLE", nameof(Row.Item), 25, minWidth: 120);
        grid.AddText("client", "CLIENT", nameof(Row.Client), 25, minWidth: 120);
        grid.AddText("method", "SORTIE", nameof(Row.Method), 20, minWidth: 110);
        grid.AddText("detail", "DÉTAIL", nameof(Row.Detail), 30, minWidth: 120);
        grid.SetOptional("client", "detail");
        TitledCard card = new("Sorties", _grid, null, flushContent: true) { Dock = DockStyle.Fill };
        Body.Controls.Add(card);
        Shown += async (_, _) => await UiRun.RunAsync(this, LoadAsync, "Chargement impossible");
    }

    private async Task LoadAsync()
    {
        List<UnclaimedDisposalDto>? rows = await _api.GetUnclaimedDisposalsAsync(DateTime.Today.AddDays(-89), DateTime.Today);
        _grid.Grid.SetRows((rows ?? []).Select(r => new Row(r)).ToList());
        _grid.UpdateEmpty();
    }
}

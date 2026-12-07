using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>Création / modification d'un compte entreprise (hôtel, restaurant, clinique…).</summary>
public sealed class CorporateAccountDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly CorporateAccountDto? _existing;
    private readonly InputBox _name = new() { PlaceholderText = "ex. Hôtel des Lacs", MaxLength = 120 };
    private readonly InputBox _contact = new() { PlaceholderText = "Responsable linge, gouvernante…", MaxLength = 120 };
    private readonly InputBox _phone = new() { MaxLength = 30 };
    private readonly InputBox _email = new() { PlaceholderText = "factures@entreprise.com", MaxLength = 160 };
    private readonly InputBox _address = new() { PlaceholderText = "Adresse imprimée sur les factures", MaxLength = 300 };
    private readonly InputBox _taxId = new() { PlaceholderText = "NIU / RCCM", MaxLength = 60 };
    private readonly InputBox _discount = new() { Suffix = "%", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true, Text = "0" };
    private readonly InputBox _terms = new() { Suffix = "jours", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true, Text = "30" };
    private readonly InputBox _limit = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true, Text = "0" };
    private readonly InputBox _notes = new() { MaxLength = 1000 };
    private readonly ToggleBox _active = new() { Text = "Compte actif (dépôts sur compte autorisés)", Checked = true };

    public CorporateAccountDialog(PressingApiClient api, CorporateAccountDto? existing)
        : base(existing is null ? "Nouveau compte entreprise" : "Modifier le compte entreprise",
            existing?.Name ?? "Remise négociée, délai de paiement et plafond d'encours.", 720, 640)
    {
        _api = api;
        _existing = existing;
        Primary.Text = existing is null ? "Créer le compte" : "Enregistrer";
        Primary.IconGlyph = Icons.Save;

        FormGrid grid = new(2);
        grid.AddField("Raison sociale *", _name, 2);
        grid.AddField("Contact", _contact);
        grid.AddField("Téléphone", _phone);
        grid.AddField("E-mail de facturation", _email);
        grid.AddField("Identifiant fiscal", _taxId);
        grid.AddField("Adresse de facturation", _address, 2);
        grid.AddField("Remise négociée", _discount, 1, "Appliquée à chaque dépôt sur compte (0 à 50 %).");
        grid.AddField("Délai de paiement", _terms, 1, "0 = facture payable à réception.");
        grid.AddField("Plafond d'encours", _limit, 1, "0 = sans plafond.");
        grid.AddField("Notes", _notes);

        if (existing is not null)
        {
            _name.Text = existing.Name;
            _contact.Text = existing.ContactName ?? string.Empty;
            _phone.Text = existing.Phone ?? string.Empty;
            _email.Text = existing.Email ?? string.Empty;
            _address.Text = existing.BillingAddress ?? string.Empty;
            _taxId.Text = existing.TaxId ?? string.Empty;
            _discount.Text = existing.DiscountPercent.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
            _terms.Text = existing.PaymentTermsDays.ToString();
            _limit.AmountValue = existing.CreditLimit;
            _notes.Text = existing.Notes ?? string.Empty;
            _active.Checked = existing.IsActive;
        }

        FlowLayoutPanel flags = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, Theme.S(8), 0, 0) };
        flags.Controls.Add(_active);
        Body.Controls.Add(flags);
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
        Shown += (_, _) => _name.Focus();
    }

    public CorporateAccountDto? Result { get; private set; }

    private static string? Opt(InputBox box) => string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim();

    private async Task SubmitAsync()
    {
        if (string.IsNullOrWhiteSpace(_name.Text))
        {
            ShowError("La raison sociale est obligatoire.");
            _name.Focus();
            return;
        }

        if (!Theme.TryParseAmount(_discount.Text, out decimal discount) || discount < 0 || discount > 50)
        {
            ShowError("La remise doit être comprise entre 0 et 50 %.");
            _discount.Focus();
            return;
        }

        if (!int.TryParse(_terms.Text.Trim(), out int terms) || terms < 0 || terms > 120)
        {
            ShowError("Le délai de paiement doit être compris entre 0 et 120 jours.");
            _terms.Focus();
            return;
        }

        if (!Theme.TryParseAmount(_limit.Text, out decimal limit) || limit < 0)
        {
            ShowError("Le plafond d'encours doit être positif (0 = sans plafond).");
            _limit.Focus();
            return;
        }

        ShowError(null);
        var request = new SaveCorporateAccountRequest(_name.Text.Trim(), Opt(_contact), Opt(_phone), Opt(_email), Opt(_address),
            Opt(_taxId), discount, terms, limit, _active.Checked, Opt(_notes));
        bool ok = await UiRun.RunAsync(this, async () =>
        {
            Result = _existing is null
                ? await _api.CreateCorporateAccountAsync(request)
                : await _api.UpdateCorporateAccountAsync(_existing.Id, request);
        }, "Enregistrement du compte impossible");
        if (ok) DialogResult = DialogResult.OK;
    }
}

/// <summary>Émission d'une facture groupée : période (par défaut le mois précédent) et note facultative.</summary>
public sealed class CorporateInvoiceDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly CorporateAccountDto _account;
    private readonly DateBox _from = new();
    private readonly DateBox _to = new();
    private readonly InputBox _notes = new() { PlaceholderText = "Facultatif : bon de commande, référence interne…", MaxLength = 500 };

    public CorporateInvoiceDialog(PressingApiClient api, CorporateAccountDto account)
        : base("Facturer la période", $"{account.Name} · non facturé : {Fmt.Money(account.Unbilled)}", 600, 420)
    {
        _api = api;
        _account = account;
        Primary.Text = "Émettre la facture";
        Primary.IconGlyph = Icons.Pdf;
        DateTime firstOfMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        // Avant le 5 du mois : on facture le mois précédent ; sinon le mois en cours jusqu'à aujourd'hui.
        _from.Value = DateTime.Today.Day <= 5 ? firstOfMonth.AddMonths(-1) : firstOfMonth;
        _to.Value = DateTime.Today.Day <= 5 ? firstOfMonth.AddDays(-1) : DateTime.Today;

        FormGrid grid = new(2);
        grid.AddField("Du", _from);
        grid.AddField("Au", _to);
        grid.AddField("Note sur la facture", _notes, 2,
            "Regroupe les dépôts sur compte de la période qui ne sont ni annulés, ni déjà facturés, ni soldés.");
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
    }

    public CorporateInvoiceDto? Result { get; private set; }

    private async Task SubmitAsync()
    {
        if (_to.Value.Date < _from.Value.Date)
        {
            ShowError("La fin de période précède son début.");
            return;
        }

        if (_to.Value.Date > DateTime.Today)
        {
            ShowError("La période ne peut pas se terminer dans le futur.");
            return;
        }

        ShowError(null);
        var request = new CreateCorporateInvoiceRequest(_from.Value.Date, _to.Value.Date,
            string.IsNullOrWhiteSpace(_notes.Text) ? null : _notes.Text.Trim());
        bool ok = await UiRun.RunAsync(this, async () => Result = await _api.CreateCorporateInvoiceAsync(_account.Id, request),
            "Émission de la facture impossible");
        if (ok) DialogResult = DialogResult.OK;
    }
}

/// <summary>Règlement (total ou partiel) d'une facture d'entreprise.</summary>
public sealed class CorporatePaymentDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly CorporateInvoiceDto _invoice;
    private readonly InputBox _amount = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true };
    private readonly SelectBox _method = new();
    private readonly InputBox _reference = new() { PlaceholderText = "N° de chèque, de virement, de transaction…", MaxLength = 120 };

    public CorporatePaymentDialog(PressingApiClient api, CorporateInvoiceDto invoice)
        : base("Encaisser la facture", $"{invoice.Number} · {invoice.AccountName}", 600, 440)
    {
        _api = api;
        _invoice = invoice;
        Primary.Text = "Encaisser";
        Primary.IconGlyph = Icons.Money;
        _amount.AmountValue = invoice.Balance;
        _method.SetChoices(Choices.PaymentMethods(includeWallet: false), PaymentMethod.BankTransfer);

        FormGrid grid = new(2);
        grid.Add(Summary.Strip(("Facturé", Fmt.Money(invoice.Total), null), ("Reste à payer", Fmt.Money(invoice.Balance), Theme.Amber),
            ("Échéance", Fmt.Date(invoice.DueDate), invoice.IsOverdue ? Theme.Red : (Color?)null)), 2);
        grid.AddField("Montant reçu *", _amount);
        grid.AddField("Mode de paiement", _method);
        grid.AddField("Référence", _reference, 2, "Le montant est réparti sur les dépôts de la facture, du plus ancien au plus récent.");
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
        Shown += (_, _) => _amount.Focus();
    }

    private async Task SubmitAsync()
    {
        if (!Theme.TryParseAmount(_amount.Text, out decimal amount) || amount <= 0)
        {
            ShowError("Le montant doit être supérieur à 0.");
            return;
        }

        if (amount > _invoice.Balance + 0.005m)
        {
            ShowError($"Le montant dépasse le reste à payer ({Fmt.Money(_invoice.Balance)}).");
            return;
        }

        ShowError(null);
        var request = new PayCorporateInvoiceRequest(amount, _method.SelectedValue<PaymentMethod>(),
            string.IsNullOrWhiteSpace(_reference.Text) ? null : _reference.Text.Trim());
        bool ok = await UiRun.RunAsync(this, async () => await _api.PayCorporateInvoiceAsync(_invoice.Id, request), "Encaissement impossible");
        if (ok) DialogResult = DialogResult.OK;
    }
}

/// <summary>Rattache un client à un compte entreprise (ou l'en détache).</summary>
public sealed class ClientCorporateDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly ClientDto _client;
    private readonly SelectBox _account = new();

    public ClientCorporateDialog(PressingApiClient api, ClientDto client, IReadOnlyList<CorporateAccountDto> accounts)
        : base("Compte entreprise", client.FullName, 560, 340)
    {
        _api = api;
        _client = client;
        Primary.Text = "Enregistrer";
        Primary.IconGlyph = Icons.Save;
        var choices = new List<Choice<int>> { new(0, "Aucun (client particulier)") };
        choices.AddRange(accounts.Where(a => a.IsActive || a.Id == client.CorporateAccountId)
            .Select(a => new Choice<int>(a.Id, a.DiscountPercent > 0 ? $"{a.Name} (−{a.DiscountPercent:0.##} %)" : a.Name)));
        _account.SetChoices(choices, client.CorporateAccountId ?? 0);

        FormGrid grid = new(1);
        grid.AddField("Rattacher à", _account, 1,
            "Le client pourra déposer « sur compte » : remise négociée, retrait sans paiement, facture mensuelle à l'entreprise.");
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
    }

    public ClientDto? Result { get; private set; }

    private async Task SubmitAsync()
    {
        int id = _account.SelectedValue<int>();
        bool ok = await UiRun.RunAsync(this, async () => Result = await _api.SetClientCorporateAccountAsync(_client.Id, id == 0 ? null : id),
            "Rattachement impossible");
        if (ok) DialogResult = DialogResult.OK;
    }
}

using System.Drawing.Printing;
using System.Globalization;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>
/// Assistant de première installation (administrateur) : cinq étapes courtes pour mettre le pressing en service sans
/// technicien. Boutique, fiscalité, tarifs, impression, sécurité ; « Plus tard » ne le repropose plus (il reste
/// accessible dans Paramètres → Boutique).
/// </summary>
public sealed class SetupWizardDialog : DialogForm
{
    private static readonly string[] Titles = ["Votre boutique", "Monnaie et fiscalité", "Tarifs", "Impression", "Sécurité"];

    private readonly PressingApiClient _api;
    private readonly SetupStatusDto _status;
    private readonly List<Control> _pages = [];
    private readonly TextLabel _step = new() { ForeColor = Theme.TextMuted, Font = Theme.F(9.5f) };
    private readonly FlatButton _back;
    private int _index;

    // Étape 1 : boutique
    private readonly InputBox _name = new() { PlaceholderText = "ex. Pressing Éclat", MaxLength = 80 };
    private readonly InputBox _legalName = new() { PlaceholderText = "ex. Pressing Éclat SARL", MaxLength = 120 };
    private readonly InputBox _address = new() { MaxLength = 160 };
    private readonly InputBox _city = new() { MaxLength = 80 };
    private readonly InputBox _phone = new() { MaxLength = 30 };
    private readonly InputBox _email = new() { MaxLength = 160 };

    // Étape 2 : fiscalité
    private readonly InputBox _currency = new() { MaxLength = 10 };
    private readonly InputBox _vat = new() { TextAlign = HorizontalAlignment.Right, Suffix = "%", SelectAllOnFocus = true };
    private readonly InputBox _taxId = new() { MaxLength = 60 };
    private readonly InputBox _register = new() { MaxLength = 60 };

    // Étape 3 : tarifs
    private readonly InputBox _adjust = new() { TextAlign = HorizontalAlignment.Right, Suffix = "%", SelectAllOnFocus = true, Text = "0" };

    // Étape 4 : impression
    private readonly SelectBox _printer = new();
    private readonly SelectBox _paper = new();

    // Étape 5 : sécurité
    private readonly InputBox _current = new() { PasswordChar = '•', IconGlyph = Icons.Key };
    private readonly InputBox _newPassword = new() { PasswordChar = '•', IconGlyph = Icons.Key, PlaceholderText = "8 caractères au moins" };
    private readonly InputBox _confirm = new() { PasswordChar = '•', IconGlyph = Icons.Key };

    public SetupWizardDialog(PressingApiClient api, SetupStatusDto status, IReadOnlyDictionary<string, string> settings)
        : base("Mise en service du pressing", "Quelques réglages pour commencer · modifiables ensuite dans les Paramètres", 760, 560)
    {
        _api = api;
        _status = status;
        Secondary.Text = "Plus tard";
        Secondary.DialogResult = DialogResult.None;
        CancelButton = null;   // Échap ne doit pas ignorer l'assistant par mégarde
        Secondary.Click += async (_, _) => await SkipAsync();
        _back = AddExtraButton("Précédent", ButtonKind.Secondary, Icons.Back);
        _back.Click += (_, _) => Show(_index - 1);
        Primary.Click += async (_, _) => await NextAsync();

        string Get(string key) => settings.TryGetValue(key, out string? v) ? v : string.Empty;
        _name.Text = Get(SettingsKeys.ShopName);
        _legalName.Text = Get(SettingsKeys.ShopLegalName);
        _address.Text = Get(SettingsKeys.ShopAddress);
        _city.Text = Get(SettingsKeys.ShopCity);
        _phone.Text = Get(SettingsKeys.ShopPhone);
        _email.Text = Get(SettingsKeys.ShopEmail);
        _currency.Text = Get(SettingsKeys.Currency) is { Length: > 0 } c ? c : "FCFA";
        _vat.Text = Get(SettingsKeys.InvoiceVatRate) is { Length: > 0 } v ? v : "0";
        _taxId.Text = Get(SettingsKeys.InvoiceTaxId);
        _register.Text = Get(SettingsKeys.InvoiceTradeRegister);

        List<Choice<string>> printers = [new(string.Empty, "Aucune imprimante de tickets (reçus PDF seulement)")];
        try
        {
            printers.AddRange(PrinterSettings.InstalledPrinters.Cast<string>().Select(p => new Choice<string>(p, p)));
        }
        catch (Exception)
        {
            // Service d'impression arrêté : seule l'option « aucune » est proposée.
        }

        _printer.SetChoices(printers, Get(SettingsKeys.TicketPrinterName));
        _paper.SetChoices(new[]
        {
            new Choice<string>("A4", "A4 (210 × 297 mm)"),
            new Choice<string>("A5", "A5 (148 × 210 mm)"),
            new Choice<string>("80mm", "Ticket 80 mm")
        }, Get(SettingsKeys.ReceiptPaperSize) is { Length: > 0 } paper ? paper : "A5");

        BuildPages();
        Show(0);
    }

    private void BuildPages()
    {
        FormGrid shop = new(2);
        shop.AddField("Nom commercial *", _name, 1, "Affiché en tête des reçus, des factures et du site client.");
        shop.AddField("Raison sociale", _legalName);
        shop.AddField("Adresse", _address);
        shop.AddField("Ville", _city);
        shop.AddField("Téléphone", _phone);
        shop.AddField("E-mail", _email);
        AddPage(shop);

        FormGrid tax = new(2);
        tax.AddField("Devise affichée", _currency, 1, "ex. FCFA");
        tax.AddField("Taux de TVA", _vat, 1, "0 = non assujetti · 19.25 au Cameroun, 18 en Côte d'Ivoire.");
        tax.AddField("NIU / compte contribuable", _taxId);
        tax.AddField("RCCM", _register);
        AddPage(tax);

        FormGrid prices = new(1);
        prices.Add(new TextLabel
        {
            Text = $"Le catalogue contient {_status.CategoryCount} catégories d'articles avec des tarifs types. Vous pouvez les relever " +
                   "ou les baisser d'un coup selon votre quartier (arrondi à la dizaine), puis ajuster article par article dans Tarifs.",
            Wrap = true, ForeColor = Theme.TextMuted, Font = Theme.F(9.5f), Height = Theme.S(60)
        });
        prices.AddField("Ajuster tous les tarifs de", _adjust, 1, "ex. 10 pour +10 %, -15 pour -15 % · 0 = garder les tarifs types.");
        AddPage(prices);

        FormGrid print = new(1);
        print.AddField("Imprimante de tickets 80 mm", _printer, 1, "Imprimante thermique du comptoir (ESC/POS).");
        print.AddField("Format des reçus PDF", _paper);
        AddPage(print);

        FormGrid security = new(1);
        if (_status.DefaultAdminPassword)
        {
            security.Add(new TextLabel
            {
                Text = "Le compte administrateur utilise encore le mot de passe d'installation, connu de tous. Choisissez-en un nouveau.",
                Wrap = true, ForeColor = Theme.Amber, Font = Theme.F(9.5f), Height = Theme.S(44)
            });
        }

        security.AddField("Mot de passe actuel", _current);
        security.AddField("Nouveau mot de passe", _newPassword, 1, "Laissez vide pour garder le mot de passe actuel.");
        security.AddField("Confirmation", _confirm);
        AddPage(security);

        // Blocs empilés du bas vers le haut : l'indicateur d'étape est ajouté en dernier pour rester en tête.
        Body.Controls.Add(_step);
    }

    private void AddPage(Control page)
    {
        page.Visible = false;
        _pages.Add(page);
        Body.Controls.Add(page);
    }

    private void Show(int index)
    {
        _index = Math.Clamp(index, 0, _pages.Count - 1);
        for (int i = 0; i < _pages.Count; i++) _pages[i].Visible = i == _index;
        _step.Text = $"Étape {_index + 1} sur {_pages.Count} · {Titles[_index]}";
        _back.Visible = _index > 0;
        Primary.Text = _index == _pages.Count - 1 ? "Terminer" : "Suivant";
        ShowError(null);
    }

    private async Task NextAsync()
    {
        string? error = Validate(_index);
        if (error is not null)
        {
            ShowError(error);
            return;
        }

        if (_index < _pages.Count - 1)
        {
            Show(_index + 1);
            return;
        }

        await FinishAsync();
    }

    /// <summary>Contrôles simples avant de passer à l'étape suivante (le serveur revérifie tout).</summary>
    private string? Validate(int index) => index switch
    {
        0 when string.IsNullOrWhiteSpace(_name.Text) => "Le nom commercial est obligatoire.",
        1 when !TryPercent(_vat.Text, 0, 50, out _) => "Taux de TVA : un pourcentage entre 0 et 50.",
        2 when !TryPercent(_adjust.Text, -50, 200, out _) => "Ajustement des tarifs : entre -50 % et +200 %.",
        4 when _newPassword.Text.Length > 0 && _newPassword.Text.Length < 8 => "Le nouveau mot de passe doit contenir 8 caractères au moins.",
        4 when _newPassword.Text != _confirm.Text => "La confirmation ne correspond pas au nouveau mot de passe.",
        4 when _newPassword.Text.Length > 0 && _current.Text.Length == 0 => "Saisissez le mot de passe actuel pour le changer.",
        _ => null
    };

    private static bool TryPercent(string text, decimal min, decimal max, out decimal value) =>
        decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out value) && value >= min && value <= max;

    private async Task FinishAsync()
    {
        TryPercent(_vat.Text, 0, 50, out decimal vat);
        TryPercent(_adjust.Text, -50, 200, out decimal adjust);
        var settings = new Dictionary<string, string>
        {
            [SettingsKeys.ShopName] = _name.Text.Trim(),
            [SettingsKeys.ShopLegalName] = _legalName.Text.Trim(),
            [SettingsKeys.ShopAddress] = _address.Text.Trim(),
            [SettingsKeys.ShopCity] = _city.Text.Trim(),
            [SettingsKeys.ShopPhone] = _phone.Text.Trim(),
            [SettingsKeys.ShopEmail] = _email.Text.Trim(),
            [SettingsKeys.Currency] = _currency.Text.Trim() is { Length: > 0 } c ? c : "FCFA",
            [SettingsKeys.InvoiceVatRate] = vat.ToString("0.##", CultureInfo.InvariantCulture),
            [SettingsKeys.InvoiceTaxId] = _taxId.Text.Trim(),
            [SettingsKeys.InvoiceTradeRegister] = _register.Text.Trim(),
            [SettingsKeys.TicketPrinterName] = _printer.SelectedValue<string>() ?? string.Empty,
            [SettingsKeys.ReceiptPaperSize] = _paper.SelectedValue<string>() ?? "A5"
        };

        ShowError(null);
        bool ok = await UiRun.RunAsync(this, async () =>
        {
            // Le mot de passe d'abord : s'il est refusé, rien n'est enregistré et l'administrateur corrige.
            if (_newPassword.Text.Length > 0)
                await _api.ChangeStaffPasswordAsync(_current.Text, _newPassword.Text);
            Result = await _api.CompleteSetupAsync(new CompleteSetupRequest(settings, adjust));
        }, "Mise en service impossible");
        if (ok) DialogResult = DialogResult.OK;
    }

    private async Task SkipAsync()
    {
        if (await UiRun.RunAsync(this, async () => await _api.SkipSetupAsync(), "Impossible d'ignorer l'assistant"))
            DialogResult = DialogResult.Cancel;
    }

    public CompleteSetupResponse? Result { get; private set; }
}

using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>
/// Porte-monnaie et forfaits d'un client : solde, mouvements, forfaits achetés, puis recharge, vente de forfait
/// et, pour les managers, retrait, ajustement et annulation d'un forfait.
/// </summary>
public sealed class WalletDialog : DialogForm
{
    private sealed class TxRow(WalletTransactionDto t) : ITintRow
    {
        public string Date { get; } = Fmt.DateTime(t.CreatedAt);
        public string Type { get; } = t.TypeLabel + (t.Method is PaymentMethod.Wallet ? string.Empty : $" · {t.MethodLabel}");
        public string Amount { get; } = (t.Amount > 0 ? "+ " : "− ") + Fmt.Money(Math.Abs(t.Amount));
        public string Balance { get; } = Fmt.Money(t.BalanceAfter);
        public string Detail { get; } = string.Join(" · ", new[] { t.Reference, t.Note, t.StaffName }.Where(v => !string.IsNullOrWhiteSpace(v)));
        public decimal Raw { get; } = t.Amount;

        public Color? GetTint(string columnName) => columnName == "amount" ? (Raw >= 0 ? Theme.Green : Theme.Amber) : null;
    }

    private sealed class PackageRow(ClientPackageDto p) : IPillRow
    {
        public ClientPackageDto Source { get; } = p;
        public string Name { get; } = $"{p.Name} · {p.CategoryName} ({p.ServiceLabel})";
        public string Remaining { get; } = $"{p.RemainingQuantity} / {p.TotalQuantity}";
        public string Expires { get; } = Fmt.Date(p.ExpiresAt);

        public (string Text, Color Color)? GetPill(string columnName) => columnName == "state"
            ? (Source.StatusLabel, Source.IsActive ? Theme.Green : Theme.Slate)
            : null;
    }

    private readonly PressingApiClient _api;
    private readonly int _clientId;
    private readonly bool _manager;
    private readonly Label _balance = new() { AutoSize = true, Font = Theme.Semi(22f), ForeColor = Theme.Accent };
    private readonly GridCard _transactions = new("Aucun mouvement : rechargez le porte-monnaie pour commencer.");
    private readonly GridCard _packages = new("Aucun forfait acheté.");
    private readonly FlatButton _cancelPackage = new() { Text = "Annuler le forfait", Kind = ButtonKind.Secondary, IconGlyph = Icons.Cancel, Enabled = false };
    private WalletDto? _wallet;

    public WalletDialog(PressingApiClient api, ClientDto client, bool manager)
        : base("Porte-monnaie et forfaits", client.FullName, 860, 720)
    {
        _api = api;
        _clientId = client.Id;
        _manager = manager;
        Primary.Text = "Fermer";
        Primary.DialogResult = DialogResult.OK;
        Secondary.Visible = false;
        CancelButton = Primary;

        FlatButton topUp = new() { Text = "Recharger", Kind = ButtonKind.Secondary, IconGlyph = Icons.Money };
        FlatButton sell = new() { Text = "Vendre un forfait", Kind = ButtonKind.Secondary, IconGlyph = Icons.Gift };
        FlatButton withdraw = new() { Text = "Rendre", Kind = ButtonKind.Secondary, IconGlyph = Icons.Refund, Visible = manager };
        FlatButton adjust = new() { Text = "Ajuster", Kind = ButtonKind.Secondary, IconGlyph = Icons.Edit, Visible = manager };
        topUp.Click += async (_, _) => await OpenAsync(new WalletTopUpDialog(_api, _clientId, _manager));
        sell.Click += async (_, _) => await SellAsync();
        withdraw.Click += async (_, _) => await OpenAsync(new WalletWithdrawDialog(_api, _clientId, _wallet?.Balance ?? 0));
        adjust.Click += async (_, _) => await AdjustAsync();
        _cancelPackage.Click += async (_, _) => await CancelPackageAsync();

        ThemedGrid tx = _transactions.Grid;
        tx.AddText("date", "DATE", nameof(TxRow.Date), fixedWidth: 140);
        tx.AddText("type", "MOUVEMENT", nameof(TxRow.Type), 40, minWidth: 160);
        tx.AddText("amount", "MONTANT", nameof(TxRow.Amount), right: true, fixedWidth: 120);
        tx.AddText("balance", "SOLDE", nameof(TxRow.Balance), right: true, fixedWidth: 112);
        tx.AddText("detail", "DÉTAIL", nameof(TxRow.Detail), 60, minWidth: 120);
        tx.SetOptional("detail");
        _transactions.AutoHeightRows = 3;
        _transactions.MaxRows = 6;

        ThemedGrid pk = _packages.Grid;
        pk.AddText("name", "FORFAIT", nameof(PackageRow.Name), 100, minWidth: 200);
        pk.AddText("remaining", "RESTANTS", nameof(PackageRow.Remaining), right: true, fixedWidth: 104);
        pk.AddText("expires", "VALABLE JUSQU'AU", nameof(PackageRow.Expires), fixedWidth: 150);
        pk.AddPill("state", "", fixedWidth: 104);
        pk.SelectionChanged += (_, _) =>
            _cancelPackage.Enabled = _manager && pk.SelectedItem<PackageRow>()?.Source is { CancelledAt: null };
        _packages.AutoHeightRows = 2;
        _packages.MaxRows = 4;

        TitledCard txCard = new("Mouvements", _transactions, null, flushContent: true);
        txCard.AddAction(adjust);
        txCard.AddAction(withdraw);
        txCard.AddAction(topUp);
        TitledCard pkCard = new("Forfaits", _packages, "Consommés automatiquement au dépôt, du plus proche de l'échéance au plus lointain", flushContent: true);
        if (manager) pkCard.AddAction(_cancelPackage);
        pkCard.AddAction(sell);

        FlowLayoutPanel head = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, 0, 0, Theme.S(12)) };
        head.Controls.Add(new Label { AutoSize = true, Text = "SOLDE DISPONIBLE", Font = Theme.FieldLabel, ForeColor = Theme.TextMuted, Margin = new Padding(0, Theme.S(12), Theme.S(12), 0) });
        head.Controls.Add(_balance);
        pkCard.Dock = DockStyle.Top;
        txCard.Dock = DockStyle.Fill;
        Body.Controls.Add(txCard);
        Body.Controls.Add(pkCard);
        Body.Controls.Add(head);
        Shown += async (_, _) => await ReloadAsync();
    }

    /// <summary>Le solde a changé : la fiche client doit être rechargée.</summary>
    public bool Changed { get; private set; }

    private async Task ReloadAsync()
    {
        WalletDto? wallet = null;
        if (!await UiRun.RunAsync(this, async () => wallet = await _api.GetWalletAsync(_clientId), "Porte-monnaie")) return;
        Bind(wallet);
    }

    private void Bind(WalletDto? wallet)
    {
        if (wallet is null) return;
        _wallet = wallet;
        _balance.Text = Fmt.Money(wallet.Balance);
        _transactions.Grid.SetRows(wallet.Transactions.Select(t => new TxRow(t)).ToList());
        _transactions.UpdateEmpty();
        _packages.Grid.SetRows(wallet.Packages.Select(p => new PackageRow(p)).ToList());
        _packages.UpdateEmpty();
        _cancelPackage.Enabled = false;
    }

    private async Task OpenAsync(PrepaidActionDialog dialog)
    {
        using (dialog)
        {
            if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is not null)
            {
                Changed = true;
                Bind(dialog.Result);
            }
        }

        await Task.CompletedTask;
    }

    private async Task SellAsync()
    {
        List<PrepaidPackageDto>? catalog = null;
        if (!await UiRun.RunAsync(this, async () => catalog = await _api.GetPrepaidPackagesAsync(), "Forfaits")) return;
        if (catalog is not { Count: > 0 })
        {
            AppDialogs.Info(this, "Aucun forfait", "Créez d'abord des forfaits dans Administration › Forfaits prépayés.", MessageKind.Info);
            return;
        }

        await OpenAsync(new SellPackageDialog(_api, _clientId, catalog));
    }

    private async Task AdjustAsync()
    {
        string? amountText = AppDialogs.Prompt(this, "Ajuster le porte-monnaie", "Montant (+ pour créditer, − pour débiter)", "Continuer",
            "Correction sans mouvement d'argent, inscrite au journal d'audit.");
        if (amountText is null) return;
        if (!Theme.TryParseAmount(amountText, out decimal amount) || amount == 0)
        {
            AppDialogs.Error(this, "Montant invalide : saisissez par exemple 500 ou -500.");
            return;
        }

        string? note = AppDialogs.Prompt(this, "Motif de l'ajustement", "Motif (obligatoire)", "Ajuster");
        if (string.IsNullOrWhiteSpace(note)) return;
        WalletDto? result = null;
        if (await UiRun.RunAsync(this, async () => result = await _api.AdjustWalletAsync(_clientId, new WalletAdjustRequest(amount, note.Trim())), "Ajustement impossible"))
        {
            Changed = true;
            Bind(result);
        }
    }

    private async Task CancelPackageAsync()
    {
        ClientPackageDto? package = _packages.Grid.SelectedItem<PackageRow>()?.Source;
        if (package is null) return;
        await OpenAsync(new CancelPackageDialog(_api, package));
    }
}

/// <summary>Dialogue d'action du prépayé : renvoie le porte-monnaie à jour.</summary>
public abstract class PrepaidActionDialog(string title, string? subtitle, int width, int height) : DialogForm(title, subtitle, width, height)
{
    public WalletDto? Result { get; protected set; }
}

public sealed class WalletTopUpDialog : PrepaidActionDialog
{
    private readonly PressingApiClient _api;
    private readonly int _clientId;
    private readonly InputBox _amount = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true };
    private readonly InputBox _bonus = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true, Text = "0" };
    private readonly SelectBox _method = new();
    private readonly InputBox _reference = new() { PlaceholderText = "Réf. transaction (facultatif)", MaxLength = 120 };

    public WalletTopUpDialog(PressingApiClient api, int clientId, bool manager)
        : base("Recharger le porte-monnaie", "L'argent reçu entre dans la caisse du jour.", 600, 460)
    {
        _api = api;
        _clientId = clientId;
        Primary.Text = "Recharger";
        Primary.IconGlyph = Icons.Money;
        _method.SetChoices(Choices.PaymentMethods(includeWallet: false), PaymentMethod.Cash);
        FormGrid grid = new(2);
        grid.AddField("Montant reçu *", _amount);
        grid.AddField("Mode de paiement", _method);
        if (manager) grid.AddField("Bonus offert", _bonus, 1, "Ex. 5 000 offerts pour 50 000 rechargés.");
        grid.AddField("Référence", _reference, manager ? 1 : 2);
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

        if (!Theme.TryParseAmount(_bonus.Text, out decimal bonus) || bonus < 0 || bonus > amount)
        {
            ShowError("Le bonus doit être compris entre 0 et le montant rechargé.");
            return;
        }

        ShowError(null);
        var request = new WalletTopUpRequest(amount, _method.SelectedValue<PaymentMethod>(),
            string.IsNullOrWhiteSpace(_reference.Text) ? null : _reference.Text.Trim(), bonus);
        if (await UiRun.RunAsync(this, async () => Result = await _api.TopUpWalletAsync(_clientId, request), "Recharge impossible"))
            DialogResult = DialogResult.OK;
    }
}

public sealed class WalletWithdrawDialog : PrepaidActionDialog
{
    private readonly PressingApiClient _api;
    private readonly int _clientId;
    private readonly decimal _balance;
    private readonly InputBox _amount = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true };
    private readonly SelectBox _method = new();
    private readonly InputBox _note = new() { PlaceholderText = "Motif (facultatif)", MaxLength = 300 };

    public WalletWithdrawDialog(PressingApiClient api, int clientId, decimal balance)
        : base("Rendre au client", $"Solde disponible : {Fmt.Money(balance)} · l'argent rendu sort de la caisse du jour.", 600, 420)
    {
        _api = api;
        _clientId = clientId;
        _balance = balance;
        Primary.Text = "Rendre";
        Primary.Kind = ButtonKind.Danger;
        _amount.AmountValue = balance;
        _method.SetChoices(Choices.PaymentMethods(includeWallet: false), PaymentMethod.Cash);
        FormGrid grid = new(2);
        grid.AddField("Montant rendu *", _amount);
        grid.AddField("Mode", _method);
        grid.AddField("Motif", _note, 2);
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
    }

    private async Task SubmitAsync()
    {
        if (!Theme.TryParseAmount(_amount.Text, out decimal amount) || amount <= 0 || amount > _balance)
        {
            ShowError($"Le montant doit être compris entre 1 et {Fmt.Money(_balance)}.");
            return;
        }

        ShowError(null);
        var request = new WalletWithdrawRequest(amount, _method.SelectedValue<PaymentMethod>(),
            string.IsNullOrWhiteSpace(_note.Text) ? null : _note.Text.Trim());
        if (await UiRun.RunAsync(this, async () => Result = await _api.WithdrawWalletAsync(_clientId, request), "Retrait impossible"))
            DialogResult = DialogResult.OK;
    }
}

public sealed class SellPackageDialog : PrepaidActionDialog
{
    private readonly PressingApiClient _api;
    private readonly int _clientId;
    private readonly SelectBox _package = new();
    private readonly SelectBox _method = new();
    private readonly InputBox _reference = new() { PlaceholderText = "Réf. transaction (facultatif)", MaxLength = 120 };
    private readonly TextLabel _hint = new() { Wrap = true, ForeColor = Theme.TextMuted, Font = Theme.F(9f) };

    public SellPackageDialog(PressingApiClient api, int clientId, IReadOnlyList<PrepaidPackageDto> catalog)
        : base("Vendre un forfait", "Le client paie maintenant ; les articles sont déduits de ses prochains dépôts.", 640, 460)
    {
        _api = api;
        _clientId = clientId;
        Primary.Text = "Vendre";
        Primary.IconGlyph = Icons.Gift;
        _package.SetChoices(catalog.Select(p => new Choice<PrepaidPackageDto>(p, $"{p.Name} — {Fmt.Money(p.Price)}")), catalog[0]);
        _method.SetChoices(Choices.PaymentMethods(includeWallet: false), PaymentMethod.Cash);
        _package.SelectedIndexChanged += (_, _) => UpdateHint();
        FormGrid grid = new(2);
        grid.AddField("Forfait *", _package, 2);
        grid.Add(_hint, 2);
        grid.AddField("Mode de paiement", _method);
        grid.AddField("Référence", _reference);
        Body.Controls.Add(grid);
        UpdateHint();
        Primary.Click += async (_, _) => await SubmitAsync();
    }

    private void UpdateHint()
    {
        PrepaidPackageDto? p = _package.SelectedValue<PrepaidPackageDto>();
        _hint.Text = p is null ? string.Empty
            : $"{p.Quantity} × {p.CategoryName} ({p.ServiceLabel}) · valable {p.ValidityDays} jours" +
              (p.Saving > 0 ? $" · économie de {Fmt.Money(p.Saving)} pour le client" : string.Empty);
    }

    private async Task SubmitAsync()
    {
        PrepaidPackageDto? p = _package.SelectedValue<PrepaidPackageDto>();
        if (p is null)
        {
            ShowError("Choisissez un forfait.");
            return;
        }

        var request = new SellPackageRequest(p.Id, _method.SelectedValue<PaymentMethod>(),
            string.IsNullOrWhiteSpace(_reference.Text) ? null : _reference.Text.Trim());
        if (await UiRun.RunAsync(this, async () => Result = await _api.SellPackageAsync(_clientId, request), "Vente impossible"))
            DialogResult = DialogResult.OK;
    }
}

public sealed class CancelPackageDialog : PrepaidActionDialog
{
    private readonly PressingApiClient _api;
    private readonly ClientPackageDto _package;
    private readonly decimal _max;
    private readonly InputBox _refund = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true };
    private readonly SelectBox _method = new();
    private readonly InputBox _note = new() { PlaceholderText = "Motif (facultatif)", MaxLength = 300 };

    public CancelPackageDialog(PressingApiClient api, ClientPackageDto package)
        : base("Annuler le forfait", $"{package.Name} · {package.RemainingQuantity}/{package.TotalQuantity} article(s) restant(s)", 600, 440)
    {
        _api = api;
        _package = package;
        _max = package.TotalQuantity == 0 ? 0
            : Math.Round(package.PricePaid * package.RemainingQuantity / package.TotalQuantity, 0, MidpointRounding.AwayFromZero);
        Primary.Text = "Annuler le forfait";
        Primary.Kind = ButtonKind.Danger;
        _refund.AmountValue = _max;
        // Porte-monnaie en tête : rembourser en crédit garde l'argent dans la boutique.
        _method.SetChoices(Choices.PaymentMethods().OrderByDescending(c => c.Value == PaymentMethod.Wallet), PaymentMethod.Wallet);
        FormGrid grid = new(2);
        grid.AddField("Remboursement", _refund, 1, $"Au plus {Fmt.Money(_max)} (part non consommée).");
        grid.AddField("Rembourser en", _method);
        grid.AddField("Motif", _note, 2);
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
    }

    private async Task SubmitAsync()
    {
        if (!Theme.TryParseAmount(_refund.Text, out decimal refund) || refund < 0 || refund > _max)
        {
            ShowError($"Le remboursement doit être compris entre 0 et {Fmt.Money(_max)}.");
            return;
        }

        ShowError(null);
        var request = new CancelClientPackageRequest(refund, _method.SelectedValue<PaymentMethod>(),
            string.IsNullOrWhiteSpace(_note.Text) ? null : _note.Text.Trim());
        if (await UiRun.RunAsync(this, async () => Result = await _api.CancelClientPackageAsync(_package.Id, request), "Annulation impossible"))
            DialogResult = DialogResult.OK;
    }
}

/// <summary>Création / modification d'un forfait du catalogue.</summary>
public sealed class PrepaidPackageDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly PrepaidPackageDto? _existing;
    private readonly InputBox _name = new() { PlaceholderText = "ex. Carnet 10 chemises", MaxLength = 120 };
    private readonly SelectBox _category = new();
    private readonly SelectBox _service = new();
    private readonly InputBox _quantity = new() { TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true, Text = "10" };
    private readonly InputBox _price = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true };
    private readonly InputBox _validity = new() { Suffix = "jours", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true, Text = "90" };
    private readonly ToggleBox _active = new() { Text = "Proposé à la vente", Checked = true };
    private readonly TextLabel _hint = new() { Wrap = true, ForeColor = Theme.TextMuted, Font = Theme.F(9f) };

    public PrepaidPackageDialog(PressingApiClient api, IReadOnlyList<CategoryDto> catalog, PrepaidPackageDto? existing)
        : base(existing is null ? "Nouveau forfait" : "Modifier le forfait", "Un nombre d'articles d'une catégorie et d'un service, payé d'avance.", 680, 560)
    {
        _api = api;
        _existing = existing;
        Primary.Text = existing is null ? "Créer" : "Enregistrer";
        Primary.IconGlyph = Icons.Save;
        List<CategoryDto> pieces = catalog.Where(c => !c.IsPerKg && c.IsActive).ToList();
        _category.SetChoices(pieces.Select(c => new Choice<CategoryDto>(c, c.Name)), pieces.FirstOrDefault(c => c.Id == existing?.CategoryId) ?? pieces.FirstOrDefault());
        _category.SelectedIndexChanged += (_, _) => { FillServices(); UpdateHint(); };
        _service.SelectedIndexChanged += (_, _) => UpdateHint();
        _quantity.TextChanged += (_, _) => UpdateHint();
        _price.TextChanged += (_, _) => UpdateHint();
        FillServices();
        if (existing is not null)
        {
            _name.Text = existing.Name;
            _quantity.Text = existing.Quantity.ToString();
            _price.AmountValue = existing.Price;
            _validity.Text = existing.ValidityDays.ToString();
            _active.Checked = existing.IsActive;
            int index = _service.Items.ToList().FindIndex(o => ((Choice<CategoryPriceDto>)o).Value.ServiceType == existing.ServiceType);
            if (index >= 0) _service.SelectedIndex = index;
        }

        FormGrid grid = new(2);
        grid.AddField("Nom *", _name, 2);
        grid.AddField("Catégorie *", _category);
        grid.AddField("Service *", _service);
        grid.AddField("Nombre d'articles *", _quantity);
        grid.AddField("Prix du forfait *", _price);
        grid.AddField("Validité", _validity);
        grid.Add(_active);
        grid.Add(_hint, 2);
        Body.Controls.Add(grid);
        UpdateHint();
        Primary.Click += async (_, _) => await SubmitAsync();
    }

    private void FillServices()
    {
        CategoryDto? category = _category.SelectedValue<CategoryDto>();
        List<CategoryPriceDto> prices = category?.Prices.Where(p => p.IsActive).ToList() ?? [];
        _service.SetChoices(prices.Select(p => new Choice<CategoryPriceDto>(p, $"{p.ServiceLabel} ({Fmt.Money(p.Price)})")),
            prices.FirstOrDefault(p => p.ServiceType == ServiceType.WashAndIron) ?? prices.FirstOrDefault());
    }

    private void UpdateHint()
    {
        CategoryPriceDto? price = _service.SelectedValue<CategoryPriceDto>();
        if (price is null || !int.TryParse(_quantity.Text.Trim(), out int qty) || qty <= 0)
        {
            _hint.Text = string.Empty;
            return;
        }

        decimal catalogValue = price.Price * qty;
        decimal sale = _price.AmountValue;
        _hint.Text = $"Valeur au tarif : {Fmt.Money(catalogValue)}" +
                     (sale > 0 && sale < catalogValue ? $" · remise client {Fmt.Money(catalogValue - sale)} ({(catalogValue - sale) / catalogValue * 100:0} %)" : string.Empty);
    }

    private async Task SubmitAsync()
    {
        CategoryDto? category = _category.SelectedValue<CategoryDto>();
        CategoryPriceDto? price = _service.SelectedValue<CategoryPriceDto>();
        if (string.IsNullOrWhiteSpace(_name.Text) || category is null || price is null)
        {
            ShowError("Le nom, la catégorie et le service sont obligatoires.");
            return;
        }

        if (!int.TryParse(_quantity.Text.Trim(), out int qty) || qty < 1 || qty > 500)
        {
            ShowError("Le nombre d'articles doit être compris entre 1 et 500.");
            return;
        }

        if (!Theme.TryParseAmount(_price.Text, out decimal amount) || amount <= 0)
        {
            ShowError("Le prix doit être supérieur à 0.");
            return;
        }

        if (!int.TryParse(_validity.Text.Trim(), out int days) || days < 1 || days > 730)
        {
            ShowError("La validité doit être comprise entre 1 et 730 jours.");
            return;
        }

        ShowError(null);
        var request = new SavePrepaidPackageRequest(_name.Text.Trim(), category.Id, price.ServiceType, qty, amount, days, _active.Checked);
        bool ok = await UiRun.RunAsync(this, async () =>
        {
            if (_existing is null) await _api.CreatePrepaidPackageAsync(request);
            else await _api.UpdatePrepaidPackageAsync(_existing.Id, request);
        }, "Enregistrement du forfait impossible");
        if (ok) DialogResult = DialogResult.OK;
    }
}

using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>Saisie d'une dépense ; « payée avec les espèces du tiroir » la déduit de la clôture du jour.</summary>
public sealed class ExpenseDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly DateBox _date = new();
    private readonly SelectBox _category = new();
    private readonly InputBox _label = new() { PlaceholderText = "ex. Détergent 20 L, facture ENEO de mars…", MaxLength = 120 };
    private readonly InputBox _amount = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true };
    private readonly SelectBox _method = new();
    private readonly InputBox _supplier = new() { PlaceholderText = "Facultatif", MaxLength = 80 };
    private readonly ToggleBox _fromTill = new() { Text = "Payée avec les espèces du tiroir-caisse", Checked = true };

    public ExpenseDialog(PressingApiClient api)
        : base("Nouvelle dépense", "Achat, charge ou sortie de caisse.", 680, 560)
    {
        _api = api;
        Primary.Text = "Enregistrer";
        Primary.IconGlyph = Icons.Save;
        _date.Value = DateTime.Today;
        _category.SetChoices(ExpenseCategories.All.Select(c => new Choice<string>(c, c)), ExpenseCategories.All[0]);
        _method.SetChoices(Choices.PaymentMethods(includeWallet: false), PaymentMethod.Cash);
        _method.SelectedIndexChanged += (_, _) =>
        {
            bool cash = _method.SelectedValue<PaymentMethod>() == PaymentMethod.Cash;
            _fromTill.Enabled = cash;
            if (!cash) _fromTill.Checked = false;
        };

        FormGrid grid = new(2);
        grid.AddField("Date *", _date);
        grid.AddField("Catégorie *", _category);
        grid.AddField("Libellé *", _label, 2);
        grid.AddField("Montant *", _amount);
        grid.AddField("Mode de paiement", _method);
        grid.AddField("Fournisseur", _supplier, 2);

        FlowLayoutPanel flags = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, Theme.S(4), 0, 0) };
        flags.Controls.Add(_fromTill);
        Body.Controls.Add(flags);
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
        Shown += (_, _) => _label.Focus();
    }

    private async Task SubmitAsync()
    {
        if (string.IsNullOrWhiteSpace(_label.Text))
        {
            ShowError("Le libellé est obligatoire.");
            _label.Focus();
            return;
        }

        if (!Theme.TryParseAmount(_amount.Text, out decimal amount) || amount <= 0)
        {
            ShowError("Le montant doit être supérieur à 0.");
            _amount.Focus();
            return;
        }

        if (_date.Value.Date > DateTime.Today)
        {
            ShowError("La date ne peut pas être dans le futur.");
            return;
        }

        ShowError(null);
        PaymentMethod method = _method.SelectedValue<PaymentMethod>();
        var request = new CreateExpenseRequest(_date.Value.Date, _category.SelectedValue<string>() ?? ExpenseCategories.All[^1],
            _label.Text.Trim(), amount, method, _fromTill.Checked && method == PaymentMethod.Cash,
            string.IsNullOrWhiteSpace(_supplier.Text) ? null : _supplier.Text.Trim());
        bool ok = await UiRun.RunAsync(this, async () => await _api.CreateExpenseAsync(request), "Enregistrement de la dépense impossible");
        if (ok) DialogResult = DialogResult.OK;
    }
}

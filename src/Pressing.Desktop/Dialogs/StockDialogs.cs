using System.Globalization;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>Fiche d'un article de stock (managers) : nom, catégorie, unité, seuil d'alerte.</summary>
public sealed class StockItemDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly StockItemDto? _existing;
    private readonly InputBox _name = new() { PlaceholderText = "ex. Lessive liquide 20 L", MaxLength = 120 };
    private readonly SelectBox _category = new();
    private readonly InputBox _unit = new() { PlaceholderText = "L, kg, pièce, carton…", MaxLength = 20 };
    private readonly InputBox _threshold = new() { TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true, Text = "0" };
    private readonly ToggleBox _active = new() { Text = "Article suivi en stock", Checked = true };

    public StockItemDialog(PressingApiClient api, StockItemDto? existing)
        : base(existing is null ? "Nouvel article de stock" : "Modifier l'article", existing?.Name ?? "Consommable à suivre (détergent, cintres, housses…)", 640, 440)
    {
        _api = api;
        _existing = existing;
        Primary.Text = existing is null ? "Ajouter" : "Enregistrer";
        Primary.IconGlyph = Icons.Save;
        _category.SetChoices(StockCategories.All.Select(c => new Choice<string>(c, c)), existing?.Category ?? StockCategories.All[0]);
        if (existing is not null)
        {
            _name.Text = existing.Name;
            _unit.Text = existing.Unit;
            _threshold.Text = existing.AlertThreshold.ToString("0.##", CultureInfo.GetCultureInfo("fr-FR"));
            _active.Checked = existing.IsActive;
        }

        FormGrid grid = new(2);
        grid.AddField("Nom *", _name, 2);
        grid.AddField("Catégorie", _category);
        grid.AddField("Unité *", _unit);
        grid.AddField("Seuil d'alerte", _threshold, 1, "En dessous, l'article passe « À racheter » · 0 = pas d'alerte.");
        if (existing is not null) grid.Add(_active);
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
        Shown += (_, _) => _name.Focus();
    }

    private async Task SubmitAsync()
    {
        if (string.IsNullOrWhiteSpace(_name.Text) || string.IsNullOrWhiteSpace(_unit.Text))
        {
            ShowError("Le nom et l'unité sont obligatoires.");
            return;
        }

        if (!Theme.TryParseAmount(_threshold.Text, out decimal threshold) || threshold < 0)
        {
            ShowError("Le seuil d'alerte doit être positif.");
            return;
        }

        ShowError(null);
        var request = new SaveStockItemRequest(_name.Text.Trim(), _category.SelectedValue<string>() ?? StockCategories.All[^1],
            _unit.Text.Trim(), threshold, _active.Checked);
        if (await UiRun.RunAsync(this, async () => await _api.SaveStockItemAsync(_existing?.Id, request), "Enregistrement impossible"))
            DialogResult = DialogResult.OK;
    }
}

/// <summary>Mouvement de stock : consommation, achat (avec dépense facultative) ou inventaire.</summary>
public sealed class StockMovementDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly StockItemDto _item;
    private readonly StockMovementType _type;
    private readonly InputBox _quantity = new() { TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true };
    private readonly InputBox _cost = new() { Suffix = "F", TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true };
    private readonly ToggleBox _expense = new() { Text = "Enregistrer aussi la dépense", Checked = true };
    private readonly SelectBox _method = new();
    private readonly ToggleBox _fromTill = new() { Text = "Payé avec les espèces du tiroir-caisse" };
    private readonly InputBox _supplier = new() { PlaceholderText = "Fournisseur (facultatif)", MaxLength = 80 };
    private readonly InputBox _note = new() { PlaceholderText = "Facultatif", MaxLength = 300 };
    private readonly ToggleBox _loss = new() { Text = "Perte ou casse (et non une consommation normale)" };

    public StockMovementDialog(PressingApiClient api, StockItemDto item, StockMovementType type)
        : base(type switch
            {
                StockMovementType.Purchase => "Achat de stock",
                StockMovementType.Adjustment => "Inventaire",
                _ => "Consommation"
            },
            $"{item.Name} · en stock : {item.Quantity:0.##} {item.Unit}", 640, type == StockMovementType.Purchase ? 560 : 400)
    {
        _api = api;
        _item = item;
        _type = type;
        Primary.Text = "Enregistrer";
        Primary.IconGlyph = Icons.Save;
        _quantity.Suffix = item.Unit;
        _quantity.Text = type == StockMovementType.Adjustment ? item.Quantity.ToString("0.##", CultureInfo.GetCultureInfo("fr-FR")) : "1";
        _cost.AmountValue = item.UnitCost;
        _method.SetChoices(Choices.PaymentMethods(includeWallet: false), PaymentMethod.Cash);
        _method.SelectedIndexChanged += (_, _) =>
        {
            bool cash = _method.SelectedValue<PaymentMethod>() == PaymentMethod.Cash;
            _fromTill.Enabled = cash && _expense.Checked;
            if (!cash) _fromTill.Checked = false;
        };
        _expense.CheckedChanged += (_, _) =>
        {
            _method.Enabled = _expense.Checked;
            _supplier.Enabled = _expense.Checked;
            _fromTill.Enabled = _expense.Checked && _method.SelectedValue<PaymentMethod>() == PaymentMethod.Cash;
        };

        FormGrid grid = new(2);
        grid.AddField(type == StockMovementType.Adjustment ? "Quantité comptée *" : "Quantité *", _quantity, 1,
            type == StockMovementType.Adjustment ? "Le stock est remplacé par la quantité réellement comptée." : null);
        if (type == StockMovementType.Purchase)
        {
            grid.AddField("Coût unitaire", _cost);
            grid.Add(_expense, 2);
            grid.AddField("Mode de paiement", _method);
            grid.AddField("Fournisseur", _supplier);
            grid.Add(_fromTill, 2);
        }
        else if (type == StockMovementType.Usage)
        {
            grid.Add(_loss);
        }

        grid.AddField("Note", _note, 2);
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
        Shown += (_, _) => _quantity.Focus();
    }

    public StockItemDto? Result { get; private set; }

    private async Task SubmitAsync()
    {
        if (!Theme.TryParseAmount(_quantity.Text, out decimal quantity) || quantity < 0 || (quantity == 0 && _type != StockMovementType.Adjustment))
        {
            ShowError("La quantité doit être positive.");
            return;
        }

        if (_type == StockMovementType.Usage && quantity > _item.Quantity)
        {
            ShowError($"Il ne reste que {_item.Quantity:0.##} {_item.Unit} : faites d'abord un inventaire si le stock réel diffère.");
            return;
        }

        decimal cost = 0;
        if (_type == StockMovementType.Purchase && (!Theme.TryParseAmount(_cost.Text, out cost) || cost < 0 || (_expense.Checked && cost == 0)))
        {
            ShowError("Indiquez le coût unitaire de l'achat.");
            return;
        }

        ShowError(null);
        StockMovementType type = _type == StockMovementType.Usage && _loss.Checked ? StockMovementType.Loss : _type;
        bool expense = _type == StockMovementType.Purchase && _expense.Checked;
        PaymentMethod method = _method.SelectedValue<PaymentMethod>();
        var request = new StockMovementRequest(type, quantity, cost, string.IsNullOrWhiteSpace(_note.Text) ? null : _note.Text.Trim(),
            expense, method, expense && _fromTill.Checked && method == PaymentMethod.Cash,
            string.IsNullOrWhiteSpace(_supplier.Text) ? null : _supplier.Text.Trim());
        if (await UiRun.RunAsync(this, async () => Result = await _api.MoveStockAsync(_item.Id, request), "Mouvement impossible"))
            DialogResult = DialogResult.OK;
    }
}

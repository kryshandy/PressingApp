using System.Globalization;
using Pressing.Client;
using Pressing.Core.Dtos;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>Objectifs mensuels d'un employé : nombre de dépôts et chiffre d'affaires (0 = aucun objectif).</summary>
public sealed class StaffObjectivesDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly StaffProductivityDto _staff;
    private readonly InputBox _orders = new() { TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true, Suffix = "dépôts" };
    private readonly InputBox _sales = new() { TextAlign = HorizontalAlignment.Right, SelectAllOnFocus = true, Suffix = "F" };

    public StaffObjectivesDialog(PressingApiClient api, StaffProductivityDto staff)
        : base("Objectifs du mois", $"{staff.FullName} · {staff.Role}", 600, 340)
    {
        _api = api;
        _staff = staff;
        Primary.Text = "Enregistrer";
        Primary.IconGlyph = Icons.Save;
        _orders.Text = staff.OrderTarget.ToString(CultureInfo.InvariantCulture);
        _sales.AmountValue = staff.SalesTarget;

        FormGrid grid = new(2);
        grid.AddField("Dépôts par mois", _orders, 1, "Commandes enregistrées par l'employé · 0 = aucun objectif.");
        grid.AddField("Chiffre d'affaires par mois", _sales, 1, "Total des commandes enregistrées · 0 = aucun objectif.");
        Body.Controls.Add(grid);
        Primary.Click += async (_, _) => await SubmitAsync();
        Shown += (_, _) => _orders.Focus();
    }

    public StaffProductivityDto? Result { get; private set; }

    private async Task SubmitAsync()
    {
        if (!int.TryParse(_orders.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int orders) || orders < 0)
        {
            ShowError("L'objectif de dépôts doit être un nombre entier positif.");
            return;
        }

        if (!Theme.TryParseAmount(_sales.Text, out decimal sales) || sales < 0)
        {
            ShowError("L'objectif de chiffre d'affaires doit être un montant positif.");
            return;
        }

        ShowError(null);
        if (await UiRun.RunAsync(this, async () =>
                Result = await _api.SetStaffObjectivesAsync(_staff.StaffId, new StaffObjectivesRequest(orders, sales)),
                "Enregistrement impossible"))
            DialogResult = DialogResult.OK;
    }
}

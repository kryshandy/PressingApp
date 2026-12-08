using System.Globalization;
using Pressing.Client;
using Pressing.Core.Dtos;
using Pressing.Desktop.Dialogs;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

/// <summary>
/// Équipe et objectifs : activité du mois par employé (dépôts, articles, chiffre d'affaires, encaissements, retraits)
/// et avancement de ses objectifs mensuels, comparé à la part du mois écoulée.
/// </summary>
public sealed class ProductivityView : BaseView
{
    private sealed class StaffRow(StaffProductivityDto s, decimal expected) : IPillRow, ITintRow
    {
        public StaffProductivityDto Source { get; } = s;
        public string Name { get; } = s.IsActive ? s.FullName : s.FullName + " (inactif)";
        public string Role { get; } = s.Role;
        public string Orders { get; } = s.OrderTarget > 0 ? $"{s.Orders} / {s.OrderTarget}" : s.Orders.ToString(CultureInfo.CurrentCulture);
        public string Items { get; } = s.Items.ToString(CultureInfo.CurrentCulture);
        public string Sales { get; } = Fmt.Money(s.Sales);
        public string Target { get; } = s.SalesTarget > 0 ? Fmt.Money(s.SalesTarget) : "—";
        public string Collected { get; } = Fmt.Money(s.Collected);
        public string Pickups { get; } = s.Pickups.ToString(CultureInfo.CurrentCulture);
        public string Average { get; } = s.Orders > 0 ? Fmt.Money(s.AverageTicket) : "—";

        /// <summary>Avancement le plus bas des objectifs fixés ; null sans objectif.</summary>
        private decimal? Progress { get; } = new[] { s.OrderProgress, s.SalesProgress }.Where(p => p.HasValue).Min();

        public (string Text, Color Color)? GetPill(string columnName) => columnName != "progress" ? null
            : Progress is not decimal p ? ("Sans objectif", Theme.Slate)
            : p >= 100 ? ($"{p:0} % · atteint", Theme.Green)
            : p >= expected - 10 ? ($"{p:0} % · en bonne voie", Theme.Blue)
            : ($"{p:0} % · en retard", Theme.Amber);

        public Color? GetTint(string columnName) => !Source.IsActive ? Theme.TextFaint : null;
    }

    private readonly SelectBox _month = new();
    private readonly StatCard _orders = new("Dépôts", "—", Theme.Accent, "Commandes enregistrées");
    private readonly StatCard _items = new("Articles", "—", Theme.Blue, "Articles déposés");
    private readonly StatCard _sales = new("Chiffre d'affaires", "—", Theme.Green, "Commandes du mois");
    private readonly StatCard _collected = new("Encaissé", "—", Theme.Violet, "Remboursements déduits");
    private readonly GridCard _staff = new("Aucune activité enregistrée ce mois-ci.");
    private readonly TitledCard _staffCard;
    private readonly FlatButton _objectives = new() { Text = "Objectifs", Kind = ButtonKind.Secondary, IconGlyph = Icons.Edit, Enabled = false };

    public ProductivityView(IAppHost host) : base(host)
    {
        PageHeader header = new("Équipe et objectifs", "Activité de chaque employé sur le mois et avancement de ses objectifs");
        header.AddAction("Actualiser", ButtonKind.Secondary, Icons.Refresh, async (_, _) => await RunAsync(LoadAsync));

        DateTime first = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        _month.SetChoices(Enumerable.Range(0, 12).Select(i => first.AddMonths(-i))
            .Select(m => new Choice<string>(m.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                CultureInfo.GetCultureInfo("fr-FR").TextInfo.ToTitleCase(m.ToString("MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"))))),
            first.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        _month.SelectedIndexChanged += async (_, _) => await RunAsync(LoadAsync);

        ThemedGrid grid = _staff.Grid;
        grid.AddText("name", "EMPLOYÉ", nameof(StaffRow.Name), 30, minWidth: 160);
        grid.AddText("role", "RÔLE", nameof(StaffRow.Role), fixedWidth: 120);
        grid.AddText("orders", "DÉPÔTS", nameof(StaffRow.Orders), right: true, fixedWidth: 100);
        grid.AddText("items", "ARTICLES", nameof(StaffRow.Items), right: true, fixedWidth: 90);
        grid.AddText("sales", "CA", nameof(StaffRow.Sales), right: true, fixedWidth: 120);
        grid.AddText("target", "OBJECTIF CA", nameof(StaffRow.Target), right: true, fixedWidth: 120);
        grid.AddText("collected", "ENCAISSÉ", nameof(StaffRow.Collected), right: true, fixedWidth: 120);
        grid.AddText("pickups", "RETRAITS", nameof(StaffRow.Pickups), right: true, fixedWidth: 90);
        grid.AddText("average", "PANIER MOYEN", nameof(StaffRow.Average), right: true, fixedWidth: 120);
        grid.AddPill("progress", "AVANCEMENT", fixedWidth: 180);
        grid.SetOptional("role", "items", "pickups", "average", "target");
        grid.SelectionChanged += (_, _) => _objectives.Enabled = grid.SelectedItem<StaffRow>() is not null;
        grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await EditObjectivesAsync(); };
        _objectives.Click += async (_, _) => await EditObjectivesAsync();

        _staffCard = new TitledCard("Employés", _staff, "Double-clic : fixer les objectifs du mois", flushContent: true);
        _staffCard.AddAction(_objectives);

        VStack page = new VStack()
            .Add(new GridRow().Add(_orders, 3).Add(_items, 3).Add(_sales, 3).Add(_collected, 3))
            .Add(_staffCard);
        GridRow filters = new GridRow(40).Add(_month, 3);
        SetPage(header, page, scroll: true, toolbar: filters);
    }

    public override string Title => "Équipe et objectifs";

    public override async Task LoadAsync()
    {
        ProductivityReportDto? report = await Api.GetProductivityAsync(_month.SelectedValue<string>());
        if (!Alive || report is null) return;
        _orders.Set(report.TotalOrders.ToString(CultureInfo.CurrentCulture));
        _items.Set(report.TotalItems.ToString(CultureInfo.CurrentCulture));
        _sales.Set(Fmt.Money(report.TotalSales));
        _collected.Set(Fmt.Money(report.TotalCollected));
        _staffCard.Subtitle = report.ExpectedProgress >= 100
            ? "Mois terminé · double-clic : fixer les objectifs"
            : $"{report.ExpectedProgress:0} % du mois écoulé · « en bonne voie » = avancement proche de ce rythme";

        _staff.Grid.SetRows(report.Staff.Select(s => new StaffRow(s, report.ExpectedProgress)).ToList());
        _staff.UpdateEmpty();
        _objectives.Enabled = false;
    }

    private async Task EditObjectivesAsync()
    {
        StaffProductivityDto? staff = _staff.Grid.SelectedItem<StaffRow>()?.Source;
        if (staff is null) return;
        using StaffObjectivesDialog dialog = new(Api, staff);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Host.Toast($"Objectifs de {staff.FullName} enregistrés.");
            await RunAsync(LoadAsync);
        }
    }
}

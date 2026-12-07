using Pressing.Client;
using Pressing.Core.Dtos;
using Pressing.Desktop.Dialogs;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

/// <summary>Catalogue des forfaits prépayés (« carnet 10 chemises ») vendus depuis la fiche client.</summary>
public sealed class PrepaidPackagesView : BaseView
{
    private sealed class PackageRow(PrepaidPackageDto p) : IPillRow
    {
        public PrepaidPackageDto Source { get; } = p;
        public string Name { get; } = p.Name;
        public string Content { get; } = $"{p.Quantity} × {p.CategoryName} ({p.ServiceLabel})";
        public string Price { get; } = Fmt.Money(p.Price);
        public string Saving { get; } = p.Saving > 0 ? "− " + Fmt.Money(p.Saving) : "—";
        public string Validity { get; } = $"{p.ValidityDays} jours";

        public (string Text, Color Color)? GetPill(string columnName) =>
            columnName == "state" ? (Source.IsActive ? ("En vente", Theme.Green) : ("Retiré", Theme.Slate)) : null;
    }

    private readonly GridCard _card = new("Aucun forfait. Créez le premier avec « Nouveau forfait ».");
    private readonly FlatButton _edit = new() { Text = "Modifier", Kind = ButtonKind.Secondary, IconGlyph = Icons.Edit, Enabled = false };

    public PrepaidPackagesView(IAppHost host) : base(host)
    {
        PageHeader header = new("Forfaits prépayés", "Carnets payés d'avance : trésorerie immédiate et clients fidèles. Vente depuis la fiche client › Porte-monnaie.");
        header.AddAction("Actualiser", ButtonKind.Secondary, Icons.Refresh, async (_, _) => await RunAsync(LoadAsync));
        header.AddAction("Nouveau forfait", ButtonKind.Primary, Icons.Add, async (_, _) => await EditAsync(null));

        ThemedGrid grid = _card.Grid;
        grid.AddText("name", "FORFAIT", nameof(PackageRow.Name), 40, minWidth: 160);
        grid.AddText("content", "CONTENU", nameof(PackageRow.Content), 60, minWidth: 180);
        grid.AddText("price", "PRIX", nameof(PackageRow.Price), right: true, fixedWidth: 120);
        grid.AddText("saving", "REMISE CLIENT", nameof(PackageRow.Saving), right: true, fixedWidth: 140);
        grid.AddText("validity", "VALIDITÉ", nameof(PackageRow.Validity), right: true, fixedWidth: 110);
        grid.AddPill("state", "", fixedWidth: 110);
        grid.SetOptional("saving", "validity");
        grid.SelectionChanged += (_, _) => _edit.Enabled = grid.SelectedItem<PackageRow>() is not null;
        grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await EditAsync(grid.SelectedItem<PackageRow>()?.Source); };
        _edit.Click += async (_, _) => await EditAsync(_card.Grid.SelectedItem<PackageRow>()?.Source);

        TitledCard list = new("Catalogue", _card, "Un forfait couvre le prix de base des articles ; l'express reste facturé.", flushContent: true);
        list.AddAction(_edit);
        SetPage(header, list);
    }

    public override string Title => "Forfaits prépayés";

    public override async Task LoadAsync()
    {
        List<PrepaidPackageDto>? rows = await Api.GetPrepaidPackagesAsync(includeInactive: true);
        if (!Alive) return;
        _card.Grid.SetRows((rows ?? []).Select(r => new PackageRow(r)).ToList());
        _card.UpdateEmpty();
        _edit.Enabled = false;
    }

    private async Task EditAsync(PrepaidPackageDto? existing)
    {
        List<CategoryDto>? catalog = null;
        if (!await RunAsync(async () => catalog = await Api.GetCatalogAsync(), "Catalogue")) return;
        using PrepaidPackageDialog dialog = new(Api, catalog ?? [], existing);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Host.Toast(existing is null ? "Forfait créé." : "Forfait enregistré.");
            await RunAsync(LoadAsync);
        }
    }
}

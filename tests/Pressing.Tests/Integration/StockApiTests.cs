using System.Net;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Stock de consommables : fiches réservées aux managers, achats, consommations et inventaire, stock jamais négatif,
/// alerte de seuil, achat enregistré en dépense (sortie de caisse) et synthèse du mois.
/// </summary>
[Collection("Api")]
public class StockApiTests
{
    private static SaveStockItemRequest Lessive(decimal threshold = 5) =>
        new("Lessive liquide 20 L", "Détergents et lessives", "L", threshold, true);

    [Fact]
    public async Task Achats_consommations_inventaire_et_alerte_de_seuil()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        PressingApiClient cashier = await factory.CashierAsync();

        var interdit = await Assert.ThrowsAsync<ApiException>(() => cashier.SaveStockItemAsync(null, Lessive()));
        Assert.Equal(HttpStatusCode.Forbidden, interdit.StatusCode);
        StockItemDto item = (await manager.SaveStockItemAsync(null, Lessive(threshold: 5)))!;
        Assert.True(item.IsLow);   // stock à 0 sous le seuil

        item = (await cashier.MoveStockAsync(item.Id, new StockMovementRequest(StockMovementType.Purchase, 20, 1500, "Carton de 20 L")))!;
        Assert.Equal(20, item.Quantity);
        Assert.Equal(1500, item.UnitCost);
        Assert.False(item.IsLow);

        item = (await cashier.MoveStockAsync(item.Id, new StockMovementRequest(StockMovementType.Usage, 16, 0, null)))!;
        Assert.Equal(4, item.Quantity);
        Assert.True(item.IsLow);
        Assert.Contains((await manager.GetNotificationsAsync())!, n => n.Title == "Stock bas" && n.Message.Contains("Lessive"));

        var negatif = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.MoveStockAsync(item.Id, new StockMovementRequest(StockMovementType.Usage, 10, 0, null)));
        Assert.Contains("Stock insuffisant", negatif.Message);

        // Inventaire : le stock compté remplace le stock théorique ; le mouvement garde l'écart.
        item = (await cashier.MoveStockAsync(item.Id, new StockMovementRequest(StockMovementType.Adjustment, 3.5m, 0, "Inventaire du soir")))!;
        Assert.Equal(3.5m, item.Quantity);
        StockMovementDto last = (await cashier.GetStockMovementsAsync(item.Id, DateTime.Today, DateTime.Today))![0];
        Assert.Equal(-0.5m, last.Quantity);
        Assert.Equal(StockMovementType.Adjustment, last.Type);

        StockSummaryDto summary = (await cashier.GetStockSummaryAsync())!;
        Assert.Equal(30000, summary.PurchasedThisMonth);
        Assert.Equal(16 * 1500, summary.UsedValueThisMonth);
        Assert.Equal(1, summary.LowCount);
    }

    [Fact]
    public async Task Achat_enregistre_en_depense_et_sortie_de_caisse()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        PressingApiClient cashier = await factory.CashierAsync();
        StockItemDto item = (await manager.SaveStockItemAsync(null, new SaveStockItemRequest("Cintres métal", "Cintres", "pièce", 50, true)))!;
        CashClosingPreviewDto before = (await cashier.PreviewCashClosingAsync(DateTime.Today))!;

        var sansCout = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.MoveStockAsync(item.Id, new StockMovementRequest(StockMovementType.Purchase, 100, 0, null, CreateExpense: true)));
        Assert.Equal(HttpStatusCode.BadRequest, sansCout.StatusCode);

        await cashier.MoveStockAsync(item.Id, new StockMovementRequest(StockMovementType.Purchase, 200, 25, null,
            CreateExpense: true, ExpenseMethod: PaymentMethod.Cash, ExpenseFromTill: true, Supplier: "Marché central"));

        ExpenseDto expense = Assert.Single((await cashier.GetExpensesAsync(DateTime.Today, DateTime.Today))!,
            e => e.Label.StartsWith("Cintres métal"));
        Assert.Equal(5000, expense.Amount);
        Assert.Equal("Produits et consommables", expense.Category);
        Assert.True(expense.FromTill);
        CashClosingPreviewDto after = (await cashier.PreviewCashClosingAsync(DateTime.Today))!;
        Assert.Equal(before.CashExpenses + 5000, after.CashExpenses);
        Assert.NotNull((await cashier.GetStockMovementsAsync(item.Id, DateTime.Today, DateTime.Today))![0].ExpenseId);
    }
}

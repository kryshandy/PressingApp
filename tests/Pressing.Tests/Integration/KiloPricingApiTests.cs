using System.Net;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Core.Services;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Tarification au kilo : catégorie facturée au poids, poids minimum, express au kilo, refus d'un poids absent
/// ou appliqué à un article à la pièce, et totaux identiques entre devis, dépôt et reçu.
/// </summary>
[Collection("Api")]
public class KiloPricingApiTests
{
    [Fact]
    public async Task Article_au_kilo_facture_le_poids_pese_et_le_minimum()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        CategoryDto kilo = await TestData.KiloCategoryAsync(manager, minimumKg: 3);
        Assert.True(kilo.IsPerKg);
        Assert.Equal(3, kilo.MinimumKg);

        PressingApiClient cashier = await factory.CashierAsync();
        ClientDto client = await TestData.ClientAsync(cashier, "Kilo");
        var items = new List<CreateOrderItemRequest>
        {
            // 4,5 kg à 800 F/kg = 3 600 F ; 2 sacs.
            new(kilo.Id, ServiceType.Washing, 2, null, false, null, "Draps et serviettes", null, 4.5m),
            // 1,2 kg pesé mais 3 kg minimum, en express : (1 200 + 400) × 3 = 4 800 F, dont 1 200 F d'express.
            new(kilo.Id, ServiceType.WashAndIron, 1, null, true, null, null, null, 1.2m),
            await TestData.ShirtsAsync(cashier, 2)
        };

        OrderQuoteDto quote = (await cashier.QuoteOrderAsync(new OrderQuoteRequest(items, false, DeliveryType.StorePickup, 0, 0, null, 0, client.Id)))!;
        OrderDto order = (await cashier.CreateOrderAsync(TestData.Order(client.Id, items)))!;

        OrderItemDto washed = order.Items.Single(i => i.ServiceType == ServiceType.Washing && i.CategoryId == kilo.Id);
        Assert.Equal(4.5m, washed.WeightKg);
        Assert.Equal(4.5m, washed.BilledWeightKg);
        Assert.Equal(3600, washed.LineTotal);
        Assert.Equal("4,5 kg", washed.QuantityText);

        OrderItemDto minimum = order.Items.Single(i => i.ServiceType == ServiceType.WashAndIron && i.CategoryId == kilo.Id);
        Assert.Equal(1.2m, minimum.WeightKg);
        Assert.Equal(3m, minimum.BilledWeightKg);
        Assert.Equal(4800, minimum.LineTotal);

        decimal shirts = order.Items.Single(i => i.CategoryId != kilo.Id).LineTotal;
        Assert.Equal(3600 + 3600 + shirts, order.Subtotal);
        Assert.Equal(1200, order.ExpressTotal);
        Assert.Equal(order.Subtotal + order.ExpressTotal, order.Total);
        Assert.Equal(quote.Total, order.Total);
        Assert.Equal(order.Items.Sum(i => i.LineTotal), order.Total);
    }

    [Fact]
    public async Task Poids_obligatoire_au_kilo_et_interdit_a_la_piece()
    {
        using var factory = new ApiFactory();
        CategoryDto kilo = await TestData.KiloCategoryAsync(await factory.ManagerAsync());
        PressingApiClient cashier = await factory.CashierAsync();
        ClientDto client = await TestData.ClientAsync(cashier, "Poids");

        var sansPoids = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateOrderAsync(TestData.Order(client.Id,
            [new CreateOrderItemRequest(kilo.Id, ServiceType.Washing, 1, null, false, null, null, null)])));
        Assert.Equal(HttpStatusCode.BadRequest, sansPoids.StatusCode);
        Assert.Contains("poids", sansPoids.Message);

        var tropLourd = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateOrderAsync(TestData.Order(client.Id,
            [new CreateOrderItemRequest(kilo.Id, ServiceType.Washing, 1, null, false, null, null, null, LinePricing.MaxWeightKg + 1)])));
        Assert.Equal(HttpStatusCode.BadRequest, tropLourd.StatusCode);

        CreateOrderItemRequest chemise = await TestData.ShirtsAsync(cashier);
        var piece = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateOrderAsync(TestData.Order(client.Id,
            [chemise with { WeightKg = 2 }])));
        Assert.Contains("pièce", piece.Message);
    }

    [Fact]
    public async Task Minimum_hors_limites_refuse_et_ignore_pour_une_categorie_a_la_piece()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        var refus = await Assert.ThrowsAsync<ApiException>(() => TestData.KiloCategoryAsync(manager, minimumKg: 250));
        Assert.Equal(HttpStatusCode.BadRequest, refus.StatusCode);

        CategoryDto kilo = await TestData.KiloCategoryAsync(manager, minimumKg: 2);
        CategoryDto piece = (await manager.UpdateCategoryAsync(kilo.Id, new UpdateCategoryRequest(
            kilo.Name, kilo.Icon, kilo.SortOrder, true, [], PricingUnit.Piece, 5)))!;
        Assert.False(piece.IsPerKg);
        Assert.Equal(0, piece.MinimumKg);
        // Mise à jour sans préciser le mode : il est conservé.
        CategoryDto kept = (await manager.UpdateCategoryAsync(kilo.Id, new UpdateCategoryRequest(kilo.Name, kilo.Icon, 1, true, [])))!;
        Assert.False(kept.IsPerKg);
    }

    [Theory]
    [InlineData(1000, 1, 2.345, 2350)]   // poids arrondi au centième : 2,35 kg × 1 000 = 2 350
    [InlineData(750, 1, 1.33, 998)]      // arrondi du montant à l'unité monétaire
    [InlineData(1500, 3, 0, 4500)]       // à la pièce
    public void Calcul_d_une_ligne(double unit, int quantity, double measuredKg, double expected)
    {
        decimal kg = (decimal)measuredKg;
        decimal billed = kg > 0 ? LinePricing.BillableWeight(kg, 0) : 0;
        Assert.Equal((decimal)expected, LinePricing.Total((decimal)unit, 0, false, quantity, billed));
    }
}

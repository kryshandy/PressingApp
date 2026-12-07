using System.Net;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Prépayé : recharge (avec bonus réservé aux managers), paiement par porte-monnaie, remboursement recrédité,
/// effet sur la clôture de caisse, forfaits vendus, consommés au dépôt et restitués à l'annulation.
/// </summary>
[Collection("Api")]
public class PrepaidApiTests
{
    [Fact]
    public async Task Recharge_paiement_par_porte_monnaie_et_caisse_du_jour()
    {
        using var factory = new ApiFactory();
        PressingApiClient cashier = await factory.CashierAsync();
        ClientDto client = await TestData.ClientAsync(cashier, "Prepaye");
        CashClosingPreviewDto before = (await cashier.PreviewCashClosingAsync(DateTime.Today))!;

        var bonus = await Assert.ThrowsAsync<ApiException>(() => cashier.TopUpWalletAsync(client.Id, new WalletTopUpRequest(10000, PaymentMethod.Cash, null, 1000)));
        Assert.Contains("manager", bonus.Message);
        var viaWallet = await Assert.ThrowsAsync<ApiException>(() => cashier.TopUpWalletAsync(client.Id, new WalletTopUpRequest(10000, PaymentMethod.Wallet, null)));
        Assert.Equal(HttpStatusCode.BadRequest, viaWallet.StatusCode);

        WalletDto wallet = (await cashier.TopUpWalletAsync(client.Id, new WalletTopUpRequest(10000, PaymentMethod.Cash, "REC-1")))!;
        Assert.Equal(10000, wallet.Balance);
        wallet = (await (await factory.ManagerAsync()).TopUpWalletAsync(client.Id, new WalletTopUpRequest(5000, PaymentMethod.MobileMoney, null, 500)))!;
        Assert.Equal(15500, wallet.Balance);
        Assert.Contains(wallet.Transactions, t => t.Type == WalletTransactionType.Bonus && t.Amount == 500);

        // Dépôt réglé entièrement par le porte-monnaie.
        var items = new List<CreateOrderItemRequest> { await TestData.ShirtsAsync(cashier, 3) };
        OrderDto order = (await cashier.CreateOrderAsync(TestData.Order(client.Id, items) with { DepositAmount = 0 }))!;
        PaymentDto payment = (await cashier.AddPaymentAsync(order.Id, new AddPaymentRequest(order.Total, PaymentMethod.Wallet, null, null, null)))!;
        Assert.Equal(PaymentMethod.Wallet, payment.Method);
        Assert.Equal(15500 - order.Total, (await cashier.GetWalletAsync(client.Id))!.Balance);

        // Caisse : la recharge en espèces est de l'argent reçu ; le paiement par porte-monnaie ne l'est pas.
        CashClosingPreviewDto after = (await cashier.PreviewCashClosingAsync(DateTime.Today))!;
        Assert.Equal(before.ExpectedCash + 10000, after.ExpectedCash);
        Assert.Equal(before.ExpectedMobileMoney + 5000, after.ExpectedMobileMoney);

        // Solde insuffisant.
        OrderDto big = (await cashier.CreateOrderAsync(TestData.Order(client.Id, [await TestData.ShirtsAsync(cashier, 50)])))!;
        var insuffisant = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.AddPaymentAsync(big.Id, new AddPaymentRequest(big.Total, PaymentMethod.Wallet, null, null, null)));
        Assert.Contains("insuffisant", insuffisant.Message);

        // Annulation : le paiement par porte-monnaie est recrédité sur le porte-monnaie.
        await (await factory.ManagerAsync()).CancelOrderAsync(order.Id, "Erreur de saisie");
        Assert.Equal(15500, (await cashier.GetWalletAsync(client.Id))!.Balance);
    }

    [Fact]
    public async Task Retrait_et_ajustement_reserves_aux_managers()
    {
        using var factory = new ApiFactory();
        PressingApiClient cashier = await factory.CashierAsync();
        PressingApiClient manager = await factory.ManagerAsync();
        ClientDto client = await TestData.ClientAsync(cashier, "Retrait");
        await cashier.TopUpWalletAsync(client.Id, new WalletTopUpRequest(3000, PaymentMethod.Cash, null));

        var interdit = await Assert.ThrowsAsync<ApiException>(() => cashier.WithdrawWalletAsync(client.Id, new WalletWithdrawRequest(1000, PaymentMethod.Cash, null)));
        Assert.Equal(HttpStatusCode.Forbidden, interdit.StatusCode);
        var trop = await Assert.ThrowsAsync<ApiException>(() => manager.WithdrawWalletAsync(client.Id, new WalletWithdrawRequest(5000, PaymentMethod.Cash, null)));
        Assert.Equal(HttpStatusCode.BadRequest, trop.StatusCode);

        WalletDto wallet = (await manager.WithdrawWalletAsync(client.Id, new WalletWithdrawRequest(1000, PaymentMethod.Cash, "Départ")))!;
        Assert.Equal(2000, wallet.Balance);
        wallet = (await manager.AdjustWalletAsync(client.Id, new WalletAdjustRequest(-500, "Geste commercial annulé")))!;
        Assert.Equal(1500, wallet.Balance);
        var negatif = await Assert.ThrowsAsync<ApiException>(() => manager.AdjustWalletAsync(client.Id, new WalletAdjustRequest(-5000, "Test")));
        Assert.Contains("négatif", negatif.Message);
        Assert.Equal(1500, (await cashier.GetClientAsync(client.Id))!.Client.WalletBalance);
    }

    [Fact]
    public async Task Forfait_vendu_consomme_au_depot_et_restitue_a_l_annulation()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        PressingApiClient cashier = await factory.CashierAsync();
        CategoryDto chemise = (await cashier.GetCatalogAsync())!.Single(c => c.Name == "Chemise");
        PrepaidPackageDto offer = (await manager.CreatePrepaidPackageAsync(new SavePrepaidPackageRequest(
            "Carnet 5 chemises", chemise.Id, ServiceType.WashAndIron, 5, 4000, 60, true)))!;
        Assert.Equal(5 * chemise.Prices.Single(p => p.ServiceType == ServiceType.WashAndIron).Price, offer.CatalogValue);

        ClientDto client = await TestData.ClientAsync(cashier, "Carnet");
        WalletDto wallet = (await cashier.SellPackageAsync(client.Id, new SellPackageRequest(offer.Id, PaymentMethod.Cash, null)))!;
        ClientPackageDto package = Assert.Single(wallet.Packages);
        Assert.Equal(5, package.RemainingQuantity);
        Assert.Equal(DateTime.Today.AddDays(60), package.ExpiresAt.Date);

        // 7 chemises : 5 couvertes par le forfait, 2 facturées.
        var items = new List<CreateOrderItemRequest> { await TestData.ShirtsAsync(cashier, 7) };
        OrderQuoteDto quote = (await cashier.QuoteOrderAsync(new OrderQuoteRequest(items, false, DeliveryType.StorePickup, 0, 0, null, 0, client.Id)))!;
        PackageUseDto use = Assert.Single(quote.PackageUses!);
        Assert.Equal(5, use.Quantity);
        OrderDto order = (await cashier.CreateOrderAsync(TestData.Order(client.Id, items)))!;
        Assert.Equal(quote.PackageDiscount, order.PackageDiscount);
        Assert.Equal(order.Subtotal - order.PackageDiscount, order.Total);
        Assert.Equal(0, (await cashier.GetWalletAsync(client.Id))!.Packages.Single().RemainingQuantity);

        // Sans forfait demandé : aucune déduction.
        OrderQuoteDto without = (await cashier.QuoteOrderAsync(new OrderQuoteRequest(items, false, DeliveryType.StorePickup, 0, 0, null, 0, client.Id, false, false)))!;
        Assert.Equal(0, without.PackageDiscount);

        await manager.CancelOrderAsync(order.Id, "Client reparti");
        ClientPackageDto restored = (await cashier.GetWalletAsync(client.Id))!.Packages.Single();
        Assert.Equal(5, restored.RemainingQuantity);

        // Annulation du forfait : remboursement sur le porte-monnaie, plafonné à la part non consommée.
        var tropRembourse = await Assert.ThrowsAsync<ApiException>(() =>
            manager.CancelClientPackageAsync(restored.Id, new CancelClientPackageRequest(5000, PaymentMethod.Wallet, null)));
        Assert.Contains("non consommée", tropRembourse.Message);
        wallet = (await manager.CancelClientPackageAsync(restored.Id, new CancelClientPackageRequest(4000, PaymentMethod.Wallet, "Déménagement")))!;
        Assert.Equal(4000, wallet.Balance);
        Assert.False(wallet.Packages.Single().IsActive);
    }
}

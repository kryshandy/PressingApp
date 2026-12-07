using System.Net;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Comptes entreprises : remise négociée, dépôt sur compte retiré sans paiement, plafond d'encours, facture
/// groupée, règlement réparti sur les commandes (visible en caisse), annulation et garde-fous.
/// </summary>
[Collection("Api")]
public class CorporateAccountApiTests
{
    private static SaveCorporateAccountRequest Hotel(string name, decimal discount = 10, decimal limit = 0) =>
        new(name, "Mme Gouvernante", "+237 699 00 00 00", "compta@hotel.test", "Bd du 20 Mai, Yaoundé", "M0123456789",
            discount, 30, limit, true, null);

    private static async Task<(PressingApiClient Manager, PressingApiClient Cashier, CorporateAccountDto Account, ClientDto Client)> SetupAsync(
        ApiFactory factory, decimal discount = 10, decimal limit = 0)
    {
        PressingApiClient manager = await factory.ManagerAsync();
        PressingApiClient cashier = await factory.CashierAsync();
        CorporateAccountDto account = (await manager.CreateCorporateAccountAsync(Hotel($"Hôtel {Guid.NewGuid():N}"[..20], discount, limit)))!;
        ClientDto client = await TestData.ClientAsync(cashier, "Hotel");
        client = (await manager.SetClientCorporateAccountAsync(client.Id, account.Id))!;
        Assert.Equal(account.Id, client.CorporateAccountId);
        return (manager, cashier, account, client);
    }

    [Fact]
    public async Task Depot_sur_compte_remise_negociee_et_retrait_sans_paiement()
    {
        using var factory = new ApiFactory();
        (_, PressingApiClient cashier, CorporateAccountDto account, ClientDto client) = await SetupAsync(factory, discount: 10);
        var items = new List<CreateOrderItemRequest> { await TestData.ShirtsAsync(cashier, 4) };

        OrderQuoteDto normal = (await cashier.QuoteOrderAsync(new OrderQuoteRequest(items, false, DeliveryType.StorePickup, 0, 0, null, 0, client.Id)))!;
        OrderQuoteDto onAccount = (await cashier.QuoteOrderAsync(new OrderQuoteRequest(items, false, DeliveryType.StorePickup, 0, 0, null, 0, client.Id, true)))!;
        Assert.Equal(0, normal.AccountDiscount);
        Assert.Equal(Math.Round(normal.Total * 0.10m), onAccount.AccountDiscount);
        Assert.Equal(normal.Total - onAccount.AccountDiscount, onAccount.Total);

        OrderDto order = (await cashier.CreateOrderAsync(TestData.Order(client.Id, items) with { ChargeToAccount = true }))!;
        Assert.Equal(account.Id, order.CorporateAccountId);
        Assert.Equal(onAccount.AccountDiscount, order.AccountDiscount);
        Assert.Equal(onAccount.Total, order.Total);

        // Retrait sans paiement : le paramètre « retrait avec solde » est désactivé, mais l'entreprise paiera sur facture.
        order = (await cashier.UpdateOrderStatusAsync(order.Id, ItemStatus.Ready))!;
        order = (await cashier.PickupAsync(order.Id, new PickupRequest(
            order.Items.Select(i => new PickupItemRequest(i.Id, i.RemainingQuantity)).ToList(), 0, PaymentMethod.Cash, null, null)))!;
        Assert.Equal(OrderStatus.Completed, order.Status);
        Assert.Equal(order.Total, order.Balance);

        CorporateAccountDto after = (await cashier.GetCorporateAccountAsync(account.Id))!;
        Assert.Equal(order.Total, after.Outstanding);
        Assert.Equal(order.Total, after.Unbilled);
        Assert.Equal(1, after.ClientCount);
    }

    [Fact]
    public async Task Plafond_d_encours_et_client_non_rattache_refuses()
    {
        using var factory = new ApiFactory();
        (_, PressingApiClient cashier, _, ClientDto client) = await SetupAsync(factory, discount: 0, limit: 2000);
        var items = new List<CreateOrderItemRequest> { await TestData.ShirtsAsync(cashier, 5) };   // 5 chemises > 2 000 F

        var plafond = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateOrderAsync(TestData.Order(client.Id, items) with { ChargeToAccount = true }));
        Assert.Equal(HttpStatusCode.BadRequest, plafond.StatusCode);
        Assert.Contains("Plafond", plafond.Message);

        // Un acompte qui ramène la dette sous le plafond suffit.
        OrderQuoteDto quote = (await cashier.QuoteOrderAsync(new OrderQuoteRequest(items, false, DeliveryType.StorePickup, 0, 0, null, 0, client.Id, true)))!;
        Assert.NotNull(await cashier.CreateOrderAsync(TestData.Order(client.Id, items, deposit: quote.Total - 2000) with { ChargeToAccount = true }));

        ClientDto particulier = await TestData.ClientAsync(cashier, "Particulier");
        var sansCompte = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateOrderAsync(TestData.Order(particulier.Id, items) with { ChargeToAccount = true }));
        Assert.Contains("aucun compte", sansCompte.Message);
    }

    [Fact]
    public async Task Facture_groupee_reglement_reparti_et_annulation()
    {
        using var factory = new ApiFactory();
        (PressingApiClient manager, PressingApiClient cashier, CorporateAccountDto account, ClientDto client) = await SetupAsync(factory);
        var items = new List<CreateOrderItemRequest> { await TestData.ShirtsAsync(cashier, 2) };
        OrderDto first = (await cashier.CreateOrderAsync(TestData.Order(client.Id, items, deposit: 500) with { ChargeToAccount = true }))!;
        OrderDto second = (await cashier.CreateOrderAsync(TestData.Order(client.Id, items) with { ChargeToAccount = true }))!;
        decimal expected = first.Balance + second.Balance;

        var caissier = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.CreateCorporateInvoiceAsync(account.Id, new CreateCorporateInvoiceRequest(DateTime.Today, DateTime.Today, null)));
        Assert.Equal(HttpStatusCode.Forbidden, caissier.StatusCode);

        CorporateInvoiceDto invoice = (await manager.CreateCorporateInvoiceAsync(account.Id,
            new CreateCorporateInvoiceRequest(DateTime.Today, DateTime.Today, "Bon de commande 42")))!;
        Assert.Matches(@"^FAC-\d{4}-\d{4}$", invoice.Number);
        Assert.Equal(expected, invoice.Total);
        Assert.Equal(expected, invoice.Balance);
        Assert.Equal(2, invoice.Orders.Count);
        Assert.Equal(DateTime.Today.AddDays(30), invoice.DueDate.Date);
        Assert.Equal(CorporateInvoiceStatus.Issued, invoice.Status);

        // Rien de plus à facturer ; une commande facturée ne s'annule pas.
        var vide = await Assert.ThrowsAsync<ApiException>(() =>
            manager.CreateCorporateInvoiceAsync(account.Id, new CreateCorporateInvoiceRequest(DateTime.Today, DateTime.Today, null)));
        Assert.Contains("Aucun dépôt", vide.Message);
        var annulation = await Assert.ThrowsAsync<ApiException>(() => manager.CancelOrderAsync(second.Id, "erreur"));
        Assert.Contains("facture", annulation.Message);

        byte[] pdf = await cashier.GetCorporateInvoicePdfAsync(invoice.Id);
        Assert.True(pdf.Length > 1000 && pdf[0] == (byte)'%');

        // Règlement partiel : la commande la plus ancienne est soldée en premier.
        invoice = (await cashier.PayCorporateInvoiceAsync(invoice.Id, new PayCorporateInvoiceRequest(first.Balance, PaymentMethod.BankTransfer, "VIR-001")))!;
        Assert.Equal(second.Balance, invoice.Balance);
        Assert.Equal(CorporateInvoiceStatus.Issued, invoice.Status);
        Assert.Equal(0, (await cashier.GetOrderAsync(first.Id))!.Balance);
        Assert.Contains((await cashier.GetOrderAsync(first.Id))!.Payments, p => p.Method == PaymentMethod.BankTransfer && p.Reference == "VIR-001");

        var tropPaye = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.PayCorporateInvoiceAsync(invoice.Id, new PayCorporateInvoiceRequest(second.Balance + 1, PaymentMethod.Cash, null)));
        Assert.Contains("dépasse", tropPaye.Message);
        var dejaRegle = await Assert.ThrowsAsync<ApiException>(() => manager.CancelCorporateInvoiceAsync(invoice.Id));
        Assert.Contains("règlement", dejaRegle.Message);

        invoice = (await cashier.PayCorporateInvoiceAsync(invoice.Id, new PayCorporateInvoiceRequest(second.Balance, PaymentMethod.Cash, null)))!;
        Assert.Equal(CorporateInvoiceStatus.Paid, invoice.Status);
        Assert.Equal(0, invoice.Balance);
        Assert.Equal(0, (await cashier.GetCorporateAccountAsync(account.Id))!.Outstanding);
    }

    [Fact]
    public async Task Facture_annulee_libere_ses_depots()
    {
        using var factory = new ApiFactory();
        (PressingApiClient manager, PressingApiClient cashier, CorporateAccountDto account, ClientDto client) = await SetupAsync(factory);
        OrderDto order = (await cashier.CreateOrderAsync(TestData.Order(client.Id, [await TestData.ShirtsAsync(cashier)]) with { ChargeToAccount = true }))!;
        CorporateInvoiceDto invoice = (await manager.CreateCorporateInvoiceAsync(account.Id, new CreateCorporateInvoiceRequest(DateTime.Today, DateTime.Today, null)))!;

        invoice = (await manager.CancelCorporateInvoiceAsync(invoice.Id))!;
        Assert.Equal(CorporateInvoiceStatus.Cancelled, invoice.Status);
        CorporateStatementDto statement = (await manager.GetCorporateStatementAsync(account.Id))!;
        Assert.Contains(statement.UnbilledOrders, o => o.OrderId == order.Id);
        Assert.Null((await cashier.GetOrderAsync(order.Id))!.CorporateInvoiceId);

        // Le compte suspendu n'accepte plus de dépôt sur compte.
        await manager.UpdateCorporateAccountAsync(account.Id, Hotel(account.Name) with { IsActive = false });
        CreateOrderItemRequest shirt = await TestData.ShirtsAsync(cashier);
        var suspendu = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.CreateOrderAsync(TestData.Order(client.Id, [shirt]) with { ChargeToAccount = true }));
        Assert.Contains("suspendu", suspendu.Message);
        var interdit = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateCorporateAccountAsync(Hotel("Clinique")));
        Assert.Equal(HttpStatusCode.Forbidden, interdit.StatusCode);
    }
}

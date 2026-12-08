using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Services;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Articles non réclamés : aucune sortie sans dernier avis ni avant les délais, avis noté obligatoire, message refusé
/// sans consentement, sortie tracée (don, vente), article retiré de la liste, commande terminée, droits des managers.
/// </summary>
[Collection("Api")]
public class UnclaimedApiTests
{
    private static async Task<(OrderDto Order, int ItemId)> OldOrderAsync(ApiFactory factory, PressingApiClient api, int daysLate)
    {
        ClientDto client = await TestData.ClientAsync(api, "NonReclame");
        OrderDto order = (await api.CreateOrderAsync(TestData.Order(client.Id, [await TestData.ShirtsAsync(api, 2)])))!;
        using IServiceScope scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();
        foreach (OrderItem item in await db.OrderItems.Where(i => i.OrderId == order.Id).ToListAsync())
        {
            item.DueDate = DateTime.Now.AddDays(-daysLate);
            item.Status = ItemStatus.Ready;
        }

        await db.SaveChangesAsync();
        return (order, order.Items[0].Id);
    }

    private static async Task BackdateNoticeAsync(ApiFactory factory, int orderId, int days)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();
        Order order = await db.Orders.SingleAsync(o => o.Id == orderId);
        order.UnclaimedNoticeAt = DateTime.Now.AddDays(-days);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Avis_puis_delai_puis_don_trace()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        PressingApiClient cashier = await factory.CashierAsync();
        (OrderDto order, int itemId) = await OldOrderAsync(factory, cashier, 120);

        UnclaimedItemDto row = (await cashier.GetUnclaimedAsync())!.Single(i => i.OrderItemId == itemId);
        Assert.False(row.CanDispose);
        Assert.Contains("avis", row.DisposalBlocker);
        var sansAvis = await Assert.ThrowsAsync<ApiException>(() =>
            manager.DisposeUnclaimedAsync(itemId, new DisposeItemRequest(2, DisposalMethod.Donated, 0, "Croix-Rouge", null)));
        Assert.Equal(HttpStatusCode.BadRequest, sansAvis.StatusCode);

        var sansNote = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.SendUnclaimedNoticeAsync(order.Id, new UnclaimedNoticeRequest(true, " ")));
        Assert.Equal(HttpStatusCode.BadRequest, sansNote.StatusCode);
        UnclaimedNoticeResultDto notice = (await cashier.SendUnclaimedNoticeAsync(order.Id, new UnclaimedNoticeRequest(true, "Appel téléphonique")))!;
        Assert.Equal("manuel", notice.Channel);
        Assert.Equal(DateTime.Today.AddDays(15), notice.DisposableFrom.Date);   // délai de garde déjà écoulé

        var tropTot = await Assert.ThrowsAsync<ApiException>(() =>
            manager.DisposeUnclaimedAsync(itemId, new DisposeItemRequest(2, DisposalMethod.Donated, 0, "Croix-Rouge", null)));
        Assert.Contains("attendre", tropTot.Message);

        await BackdateNoticeAsync(factory, order.Id, 20);
        var caissier = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.DisposeUnclaimedAsync(itemId, new DisposeItemRequest(2, DisposalMethod.Donated, 0, "Croix-Rouge", null)));
        Assert.Equal(HttpStatusCode.Forbidden, caissier.StatusCode);
        var sansBeneficiaire = await Assert.ThrowsAsync<ApiException>(() =>
            manager.DisposeUnclaimedAsync(itemId, new DisposeItemRequest(2, DisposalMethod.Donated, 0, null, null)));
        Assert.Equal(HttpStatusCode.BadRequest, sansBeneficiaire.StatusCode);

        UnclaimedDisposalDto done = (await manager.DisposeUnclaimedAsync(itemId,
            new DisposeItemRequest(2, DisposalMethod.Donated, 0, "Croix-Rouge, comité de Bastos", "2 chemises en bon état")))!;
        Assert.Equal("Don", done.MethodLabel);

        Assert.DoesNotContain((await cashier.GetUnclaimedAsync())!, i => i.OrderItemId == itemId);
        Assert.Equal(OrderStatus.Completed, (await manager.GetOrderAsync(order.Id))!.Status);
        Assert.Contains((await manager.GetUnclaimedDisposalsAsync(DateTime.Today, DateTime.Today))!, d => d.Id == done.Id);
    }

    [Fact]
    public async Task Vente_partielle_et_regles_de_saisie()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        (OrderDto order, int itemId) = await OldOrderAsync(factory, manager, 200);
        await manager.SendUnclaimedNoticeAsync(order.Id, new UnclaimedNoticeRequest(true, "Lettre recommandée"));
        await BackdateNoticeAsync(factory, order.Id, 30);

        var sansMontant = await Assert.ThrowsAsync<ApiException>(() =>
            manager.DisposeUnclaimedAsync(itemId, new DisposeItemRequest(1, DisposalMethod.Sold, 0, "Friperie", null)));
        Assert.Contains("montant", sansMontant.Message);
        var tropDePieces = await Assert.ThrowsAsync<ApiException>(() =>
            manager.DisposeUnclaimedAsync(itemId, new DisposeItemRequest(5, DisposalMethod.Destroyed, 0, null, null)));
        Assert.Equal(HttpStatusCode.BadRequest, tropDePieces.StatusCode);

        await manager.DisposeUnclaimedAsync(itemId, new DisposeItemRequest(1, DisposalMethod.Sold, 1500, "Friperie du marché", null));
        UnclaimedItemDto left = (await manager.GetUnclaimedAsync())!.Single(i => i.OrderItemId == itemId);
        Assert.Equal(1, left.RemainingQuantity);
        Assert.NotEqual(OrderStatus.Completed, (await manager.GetOrderAsync(order.Id))!.Status);
    }

    [Fact]
    public async Task Message_refuse_sans_consentement_du_client()
    {
        using var factory = new ApiFactory();
        PressingApiClient cashier = await factory.CashierAsync();
        (OrderDto order, _) = await OldOrderAsync(factory, cashier, 100);

        var ex = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.SendUnclaimedNoticeAsync(order.Id, new UnclaimedNoticeRequest(false, null)));
        Assert.Contains("consenti", ex.Message);
    }

    [Fact]
    public void Eligibilite_selon_les_deux_delais()
    {
        var policy = new UnclaimedPolicyDto(90, 15);
        DateTime now = new(2026, 12, 8);
        var item = new OrderItem { DueDate = now.AddDays(-100) };

        Assert.Contains("avis", UnclaimedService.Eligibility(item, new Order(), policy, now).Blocker);
        Assert.Null(UnclaimedService.Eligibility(item, new Order { UnclaimedNoticeAt = now.AddDays(-15) }, policy, now).Blocker);
        Assert.Contains("attendre", UnclaimedService.Eligibility(item, new Order { UnclaimedNoticeAt = now.AddDays(-3) }, policy, now).Blocker);

        var recent = new OrderItem { DueDate = now.AddDays(-30) };
        (DateTime from, string? blocker) = UnclaimedService.Eligibility(recent, new Order { UnclaimedNoticeAt = now.AddDays(-20) }, policy, now);
        Assert.Contains("garde", blocker);
        Assert.Equal(now.AddDays(60), from);
    }
}

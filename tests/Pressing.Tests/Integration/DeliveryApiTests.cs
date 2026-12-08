using System.Net;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Collecte et livraison : zones et livreurs réservés aux managers, collecte planifiée puis clôturée, livraison
/// d'une commande prête qui enregistre le retrait et l'encaissement, garde-fous (doublon, date passée, encaissement
/// sur une collecte) et feuille de tournée PDF.
/// </summary>
[Collection("Api")]
public class DeliveryApiTests
{
    private static DateTime Tomorrow => DateTime.Today.AddDays(1);

    [Fact]
    public async Task Collecte_planifiee_partie_et_cloturee_avec_preuve()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        PressingApiClient cashier = await factory.CashierAsync();

        var interdit = await Assert.ThrowsAsync<ApiException>(() => cashier.SaveDeliveryZoneAsync(null, new SaveDeliveryZoneRequest("Bastos", 1000, 0, true)));
        Assert.Equal(HttpStatusCode.Forbidden, interdit.StatusCode);
        DeliveryZoneDto zone = (await manager.SaveDeliveryZoneAsync(null, new SaveDeliveryZoneRequest("Bastos", 1000, 0, true)))!;
        CourierDto courier = (await manager.SaveCourierAsync(null, new SaveCourierRequest("Paul Livreur", "699112233", true)))!;

        ClientDto client = await TestData.ClientAsync(cashier, "Collecte");
        DeliveryMissionDto mission = (await cashier.CreateDeliveryAsync(new CreateDeliveryRequest(DeliveryKind.Collection, client.Id, null,
            "Rue 1.234, Bastos", "Face pharmacie", null, Tomorrow, DeliverySlot.Morning, zone.Id, null, null, "2 sacs")))!;
        Assert.Equal(DeliveryStatus.Scheduled, mission.Status);
        Assert.Equal(1000, mission.Fee);                 // frais repris de la zone
        Assert.Equal(client.Phone, mission.ContactPhone); // téléphone du client par défaut

        // Départ impossible sans livreur, puis attribution et départ.
        var sansLivreur = await Assert.ThrowsAsync<ApiException>(() => cashier.StartDeliveryAsync(mission.Id));
        Assert.Contains("livreur", sansLivreur.Message);
        mission = (await cashier.UpdateDeliveryAsync(mission.Id, new UpdateDeliveryRequest(Tomorrow, DeliverySlot.Morning, zone.Id, courier.Id,
            1000, mission.Address, mission.Landmark, mission.ContactPhone, mission.Notes, 1)))!;
        mission = (await cashier.StartDeliveryAsync(mission.Id))!;
        Assert.Equal(DeliveryStatus.OnTheWay, mission.Status);

        var encaissement = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.CompleteDeliveryAsync(mission.Id, new CompleteDeliveryRequest("M. Essai", null, 500, PaymentMethod.Cash)));
        Assert.Contains("collecte", encaissement.Message);
        mission = (await cashier.CompleteDeliveryAsync(mission.Id, new CompleteDeliveryRequest("M. Essai", "Linge remis au livreur", 0, PaymentMethod.Cash)))!;
        Assert.Equal(DeliveryStatus.Done, mission.Status);
        Assert.Equal("M. Essai", mission.ProofRecipient);

        byte[] pdf = await cashier.GetRunSheetPdfAsync(Tomorrow);
        Assert.True(pdf.Length > 1000 && pdf[0] == (byte)'%');
        Assert.Contains((await cashier.GetDeliveriesAsync(Tomorrow, Tomorrow))!, m => m.Id == mission.Id && m.CourierName == "Paul Livreur");
    }

    [Fact]
    public async Task Livraison_d_une_commande_prete_enregistre_le_retrait_et_l_encaissement()
    {
        using var factory = new ApiFactory();
        PressingApiClient cashier = await factory.CashierAsync();
        ClientDto client = await TestData.ClientAsync(cashier, "Livraison");
        OrderDto order = (await cashier.CreateOrderAsync(TestData.Order(client.Id, [await TestData.ShirtsAsync(cashier, 2)], deposit: 500)))!;

        var passe = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateDeliveryAsync(new CreateDeliveryRequest(DeliveryKind.Delivery,
            client.Id, order.Id, "Akwa", null, null, DateTime.Today.AddDays(-1), DeliverySlot.Morning, null, null, null, null)));
        Assert.Contains("passé", passe.Message);

        DeliveryMissionDto mission = (await cashier.CreateDeliveryAsync(new CreateDeliveryRequest(DeliveryKind.Delivery, client.Id, order.Id,
            "Akwa, Douala", null, null, Tomorrow, DeliverySlot.Afternoon, null, null, 500, null)))!;
        Assert.Equal(order.TicketNumber, mission.TicketNumber);
        Assert.Equal(order.Balance, mission.AmountToCollect);
        var doublon = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateDeliveryAsync(new CreateDeliveryRequest(DeliveryKind.Delivery,
            client.Id, order.Id, "Akwa", null, null, Tomorrow, DeliverySlot.Evening, null, null, null, null)));
        Assert.Contains("déjà prévue", doublon.Message);

        // Rien de prêt : la clôture est refusée ; une fois prêt, la livraison retire et encaisse.
        var pasPret = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.CompleteDeliveryAsync(mission.Id, new CompleteDeliveryRequest("Mme Essai", null, order.Balance, PaymentMethod.Cash)));
        Assert.Contains("prêt", pasPret.Message);
        await cashier.UpdateOrderStatusAsync(order.Id, ItemStatus.Ready);
        mission = (await cashier.CompleteDeliveryAsync(mission.Id, new CompleteDeliveryRequest("Mme Essai", null, order.Balance, PaymentMethod.MobileMoney)))!;
        Assert.Equal(DeliveryStatus.Done, mission.Status);

        OrderDto delivered = (await cashier.GetOrderAsync(order.Id))!;
        Assert.Equal(OrderStatus.Completed, delivered.Status);
        Assert.Equal(0, delivered.Balance);
        Assert.Contains(delivered.Payments, p => p.Method == PaymentMethod.MobileMoney && p.Amount == order.Balance);
        Assert.Contains(delivered.Pickups, p => p.Note != null && p.Note.Contains("Mme Essai"));
    }

    [Fact]
    public async Task Echec_puis_replanification_et_annulation()
    {
        using var factory = new ApiFactory();
        PressingApiClient cashier = await factory.CashierAsync();
        ClientDto client = await TestData.ClientAsync(cashier, "Echec");
        DeliveryMissionDto mission = (await cashier.CreateDeliveryAsync(new CreateDeliveryRequest(DeliveryKind.Collection, client.Id, null,
            "Mvan", null, null, Tomorrow, DeliverySlot.Evening, null, null, null, null)))!;

        mission = (await cashier.FailDeliveryAsync(mission.Id, "Client absent"))!;
        Assert.Equal(DeliveryStatus.Failed, mission.Status);
        mission = (await cashier.UpdateDeliveryAsync(mission.Id, new UpdateDeliveryRequest(Tomorrow.AddDays(1), DeliverySlot.Morning, null, null, 0,
            mission.Address, null, mission.ContactPhone, null, 0)))!;
        Assert.Equal(DeliveryStatus.Scheduled, mission.Status);
        mission = (await cashier.CancelDeliveryAsync(mission.Id, "Client injoignable"))!;
        Assert.Equal(DeliveryStatus.Cancelled, mission.Status);
        var cloturee = await Assert.ThrowsAsync<ApiException>(() => cashier.CancelDeliveryAsync(mission.Id, "encore"));
        Assert.Equal(HttpStatusCode.BadRequest, cloturee.StatusCode);
    }

    [Fact]
    public async Task Capacite_par_creneau_et_delai_de_reservation_parametrables()
    {
        using var factory = new ApiFactory();
        PressingApiClient admin = await factory.AdminAsync();
        PressingApiClient cashier = await factory.CashierAsync();

        var invalide = await Assert.ThrowsAsync<ApiException>(() =>
            admin.UpdateSettingsAsync(new Dictionary<string, string> { [SettingsKeys.DeliverySlotCapacity] = "-3" }));
        Assert.Equal(HttpStatusCode.BadRequest, invalide.StatusCode);
        await admin.UpdateSettingsAsync(new Dictionary<string, string>
        {
            [SettingsKeys.DeliverySlotCapacity] = "1",
            [SettingsKeys.DeliveryBookingDays] = "5"
        });

        ClientDto client = await TestData.ClientAsync(cashier, "Creneau");
        CreateDeliveryRequest Collecte(DateTime day) => new(DeliveryKind.Collection, client.Id, null, "Essos", null, null, day,
            DeliverySlot.Afternoon, null, null, null, null);

        await cashier.CreateDeliveryAsync(Collecte(Tomorrow));
        var complet = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateDeliveryAsync(Collecte(Tomorrow)));
        Assert.Contains("complet", complet.Message);
        DeliverySlotDto slot = (await cashier.GetDeliverySlotsAsync(Tomorrow, 1))!.Single(s => s.Slot == DeliverySlot.Afternoon);
        Assert.Equal(1, slot.Capacity);
        Assert.False(slot.Available);

        var tropTot = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateDeliveryAsync(Collecte(DateTime.Today.AddDays(10))));
        Assert.Contains("5 jours", tropTot.Message);
    }
}

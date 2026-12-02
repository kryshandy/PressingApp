using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pressing.Api.Infrastructure;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Licensing;
using Pressing.Tests.Support;
using Pressing.Tests.Unit;

namespace Pressing.Tests.Integration;

/// <summary>
/// Licence de bout en bout : essai par défaut, import (droits, falsification, autre machine), modules en HTTP 402,
/// mode restreint qui laisse encaisser et retirer, quota de postes. Chaque test a sa propre base (aucune fuite d'état).
/// </summary>
[Collection("Api")]
public class LicenseApiTests
{
    private const string Code = "7KQ2-M9XD-4TPA-R3VW";
    private static readonly (string Private, string Public) Keys = LicenseTests.NewKeys();

    /// <summary>Hôte dont la clé publique et le code d'installation sont ceux du test (l'émetteur est le test).</summary>
    private static WebApplicationFactory<Program> Host(ApiFactory factory) =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            var current = (LicenseOptions)services.Last(d => d.ServiceType == typeof(LicenseOptions)).ImplementationInstance!;
            services.RemoveAll<LicenseOptions>();
            services.AddSingleton(new LicenseOptions
            {
                LicenseFilePath = current.LicenseFilePath,
                MarkerDirectory = current.MarkerDirectory,
                PublicKeyPem = Keys.Public,
                InstallationCode = Code
            });
        }));

    private static string Licence(string edition, DateOnly? expires = null, string? installation = Code, int? stations = null) =>
        LicenseCodec.Sign(new LicensePayload("PE-T-" + edition, "Pressing Test", edition,
            stations ?? LicenseEditions.DefaultStations(edition), LicenseEditions.DefaultFeatures(edition),
            DateOnly.FromDateTime(DateTime.UtcNow), expires ?? DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1), installation), Keys.Private);

    private static async Task<PressingApiClient> Login(WebApplicationFactory<Program> host, string user, string password, string? station = null)
    {
        var api = new PressingApiClient(host.CreateClient()) { StationId = station, StationName = station is null ? null : "POSTE-" + station[..4] };
        await api.LoginStaffAsync(user, password);
        return api;
    }

    private static async Task<OrderDto> NewOrder(PressingApiClient api)
    {
        string phone = "+237 6" + Random.Shared.Next(10_000_000, 99_999_999);
        ClientDto client = (await api.CreateClientAsync(new CreateClientRequest(
            "Licence", "Test", phone, phone, $"lic-{Guid.NewGuid():N}@example.com", "Douala", null, null, false)))!;
        CategoryDto chemise = (await api.GetCatalogAsync())!.Single(c => c.Name == "Chemise");
        return (await api.CreateOrderAsync(new CreateOrderRequest(
            client.Id,
            [new CreateOrderItemRequest(chemise.Id, ServiceType.WashAndIron, 1, null, false, null, null, null)],
            false, null, DeliveryType.StorePickup, null, 0, 0, null, 0, null, 0, PaymentMethod.Cash, null)))!;
    }

    [Fact]
    public async Task Base_neuve_en_essai_complet_et_site_informe()
    {
        using var factory = new ApiFactory();
        LicenseStatusDto status = (await (await factory.CashierAsync()).GetLicenseAsync())!;

        Assert.Equal(LicenseStates.Trial, status.State);
        Assert.Equal(LicenseEvaluator.TrialDays, status.DaysLeft);
        Assert.True(status.CanCreate);
        Assert.Matches("^[2-9A-HJ-NP-Z]{4}(-[2-9A-HJ-NP-Z]{4}){3}$", status.InstallationCode);

        PublicFeaturesInfo features = (await factory.NewApiClient().GetPublicFeaturesAsync())!;
        Assert.True(features.Portal && features.OnlinePayments && features.Operational);
    }

    [Fact]
    public async Task Import_reserve_admin_et_licences_invalides_refusees_sans_rien_ecraser()
    {
        using var factory = new ApiFactory();
        using var host = Host(factory);
        PressingApiClient manager = await Login(host, "manager", ApiFactory.ManagerPassword);
        PressingApiClient admin = await Login(host, "admin", ApiFactory.AdminPassword);

        var forbidden = await Assert.ThrowsAsync<ApiException>(() => manager.ImportLicenseAsync(Licence(LicenseEditions.Pro)));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var autreMachine = await Assert.ThrowsAsync<ApiException>(() =>
            admin.ImportLicenseAsync(Licence(LicenseEditions.Pro, installation: "ABCD-EFGH-JKLM-NPQR")));
        Assert.Equal(HttpStatusCode.BadRequest, autreMachine.StatusCode);
        Assert.Contains(Code, autreMachine.Message);

        string vraie = Licence(LicenseEditions.Pro);
        string[] parts = vraie.Replace(LicenseCodec.Header, "").Trim().Split('.');
        string trafiquee = Licence(LicenseEditions.Entreprise).Replace(LicenseCodec.Header, "").Trim().Split('.')[0] + "." + parts[1];
        var falsifiee = await Assert.ThrowsAsync<ApiException>(() => admin.ImportLicenseAsync(trafiquee));
        Assert.Equal(HttpStatusCode.BadRequest, falsifiee.StatusCode);

        Assert.Equal(LicenseStates.Trial, (await admin.GetLicenseAsync())!.State);

        LicenseStatusDto pro = (await admin.ImportLicenseAsync(vraie))!;
        Assert.Equal(LicenseStates.Active, pro.State);
        Assert.Equal("Pro", pro.EditionLabel);
        Assert.Equal("Pressing Test", pro.Customer);
    }

    [Fact]
    public async Task Edition_Essentiel_bloque_les_modules_premium_en_402_mais_pas_la_caisse()
    {
        using var factory = new ApiFactory();
        using var host = Host(factory);
        PressingApiClient admin = await Login(host, "admin", ApiFactory.AdminPassword);
        await admin.ImportLicenseAsync(Licence(LicenseEditions.Essentiel, stations: 0));

        PressingApiClient cashier = await Login(host, "caisse", ApiFactory.CashierPassword);
        OrderDto order = await NewOrder(cashier);  // la caisse fonctionne
        Assert.True(order.Id > 0);

        var assistant = await Assert.ThrowsAsync<ApiException>(() => cashier.InterpretAssistantAsync("deux chemises"));
        Assert.Equal(HttpStatusCode.PaymentRequired, assistant.StatusCode);
        Assert.Contains("Entreprise", assistant.Message);

        var paiement = await Assert.ThrowsAsync<ApiException>(() => cashier.StartStaffOnlinePaymentAsync(order.Id, null));
        Assert.Equal(HttpStatusCode.PaymentRequired, paiement.StatusCode);
        Assert.Contains("Pro", paiement.Message);

        var portail = await Assert.ThrowsAsync<ApiException>(() =>
            new PressingApiClient(host.CreateClient()).LoginClientAsync("+225 07 11 22 33 44", ApiFactory.ClientPassword));
        Assert.Equal(HttpStatusCode.PaymentRequired, portail.StatusCode);

        PublicFeaturesInfo features = (await new PressingApiClient(host.CreateClient()).GetPublicFeaturesAsync())!;
        Assert.False(features.Portal);
        Assert.False(features.OnlinePayments);
        Assert.True(features.Operational);
    }

    [Fact]
    public async Task Mode_restreint_bloque_les_nouveaux_depots_mais_laisse_encaisser_et_consulter()
    {
        using var factory = new ApiFactory();
        OrderDto existante;
        using (var first = Host(factory))
        {
            existante = await NewOrder(await Login(first, "caisse", ApiFactory.CashierPassword));
            using IServiceScope scope = first.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();
            AppSetting trial = await db.AppSettings.SingleAsync(s => s.Key == "License.TrialStartedAt");
            trial.Value = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-45).ToString("yyyy-MM-dd");
            await db.SaveChangesAsync();
        }

        using var host = Host(factory);  // nouvel hôte : pas d'état en cache
        PressingApiClient cashier = await Login(host, "caisse", ApiFactory.CashierPassword);

        LicenseStatusDto status = (await cashier.GetLicenseAsync())!;
        Assert.Equal(LicenseStates.Restricted, status.State);

        var depot = await Assert.ThrowsAsync<ApiException>(() => NewOrder(cashier));
        Assert.Equal(HttpStatusCode.PaymentRequired, depot.StatusCode);
        Assert.Contains("essai", depot.Message);

        Assert.NotNull(await cashier.GetOrderAsync(existante.Id));
        PaymentDto paye = (await cashier.AddPaymentAsync(existante.Id,
            new AddPaymentRequest(existante.Balance, PaymentMethod.Cash, null, null, null)))!;
        Assert.Equal(existante.Balance, paye.Amount);

        // L'activation d'une licence lève aussitôt la restriction.
        PressingApiClient admin = await Login(host, "admin", ApiFactory.AdminPassword);
        await admin.ImportLicenseAsync(Licence(LicenseEditions.Pro));
        Assert.True((await NewOrder(cashier)).Id > 0);
    }

    [Fact]
    public async Task Quota_de_postes_refuse_un_poste_de_trop_et_l_admin_peut_en_liberer()
    {
        using var factory = new ApiFactory();
        using var host = Host(factory);
        string posteA = Guid.NewGuid().ToString(), posteB = Guid.NewGuid().ToString();

        PressingApiClient admin = await Login(host, "admin", ApiFactory.AdminPassword, posteA);
        await admin.ImportLicenseAsync(Licence(LicenseEditions.Essentiel));   // 1 poste

        await Login(host, "caisse", ApiFactory.CashierPassword, posteA);       // même poste : accepté
        var refus = await Assert.ThrowsAsync<ApiException>(() => Login(host, "caisse", ApiFactory.CashierPassword, posteB));
        Assert.Equal(HttpStatusCode.PaymentRequired, refus.StatusCode);
        Assert.Contains("postes", refus.Message);

        List<LicenseStationDto> postes = (await admin.GetLicenseStationsAsync())!;
        Assert.Single(postes);
        Assert.StartsWith("POSTE-", postes[0].Name);

        await admin.ReleaseLicenseStationAsync(postes[0].Id);
        await Login(host, "caisse", ApiFactory.CashierPassword, posteB);       // place libérée
        Assert.Equal(1, (await admin.GetLicenseAsync())!.UsedStations);
    }
}

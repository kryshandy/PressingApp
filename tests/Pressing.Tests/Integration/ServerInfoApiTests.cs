using System.Net;
using Pressing.Client;
using Pressing.Core.Dtos;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>GET /api/admin/server-info : réservée à l'administrateur, renvoie l'adresse complète de chaque webhook.</summary>
[Collection("Api")]
public class ServerInfoApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ServerInfoApiTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Sans_jeton_donne_401()
    {
        HttpResponseMessage response = await _factory.CreateClient().GetAsync("/api/admin/server-info");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Caissier_et_manager_donnent_403()
    {
        ApiException cashier = await Assert.ThrowsAsync<ApiException>(async () => await (await _factory.CashierAsync()).GetServerInfoAsync());
        Assert.Equal(HttpStatusCode.Forbidden, cashier.StatusCode);

        ApiException manager = await Assert.ThrowsAsync<ApiException>(async () => await (await _factory.ManagerAsync()).GetServerInfoAsync());
        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
    }

    [Fact]
    public async Task Jeton_client_donne_403()
    {
        PressingApiClient client = await _factory.PortalClientAsync("+225 07 11 22 33 44");
        ApiException ex = await Assert.ThrowsAsync<ApiException>(() => client.GetServerInfoAsync());
        Assert.Equal(HttpStatusCode.Forbidden, ex.StatusCode);
    }

    [Fact]
    public async Task Administrateur_obtient_les_adresses_de_chaque_webhook()
    {
        ServerInfoDto? info = await (await _factory.AdminAsync()).GetServerInfoAsync();

        Assert.NotNull(info);
        Assert.Equal(2, info!.Webhooks.Count);
        Assert.EndsWith("/api/public/payments/camerpay/webhook", info.Webhooks.Single(w => w.Provider == "CamerPay").Url);
        Assert.EndsWith("/api/public/payments/saspay/webhook", info.Webhooks.Single(w => w.Provider == "SasPay").Url);
        Assert.All(info.Webhooks, w => Assert.StartsWith(info.WebhookBaseUrl, w.Url));
    }
}

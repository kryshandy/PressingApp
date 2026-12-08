using System.Net;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Core.Services;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Assistant de première installation : proposé sur une base neuve, jamais imposé à une installation en service,
/// réglages enregistrés avec les règles des Paramètres, ajustement global des tarifs, « plus tard », administrateur seul.
/// </summary>
[Collection("Api")]
public class SetupApiTests
{
    [Fact]
    public async Task Installation_neuve_reglages_et_tarifs_ajustes()
    {
        using var factory = new ApiFactory();
        PressingApiClient admin = await factory.AdminAsync();

        SetupStatusDto status = (await admin.GetSetupStatusAsync())!;
        Assert.True(status.ShouldPrompt);
        Assert.True(status.DefaultAdminPassword);   // tests : mot de passe d'installation
        Assert.True(status.CategoryCount > 0);

        CategoryPriceDto before = (await admin.GetCatalogAsync())!.Single(c => c.Name == "Chemise").Prices[0];
        CompleteSetupResponse done = (await admin.CompleteSetupAsync(new CompleteSetupRequest(new Dictionary<string, string>
        {
            [SettingsKeys.ShopName] = "Pressing du Plateau",
            [SettingsKeys.InvoiceVatRate] = "18",
            [SettingsKeys.SetupCompleted] = "false"   // ignoré : l'état n'est jamais écrit par le formulaire
        }, 10)))!;

        Assert.True(done.Status.Completed);
        Assert.False(done.Status.ShouldPrompt);
        Assert.True(done.PricesUpdated > 0);
        CategoryPriceDto after = (await admin.GetCatalogAsync())!.Single(c => c.Name == "Chemise").Prices.Single(p => p.Id == before.Id);
        Assert.Equal(SetupService.Adjust(before.Price, 10), after.Price);

        SettingsDto settings = (await admin.GetSettingsAsync())!;
        Assert.Equal("Pressing du Plateau", settings.Values[SettingsKeys.ShopName]);
        Assert.Equal("18", settings.Values[SettingsKeys.InvoiceVatRate]);
    }

    [Fact]
    public async Task Installation_en_service_jamais_imposee()
    {
        using var factory = new ApiFactory();
        PressingApiClient cashier = await factory.CashierAsync();
        ClientDto client = await TestData.ClientAsync(cashier, "Service");
        await cashier.CreateOrderAsync(TestData.Order(client.Id, [await TestData.ShirtsAsync(cashier)]));

        SetupStatusDto status = (await (await factory.AdminAsync()).GetSetupStatusAsync())!;
        Assert.False(status.Completed);
        Assert.True(status.HasActivity);
        Assert.False(status.ShouldPrompt);
    }

    [Fact]
    public async Task Plus_tard_valeurs_invalides_et_droits()
    {
        using var factory = new ApiFactory();
        PressingApiClient admin = await factory.AdminAsync();

        var ajustement = await Assert.ThrowsAsync<ApiException>(() =>
            admin.CompleteSetupAsync(new CompleteSetupRequest(new Dictionary<string, string>(), 300)));
        Assert.Equal(HttpStatusCode.BadRequest, ajustement.StatusCode);
        var nom = await Assert.ThrowsAsync<ApiException>(() =>
            admin.CompleteSetupAsync(new CompleteSetupRequest(new() { [SettingsKeys.ShopName] = " " }, 0)));
        Assert.Contains("nom commercial", nom.Message);
        var tva = await Assert.ThrowsAsync<ApiException>(() =>
            admin.CompleteSetupAsync(new CompleteSetupRequest(new() { [SettingsKeys.InvoiceVatRate] = "90" }, 0)));
        Assert.Equal(HttpStatusCode.BadRequest, tva.StatusCode);
        Assert.True((await admin.GetSetupStatusAsync())!.ShouldPrompt);   // rien n'a été enregistré

        var manager = await Assert.ThrowsAsync<ApiException>(async () => await (await factory.ManagerAsync()).GetSetupStatusAsync());
        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);

        SetupStatusDto skipped = (await admin.SkipSetupAsync())!;
        Assert.True(skipped.Completed);
        Assert.False(skipped.ShouldPrompt);
    }

    [Theory]
    [InlineData(1000, 10, 1100)]
    [InlineData(1250, -15, 1060)]
    [InlineData(500, 0, 500)]
    [InlineData(0, 50, 0)]
    [InlineData(300, -50, 150)]
    public void Ajustement_arrondi_a_la_dizaine(decimal price, decimal percent, decimal expected) =>
        Assert.Equal(expected, SetupService.Adjust(price, percent));
}

using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Services;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Factures normalisées : numérotation continue par année attribuée à la première émission puis figée, préfixe
/// paramétrable, commande annulée jamais facturée, paramètres fiscaux validés, ventilation HT / TVA exacte.
/// </summary>
[Collection("Api")]
public class InvoiceApiTests
{
    [Fact]
    public async Task Numero_continu_attribue_une_seule_fois_par_commande()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        PressingApiClient cashier = await factory.CashierAsync();
        PressingApiClient admin = await factory.AdminAsync();   // paramètres : administrateur seulement
        await admin.UpdateSettingsAsync(new Dictionary<string, string>
        {
            [SettingsKeys.InvoicePrefix] = "FT",
            [SettingsKeys.InvoiceVatRate] = "19.25",
            [SettingsKeys.InvoiceTaxId] = "M012345678901A"
        });

        ClientDto client = await TestData.ClientAsync(cashier, "Facture");
        OrderDto first = (await cashier.CreateOrderAsync(TestData.Order(client.Id, [await TestData.ShirtsAsync(cashier, 2)])))!;
        OrderDto second = (await cashier.CreateOrderAsync(TestData.Order(client.Id, [await TestData.ShirtsAsync(cashier)])))!;

        byte[] pdf = await cashier.GetInvoicePdfAsync(first.Id);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        await cashier.GetInvoicePdfAsync(second.Id);
        await cashier.GetInvoicePdfAsync(first.Id);   // réédition : même numéro

        string year = DateTime.Now.Year.ToString();
        using IServiceScope scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();
        string? a = (await db.Orders.SingleAsync(o => o.Id == first.Id)).InvoiceNumber;
        string? b = (await db.Orders.SingleAsync(o => o.Id == second.Id)).InvoiceNumber;
        Assert.Equal($"FT-{year}-000001", a);
        Assert.Equal($"FT-{year}-000002", b);
    }

    [Fact]
    public async Task Commande_annulee_jamais_facturee()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        ClientDto client = await TestData.ClientAsync(manager, "Annulee");
        OrderDto order = (await manager.CreateOrderAsync(TestData.Order(client.Id, [await TestData.ShirtsAsync(manager)])))!;
        await manager.CancelOrderAsync(order.Id, "Erreur de saisie");

        var ex = await Assert.ThrowsAsync<ApiException>(() => manager.GetInvoicePdfAsync(order.Id));
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
    }

    [Fact]
    public async Task Parametres_fiscaux_invalides_refuses()
    {
        using var factory = new ApiFactory();
        PressingApiClient admin = await factory.AdminAsync();

        foreach (var (key, value) in new[]
                 {
                     (SettingsKeys.InvoiceVatRate, "75"),
                     (SettingsKeys.InvoiceVatRate, "18.123"),
                     (SettingsKeys.InvoicePrefix, "F 2026"),
                     (SettingsKeys.InvoicePrefix, "")
                 })
        {
            var ex = await Assert.ThrowsAsync<ApiException>(() =>
                admin.UpdateSettingsAsync(new Dictionary<string, string> { [key] = value }));
            Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        }
    }

    [Theory]
    [InlineData(11925, 19.25, 10000, 1925)]
    [InlineData(5000, 18, 4237, 763)]
    [InlineData(5000, 0, 5000, 0)]
    [InlineData(0, 19.25, 0, 0)]
    public void Ventilation_ht_tva_exacte(decimal ttc, decimal rate, decimal ht, decimal vat)
    {
        VatBreakdown b = VatBreakdown.FromTtc(ttc, rate);
        Assert.Equal(ht, b.Ht);
        Assert.Equal(vat, b.Vat);
        Assert.Equal(ttc, b.Ht + b.Vat);
    }
}

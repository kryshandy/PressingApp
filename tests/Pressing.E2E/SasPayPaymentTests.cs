using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using static Microsoft.Playwright.Assertions;

namespace Pressing.E2E;

/// <summary>
/// Choix du fournisseur de paiement, lien SasPay et QR « payer le solde », avec des passerelles SIMULÉES (la fixture
/// déclare « simulated,camerpay,saspay,saspay-link » : aucun appel réseau vers un vrai fournisseur).
/// </summary>
[Collection(SiteCollection.Name)]
public sealed class SasPayPaymentTests(SiteFixture site)
{
    private static readonly Regex Amount = new(@"2[\s  ]?500");

    private static readonly Dictionary<string, Task<PressingApiClient>> Staff = new();

    /// <summary>Connexion mise en cache : la limitation de débit des connexions (12 par minute) est vite atteinte.</summary>
    private static Task<PressingApiClient> StaffAsync(string user, string password)
    {
        lock (Staff)
        {
            if (!Staff.TryGetValue(user, out Task<PressingApiClient>? task))
            {
                Staff[user] = task = Task.Run(async () =>
                {
                    var api = new PressingApiClient(E2EEnvironment.ApiUrl);
                    await api.LoginStaffAsync(user, password);
                    return api;
                });
            }

            return task;
        }
    }

    /// <summary>Nouveau client avec une commande de 2 500 non payée (numéros uniques : plusieurs exécutions sur la même base).</summary>
    private static async Task<(string Phone, OrderDto Order, PressingApiClient? Portal)> NewOrderAsync(bool withPortal = false)
    {
        var admin = await StaffAsync("admin", "Admin@2026!");
        string digits = Random.Shared.Next(100000, 999999).ToString();
        string phone = "6" + "9" + digits + "7";
        var client = (await admin.CreateClientAsync(new CreateClientRequest(
            "Sam", "Choix" + digits, phone, phone, $"sam.{digits}@example.com", null, null, SiteFixture.ClientPassword, false)))!;
        var category = (await admin.GetCatalogAsync())!.First(c => c.Prices.Any(p => p.IsActive));
        var price = category.Prices.First(p => p.IsActive);
        var order = (await admin.CreateOrderAsync(new CreateOrderRequest(
            client.Id,
            [new CreateOrderItemRequest(category.Id, price.ServiceType, 1, 2500, false, null, "E2E SasPay", null)],
            false, null, DeliveryType.StorePickup, null, 0, 0, null, 0, null, 0, PaymentMethod.Cash, null)))!;
        if (!withPortal) return (phone, order, null);
        // Une connexion de plus sur l'API : à n'utiliser que si nécessaire (limitation de débit des connexions).
        var portal = new PressingApiClient(E2EEnvironment.ApiUrl);
        await portal.LoginClientAsync(phone, SiteFixture.ClientPassword);
        return (phone, order, portal);
    }

    [E2EFact]
    public async Task La_page_de_choix_propose_les_trois_fournisseurs_puis_le_lien_saspay_attend_la_confirmation_du_personnel()
    {
        var (phone, order, _) = await NewOrderAsync();
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        var watch = new ConsoleWatch(page);
        await page.LoginAsync(phone);

        await page.GotoAsync($"/compte/commandes/{order.Id}");
        var choices = page.Locator(".pay-providers");
        await Expect(choices).ToBeVisibleAsync();
        await Expect(choices.GetByText("CamerPay — Orange Money / MTN")).ToBeVisibleAsync();
        await Expect(choices.GetByText("SasPay — Mobile Money / carte")).ToBeVisibleAsync();
        await Expect(choices.GetByText("Lien SasPay")).ToBeVisibleAsync();
        await Expect(page.GetByAltText(new Regex("QR code pour payer le solde"))).ToBeVisibleAsync();
        await page.ScreenshotAsync(new() { Path = ScreenshotPath("page-choix-fournisseur.png"), FullPage = true });

        // Lien SasPay : montant exact et ticket affichés, paiement en attente de confirmation par le personnel.
        await choices.GetByText("Lien SasPay").ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("Payer le solde en ligne") }).ClickAsync();
        await page.WaitForURLAsync(new Regex(@"/compte/paiements/\d+/payer$"), new() { Timeout = 20000 });
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("Payer par lien SasPay");
        await Expect(page.GetByTestId("saspay-link-amount")).ToContainTextAsync(Amount);
        await Expect(page.GetByTestId("saspay-link-ticket")).ToHaveTextAsync(order.TicketNumber);
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Ouvrir le lien SasPay" })).ToHaveAttributeAsync("href", "https://link.saspay.me/demo-e2e");
        await page.ScreenshotAsync(new() { Path = ScreenshotPath("page-lien-saspay.png"), FullPage = true });

        await page.GetByRole(AriaRole.Link, new() { Name = "J'ai payé" }).ClickAsync();
        await page.WaitForURLAsync(new Regex(@"/compte/paiements/\d+/retour$"));
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("En attente de confirmation par le pressing");

        // Le personnel (responsable) confirme : un seul encaissement, même si la confirmation est répétée.
        var manager = await StaffAsync("manager", "Manager@2026!");
        var pending = (await manager.GetOrderOnlinePaymentsAsync(order.Id))!.Single();
        Assert.True(pending.NeedsManualConfirmation);
        await manager.ConfirmOnlinePaymentAsync(pending.Id, "SP-E2E-" + order.Id);
        await Assert.ThrowsAsync<ApiException>(() => manager.ConfirmOnlinePaymentAsync(pending.Id, "SP-E2E-AUTRE"));

        await page.ReloadAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("Paiement reçu");
        var after = (await manager.GetOrderAsync(order.Id))!;
        Assert.Equal(0m, after.Balance);
        Assert.Single(after.Payments);
        Assert.Empty(watch.Errors);
    }

    [E2EFact]
    public async Task Payer_avec_saspay_simule_depuis_la_page_de_choix()
    {
        var (phone, order, _) = await NewOrderAsync();
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        await page.LoginAsync(phone);

        await page.GotoAsync($"/compte/commandes/{order.Id}");
        await page.Locator(".pay-providers").GetByText("SasPay — Mobile Money / carte").ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("Payer le solde en ligne") }).ClickAsync();
        await page.WaitForURLAsync(new Regex(@"/compte/paiements/\d+/retour$"), new() { Timeout = 20000 });
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("Paiement reçu");

        var manager = await StaffAsync("manager", "Manager@2026!");
        var online = (await manager.GetOrderOnlinePaymentsAsync(order.Id))!.Single();
        Assert.Equal("saspay", online.Provider);
        Assert.Equal(0m, (await manager.GetOrderAsync(order.Id))!.Balance);
    }

    [E2EFact]
    public async Task Le_QR_du_solde_ouvre_la_page_publique_qui_cree_le_paiement_a_la_validation()
    {
        var (_, order, portal) = await NewOrderAsync(withPortal: true);
        string url = (await portal!.GetPortalPayLinkAsync(order.Id))!.Url!;
        Assert.StartsWith(E2EEnvironment.WebUrl + "/payer/", url);

        // Page ouverte par un autre téléphone : aucune connexion. Ouvrir la page ne crée aucun paiement.
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        var watch = new ConsoleWatch(page);
        await page.GotoAsync(url);
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync(order.TicketNumber);
        await Expect(page.GetByTestId("pay-balance")).ToContainTextAsync(Amount);
        Assert.Empty((await (await StaffAsync("manager", "Manager@2026!")).GetOrderOnlinePaymentsAsync(order.Id))!);
        await page.ScreenshotAsync(new() { Path = ScreenshotPath("page-payer-qr.png"), FullPage = true });

        await page.GetByRole(AriaRole.Button, new() { Name = "Payer le solde en ligne" }).ClickAsync();
        await page.WaitForURLAsync(new Regex(@"/payer/retour/\d+\?t="), new() { Timeout = 20000 });
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("Paiement reçu");
        Assert.Empty(watch.Errors);

        var manager = await StaffAsync("manager", "Manager@2026!");
        Assert.Equal(0m, (await manager.GetOrderAsync(order.Id))!.Balance);
        Assert.Single((await manager.GetOrderAsync(order.Id))!.Payments);

        // Lien invalide ou falsifié : message clair, rien n'est créé.
        await page.GotoAsync(E2EEnvironment.WebUrl + "/payer/n-importe-quoi");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("Lien invalide");
    }

    private static string ScreenshotPath(string name)
    {
        string dir = Path.Combine(Path.GetTempPath(), "pressing-e2e-shots");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }
}

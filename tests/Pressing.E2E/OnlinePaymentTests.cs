using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Pressing.Client;
using static Microsoft.Playwright.Assertions;

namespace Pressing.E2E;

/// <summary>Paiement du solde en ligne depuis l'espace client, avec la passerelle simulée (aucun appel réseau externe).</summary>
[Collection(SiteCollection.Name)]
public sealed class OnlinePaymentTests(SiteFixture site)
{
    private const string Fatou = "fatou.diabate@example.com"; // commande déposée avec un solde à payer

    private static async Task<int> OrderWithBalanceAsync(string identifier)
    {
        using var portal = new PressingApiClient(E2EEnvironment.ApiUrl);
        await portal.LoginClientAsync(identifier, SiteFixture.ClientPassword);
        var orders = await portal.GetPortalOrdersAsync() ?? [];
        return orders.First(o => o.Balance > 0 && o.Status != Pressing.Core.OrderStatus.Cancelled).Id;
    }

    [E2EFact]
    public async Task Payer_le_solde_en_ligne_puis_page_de_retour()
    {
        int orderId = await OrderWithBalanceAsync(Fatou);
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        var watch = new ConsoleWatch(page);

        await page.LoginAsync(Fatou);
        await page.GotoAsync($"/compte/commandes/{orderId}");
        var button = page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("Payer le solde en ligne") });
        await Expect(button).ToBeVisibleAsync();
        await Expect(page.GetByText("Mode démonstration")).ToBeVisibleAsync();
        await button.ClickAsync();

        await page.WaitForURLAsync(new Regex(@"/compte/paiements/\d+/retour$"), new() { Timeout = 20000 });
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("Paiement reçu");

        // La commande est soldée : plus de bouton, et le paiement apparaît en Mobile Money.
        await page.GotoAsync($"/compte/commandes/{orderId}");
        await Expect(page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("Payer le solde en ligne") })).ToHaveCountAsync(0);
        await Expect(page.GetByText("Mobile Money").First).ToBeVisibleAsync();
        Assert.Empty(watch.Errors);
    }

    [E2EFact]
    public async Task Le_formulaire_de_paiement_exige_le_jeton_anti_falsification()
    {
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        await page.LoginAsync("koffi.yao@example.com");

        var response = await context.APIRequest.PostAsync(E2EEnvironment.WebUrl + "/compte/commandes/1/payer",
            new() { MaxRedirects = 0, FailOnStatusCode = false });
        Assert.Equal(400, response.Status);
    }
}

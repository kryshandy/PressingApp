using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Pressing.Client;
using static Microsoft.Playwright.Assertions;

namespace Pressing.E2E;

/// <summary>Connexion du personnel partagée par les tests de cette série : la limitation de débit des connexions (12 par minute) est vite atteinte.</summary>
internal static class StaffApi
{
    private static readonly Lazy<Task<PressingApiClient>> Cashier = new(async () =>
    {
        var api = new PressingApiClient(E2EEnvironment.ApiUrl);
        await api.LoginStaffAsync("caisse", "Caisse@2026!");
        return api;
    });

    public static Task<PressingApiClient> GetAsync() => Cashier.Value;
}

/// <summary>Paiement du solde en ligne depuis l'espace client, avec la passerelle simulée (aucun appel réseau externe).</summary>
[Collection(SiteCollection.Name)]
public sealed class OnlinePaymentTests(SiteFixture site)
{
    private const string Fatou = "fatou.diabate@example.com"; // commande n°5 déposée, avec un solde à payer

    [E2EFact]
    public async Task Payer_le_solde_en_ligne_puis_page_de_retour()
    {
        var staff = await StaffApi.GetAsync();
        var order = (await staff.GetOrderByTicketAsync($"PRESS-{DateTime.Now:yyyy}-00005")
                     ?? await staff.GetOrderByTicketAsync($"PRESS-{DateTime.Now.AddDays(-1):yyyy}-00005"))!;
        Assert.True(order.Balance > 0, "la commande de démonstration doit avoir un solde");

        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        var watch = new ConsoleWatch(page);

        await page.LoginAsync(Fatou);

        // Sans jeton anti-falsification, le formulaire de paiement est refusé (même session connectée).
        var forged = await context.APIRequest.PostAsync($"{E2EEnvironment.WebUrl}/compte/commandes/{order.Id}/payer",
            new() { MaxRedirects = 0, FailOnStatusCode = false });
        Assert.Equal(400, forged.Status);

        await page.GotoAsync($"/compte/commandes/{order.Id}");
        var button = page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("Payer le solde en ligne") });
        await Expect(button).ToBeVisibleAsync();
        await Expect(page.GetByText("Mode démonstration")).ToBeVisibleAsync();
        await button.ClickAsync();

        await page.WaitForURLAsync(new Regex(@"/compte/paiements/\d+/retour$"), new() { Timeout = 20000 });
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("Paiement reçu");

        // La commande est soldée : plus de bouton, et le paiement apparaît en Mobile Money.
        await page.GotoAsync($"/compte/commandes/{order.Id}");
        await Expect(page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("Payer le solde en ligne") })).ToHaveCountAsync(0);
        await Expect(page.GetByText("Mobile Money").First).ToBeVisibleAsync();
        Assert.Empty(watch.Errors);

        var after = (await staff.GetOrderAsync(order.Id))!;
        Assert.Equal(0m, after.Balance);
        Assert.Single(after.Payments, p => p.Method == Pressing.Core.PaymentMethod.MobileMoney);
    }
}

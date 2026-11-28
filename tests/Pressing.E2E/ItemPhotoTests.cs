using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Pressing.E2E;

/// <summary>Photos de l'état des articles au dépôt, visibles dans le détail de la commande de l'espace client.</summary>
[Collection(SiteCollection.Name)]
public sealed class ItemPhotoTests(SiteFixture site)
{
    private const string Koffi = "koffi.yao@example.com"; // commande n°2

    // PNG 1×1 valide (pixel ambre).
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [E2EFact]
    public async Task Les_photos_du_depot_sont_visibles_dans_la_commande_du_client()
    {
        var staff = await StaffApi.GetAsync();
        var order = (await staff.GetOrderByTicketAsync($"PRESS-{DateTime.Now.AddHours(-4):yyyy}-00002"))!;
        var photo = (await staff.UploadItemPhotoAsync(order.Id, order.Items[0].Id, Png, "defaut.png", "accroc au niveau de la manche"))!;

        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        var watch = new ConsoleWatch(page);
        await page.LoginAsync(Koffi);
        await page.GotoAsync($"/compte/commandes/{order.Id}");

        var image = page.GetByRole(AriaRole.Img, new() { Name = "Photo de l'article au dépôt : accroc au niveau de la manche" });
        await Expect(image).ToBeVisibleAsync();
        // Chargement différé (loading="lazy") : on attend que l'image soit réellement décodée.
        await page.WaitForFunctionAsync("() => [...document.images].some(i => i.alt.includes('accroc') && i.complete && i.naturalWidth > 0)");
        await Expect(page.GetByText("accroc au niveau de la manche").First).ToBeVisibleAsync();

        // Sans session, la photo n'est pas servie (redirection vers la connexion). Le cloisonnement entre clients est
        // couvert par les tests d'intégration de l'API (PhotoApiTests).
        await using var anonymous = await site.NewContextAsync();
        var redirected = await anonymous.APIRequest.GetAsync($"{E2EEnvironment.WebUrl}/compte/photos/{photo.Id}",
            new() { MaxRedirects = 0 });
        Assert.Equal(302, redirected.Status);

        Assert.Empty(watch.Errors);
    }
}

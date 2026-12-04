using System.Net;
using System.Net.Http.Headers;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Branding;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>Marque blanche : couleurs et logo de l'enseigne, lus sans connexion, modifiables par l'administrateur.</summary>
[Collection("Api")]
public class BrandingApiTests
{
    private static readonly byte[] Png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52, 0x00, 0x00, 0x00, 0x01,
        0x00, 0x00, 0x00, 0x01, 0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4, 0x89, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x44, 0x41,
        0x54, 0x78, 0x9C, 0x63, 0x60, 0x00, 0x02, 0x00, 0x00, 0x05, 0x00, 0x01, 0xE9, 0xFA, 0xDC, 0xD8, 0x00, 0x00, 0x00, 0x00,
        0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82
    ];

    [Fact]
    public async Task Couleurs_et_logo_de_l_enseigne_de_bout_en_bout()
    {
        using var factory = new ApiFactory();
        PressingApiClient anonymous = factory.NewApiClient();
        BrandingInfo initial = (await anonymous.GetBrandingAsync())!;
        Assert.Equal(BrandPalette.DefaultPrimary, initial.Palette.Primary);
        Assert.Null(initial.LogoVersion);

        PressingApiClient admin = await factory.AdminAsync();
        await admin.UpdateSettingsAsync(new Dictionary<string, string>
        {
            [SettingsKeys.BrandPrimaryColor] = "1d4ed8",
            [SettingsKeys.BrandSecondaryColor] = "#123",
            [SettingsKeys.ShopName] = "Pressing La Rosée"
        });
        await admin.UploadBrandingLogoAsync(Png);

        BrandingInfo branded = (await anonymous.GetBrandingAsync())!;
        Assert.Equal("Pressing La Rosée", branded.Name);
        Assert.Equal("#1D4ED8", branded.Palette.Primary);           // normalisée
        Assert.Equal("#112233", branded.Palette.Secondary);
        Assert.Equal("#FFFFFF", branded.Palette.OnPrimary);         // bleu foncé : texte blanc
        Assert.NotNull(branded.LogoVersion);
        Assert.Equal(Png, await anonymous.GetBrandingLogoAsync());

        await admin.DeleteBrandingLogoAsync();
        Assert.Null((await anonymous.GetBrandingAsync())!.LogoVersion);
    }

    [Fact]
    public async Task Couleur_et_logo_invalides_refuses_et_reserve_a_l_admin()
    {
        using var factory = new ApiFactory();
        PressingApiClient admin = await factory.AdminAsync();

        var couleur = await Assert.ThrowsAsync<ApiException>(() =>
            admin.UpdateSettingsAsync(new Dictionary<string, string> { [SettingsKeys.BrandPrimaryColor] = "bleu" }));
        Assert.Contains("#RRGGBB", couleur.Message);

        var image = await Assert.ThrowsAsync<ApiException>(() => admin.UploadBrandingLogoAsync("<svg>pas une image</svg>"u8.ToArray()));
        Assert.Equal(HttpStatusCode.BadRequest, image.StatusCode);
        Assert.Contains("PNG ou JPEG", image.Message);

        var manager = await Assert.ThrowsAsync<ApiException>(async () => await (await factory.ManagerAsync()).UploadBrandingLogoAsync(Png));
        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
    }

    [Theory]
    [InlineData("#C8A15A", "#1B1407")]   // laiton clair : texte foncé
    [InlineData("#0B3D2E", "#FFFFFF")]   // vert sombre : texte blanc
    [InlineData("#FFE600", "#1B1407")]
    public void Palette_choisit_le_texte_le_plus_lisible(string primary, string on) =>
        Assert.Equal(on, BrandPalette.From(primary, null).OnPrimary);

    [Fact]
    public void Teinte_de_texte_assombrie_jusqu_a_un_contraste_lisible()
    {
        BrandPalette palette = BrandPalette.From("#FFE600", null);   // jaune vif illisible sur ivoire
        Assert.NotEqual(palette.Primary, palette.PrimaryText);
        Assert.Null(BrandPalette.Normalize("12345"));
        Assert.Equal("#AABBCC", BrandPalette.Normalize("abc"));
    }
}

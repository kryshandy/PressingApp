using Pressing.Client;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Services;

/// <summary>
/// Identité de l'enseigne affichée par le Desktop (marque blanche) : nom, logo et couleur principale, lus sur le serveur
/// au démarrage. Sans serveur joignable, l'identité par défaut « Pressing Éclat » reste en place.
/// </summary>
public static class BrandIdentity
{
    public const string ProductName = "Pressing Éclat";

    public static string Name { get; private set; } = ProductName;

    public static string Slogan { get; private set; } = "Le soin du linge, l'exigence du service.";

    public static Image? Logo { get; private set; }

    /// <summary>Charge l'identité (3 s au plus) ; n'échoue jamais.</summary>
    public static void TryLoad(PressingApiClient api)
    {
        try
        {
            Task.Run(async () => await LoadAsync(api)).Wait(TimeSpan.FromSeconds(3));
        }
        catch (Exception)
        {
            // Identité par défaut.
        }
    }

    public static async Task LoadAsync(PressingApiClient api)
    {
        BrandingInfo? info = await api.GetBrandingAsync();
        if (info is null) return;
        Name = string.IsNullOrWhiteSpace(info.Name) ? ProductName : info.Name.Trim();
        if (!string.IsNullOrWhiteSpace(info.Slogan)) Slogan = info.Slogan.Trim();
        Theme.ApplyBrand(info.Palette);
        Image? previous = Logo;
        Logo = null;
        if (info.LogoVersion is not null)
        {
            byte[] bytes = await api.GetBrandingLogoAsync();
            if (bytes.Length > 0)
            {
                using var stream = new MemoryStream(bytes);
                Logo = new Bitmap(Image.FromStream(stream));
            }
        }

        previous?.Dispose();
    }
}

using Pressing.Core;
using Pressing.Core.Branding;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>Identité visuelle de l'enseigne (nom, couleurs, logo) : lue sans connexion par le Desktop et le site.</summary>
public sealed record BrandingDto(string Name, string Slogan, BrandPalette Palette, string? LogoVersion);

/// <summary>
/// Identité visuelle : chaque pressing qui achète le logiciel affiche son nom, son logo et ses couleurs (marque blanche).
/// Les couleurs sont des paramètres (PUT /api/settings) ; le logo a ses routes (PNG ou JPEG, 1 Mo au plus).
/// </summary>
public static class BrandingEndpoints
{
    public static IEndpointRouteBuilder MapBrandingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/public/branding", async (SettingsService settings, BrandingStore store, CancellationToken ct) =>
        {
            Dictionary<string, string> values = await settings.GetAllAsync(ct);
            return Results.Ok(new BrandingDto(
                values[SettingsKeys.ShopName], values[SettingsKeys.ShopSlogan],
                BrandPalette.From(values[SettingsKeys.BrandPrimaryColor], values[SettingsKeys.BrandSecondaryColor]),
                store.LogoVersion));
        }).WithTags("Public").RequireRateLimiting("tracking");

        app.MapGet("/api/public/branding/logo", (BrandingStore store, HttpContext http) =>
        {
            if (store.GetLogo() is not { } logo) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=86400";
            http.Response.Headers.ETag = $"\"{logo.Version}\"";
            return Results.File(logo.Bytes, logo.ContentType);
        }).WithTags("Public");

        var admin = app.MapGroup("/api/admin/branding").WithTags("Identité visuelle").RequireAuthorization("AdminOnly");

        // Corps brut image/png ou image/jpeg (le type réel est vérifié par la signature du fichier).
        admin.MapPut("/logo", async (HttpRequest request, BrandingStore store, AuditService audit, CurrentUser user, CancellationToken ct) =>
        {
            using var buffer = new MemoryStream();
            await request.Body.CopyToAsync(buffer, ct);
            if (buffer.Length > BrandingStore.MaxLogoBytes) throw new ArgumentException("Le logo dépasse 1 Mo : réduisez l'image (512 × 512 pixels suffisent).");
            string version = store.SaveLogo(buffer.ToArray());
            await audit.LogAsync(user, "branding-logo", "Settings", null, "Logo de l'enseigne remplacé", ct: ct);
            return Results.Ok(new { logoVersion = version });
        });

        admin.MapDelete("/logo", async (BrandingStore store, AuditService audit, CurrentUser user, CancellationToken ct) =>
        {
            if (store.DeleteLogo()) await audit.LogAsync(user, "branding-logo", "Settings", null, "Logo de l'enseigne retiré", ct: ct);
            return Results.NoContent();
        });

        return app;
    }
}

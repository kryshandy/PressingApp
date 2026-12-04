using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Pressing.Client;
using Pressing.Core.Options;

namespace Pressing.Web.Infrastructure;

/// <summary>Informations publiques de la boutique (cache court) : évite un appel API par page.</summary>
public sealed class ShopDirectory
{
    private const string Key = "public-info";
    private const string LastGoodKey = "public-info-last-good";
    private const string DownKey = "public-info-down";

    public static readonly ShopInfo Fallback = new(
        "Pressing Éclat", "Pressing Éclat", "", "", "", "", "",
        "L'art du linge impeccable", "FCFA", "", "");

    private readonly PortalApi _portal;
    private readonly IMemoryCache _cache;

    public ShopDirectory(PortalApi portal, IMemoryCache cache)
    {
        _portal = portal;
        _cache = cache;
    }

    /// <summary>Lève <see cref="ApiException"/> si l'API est injoignable et qu'aucune copie n'existe.</summary>
    public async Task<PublicInfoDto> GetAsync(CancellationToken ct = default)
    {
        if (_cache.TryGetValue(Key, out PublicInfoDto? cached) && cached is not null) return cached;

        _cache.TryGetValue(LastGoodKey, out PublicInfoDto? lastGood);
        if (_cache.TryGetValue(DownKey, out _))
        {
            if (lastGood is not null) return lastGood;
            throw ApiException.Unreachable(_portal.Api.BaseUrl, new InvalidOperationException("API indisponible (cache négatif)."));
        }

        try
        {
            var info = await _portal.Api.GetPublicInfoAsync(ct)
                       ?? throw new ApiException(HttpStatusCode.BadGateway, "Réponse vide du serveur.");
            _cache.Set(Key, info, TimeSpan.FromMinutes(2));
            _cache.Set(LastGoodKey, info, TimeSpan.FromHours(6));
            return info;
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.ServiceUnavailable)
        {
            _cache.Set(DownKey, true, TimeSpan.FromSeconds(8));
            if (lastGood is not null) return lastGood;
            throw;
        }
    }

    /// <summary>
    /// Modules activés par la licence du pressing (cache 2 min). En cas d'erreur : tout affiché (l'API répondra
    /// elle-même par une page neutre si un module n'est pas inclus).
    /// </summary>
    public async Task<PublicFeaturesInfo> GetFeaturesAsync(CancellationToken ct = default)
    {
        const string featuresKey = "public-features";
        if (_cache.TryGetValue(featuresKey, out PublicFeaturesInfo? cached) && cached is not null) return cached;
        try
        {
            PublicFeaturesInfo features = await _portal.Api.GetPublicFeaturesAsync(ct) ?? new PublicFeaturesInfo(true, true, true);
            _cache.Set(featuresKey, features, TimeSpan.FromMinutes(2));
            return features;
        }
        catch (ApiException)
        {
            return new PublicFeaturesInfo(true, true, true);
        }
    }

    /// <summary>Identité visuelle (cache 2 min) ; palette par défaut si l'API ne répond pas.</summary>
    public async Task<BrandingInfo> GetBrandingAsync(CancellationToken ct = default)
    {
        const string brandingKey = "branding";
        if (_cache.TryGetValue(brandingKey, out BrandingInfo? cached) && cached is not null) return cached;
        try
        {
            BrandingInfo branding = await _portal.Api.GetBrandingAsync(ct)
                                    ?? throw new ApiException(HttpStatusCode.BadGateway, "Réponse vide du serveur.");
            _cache.Set(brandingKey, branding, TimeSpan.FromMinutes(2));
            return branding;
        }
        catch (ApiException)
        {
            return new BrandingInfo(Fallback.Name, Fallback.Slogan, Pressing.Core.Branding.BrandPalette.From(null, null), null);
        }
    }

    /// <summary>Logo de l'enseigne servi par le site lui-même (CSP « img-src 'self' ») ; null s'il n'y en a pas.</summary>
    public async Task<byte[]?> GetLogoAsync(string version, CancellationToken ct = default)
    {
        string key = "logo-" + version;
        if (_cache.TryGetValue(key, out byte[]? cached)) return cached;
        try
        {
            byte[] bytes = await _portal.Api.GetBrandingLogoAsync(ct);
            _cache.Set(key, bytes, TimeSpan.FromMinutes(30));
            return bytes;
        }
        catch (ApiException)
        {
            return null;
        }
    }

    /// <summary>Version tolérante (en-tête, pied de page) : ne lève jamais.</summary>
    public async Task<ShopInfo> GetShopAsync(CancellationToken ct = default)
    {
        try { return (await GetAsync(ct)).Shop; }
        catch (ApiException) { return Fallback; }
    }
}

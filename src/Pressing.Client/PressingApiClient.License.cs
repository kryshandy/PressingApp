using Pressing.Core.Licensing;

namespace Pressing.Client;

public sealed partial class PressingApiClient
{
    /// <summary>État de la licence du serveur (personnel).</summary>
    public Task<LicenseStatusDto?> GetLicenseAsync(CancellationToken ct = default) =>
        GetAsync<LicenseStatusDto>("api/license", ct);

    /// <summary>Modules visibles par le site (public).</summary>
    public Task<PublicFeaturesInfo?> GetPublicFeaturesAsync(CancellationToken ct = default) =>
        GetAsync<PublicFeaturesInfo>("api/public/features", ct);

    /// <summary>Import d'une licence (administrateur) : texte complet de la clé ou contenu du fichier .lic.</summary>
    public Task<LicenseStatusDto?> ImportLicenseAsync(string license, CancellationToken ct = default) =>
        PostAsync<LicenseStatusDto>("api/admin/license", new ImportLicenseRequest(license), ct);

    public Task<List<LicenseStationDto>?> GetLicenseStationsAsync(CancellationToken ct = default) =>
        GetAsync<List<LicenseStationDto>>("api/admin/license/stations", ct);

    public Task ReleaseLicenseStationAsync(string stationId, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"api/admin/license/stations/{Uri.EscapeDataString(stationId)}", null, false, ct);
}

/// <summary>Modules publics de la licence (GET /api/public/features).</summary>
public sealed record PublicFeaturesInfo(bool Portal, bool OnlinePayments, bool Operational);

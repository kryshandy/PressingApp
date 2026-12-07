using Pressing.Api.Infrastructure;
using Pressing.Core.Licensing;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>Licence : état (personnel), modules publics (site), import et postes (administrateur).</summary>
public static class LicenseEndpoints
{
    public static IEndpointRouteBuilder MapLicenseEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/license", async (LicenseService license, CancellationToken ct) =>
                Results.Ok(await license.GetStatusAsync(ct)))
            .WithTags("Licence")
            .RequireAuthorization("StaffOnly");

        // Pour le site web : quels modules afficher. Aucune donnée sur le client ni sur la licence elle-même.
        app.MapGet("/api/public/features", async (LicenseService license, CancellationToken ct) =>
            {
                LicenseStatusDto status = await license.GetStatusAsync(ct);
                return Results.Ok(new PublicFeaturesDto(
                    status.Has(LicenseFeatures.Portal), status.Has(LicenseFeatures.OnlinePayments), status.CanCreate));
            })
            .WithTags("Public")
            .RequireRateLimiting("tracking");

        var admin = app.MapGroup("/api/admin/license").WithTags("Licence").RequireAuthorization("AdminOnly");

        admin.MapPost("/", async (ImportLicenseRequest request, LicenseService license, AuditService audit, CurrentUser user, CancellationToken ct) =>
        {
            LicenseStatusDto status = await license.ImportAsync(request.License, ct);
            await audit.LogAsync(user, "license-import", "License", status.LicenseId,
                $"Licence {status.LicenseId} importée : {status.EditionLabel}, {status.Customer}", ct: ct);
            return Results.Ok(status);
        });

        admin.MapGet("/stations", async (LicenseService license, CancellationToken ct) =>
            Results.Ok(await license.GetStationsAsync(ct)));

        admin.MapDelete("/stations/{id}", async (string id, LicenseService license, AuditService audit, CurrentUser user, CancellationToken ct) =>
        {
            if (!await license.ReleaseStationAsync(id, ct)) return Results.NotFound(new { message = "Poste inconnu." });
            await audit.LogAsync(user, "license-station-release", "License", id, "Poste libéré", ct: ct);
            return Results.NoContent();
        });

        return app;
    }
}

public sealed record PublicFeaturesDto(bool Portal, bool OnlinePayments, bool Operational);

using Pressing.Api.Infrastructure;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Core.Licensing;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>
/// Collecte et livraison. Personnel : missions, créneaux, feuille de tournée, clôture ; managers : zones et livreurs.
/// Espace client : demande, suivi et annulation de ses propres demandes.
/// </summary>
public static class DeliveryEndpoints
{
    public static IEndpointRouteBuilder MapDeliveryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/deliveries").WithTags("Collecte et livraison");

        group.MapGet("/", async (DateTime? from, DateTime? to, DeliveryStatus? status, int? courierId, int? clientId,
                DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(from ?? DateTime.Today, to ?? from ?? DateTime.Today, status, courierId, clientId, ct)))
            .RequireAuthorization("StaffOnly");

        group.MapGet("/requests", async (DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.PendingRequestsAsync(ct))).RequireAuthorization("StaffOnly");

        group.MapGet("/slots", async (DateTime? from, int? days, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.GetSlotsAsync(from ?? DateTime.Today, days ?? 7, ct))).RequireAuthorization("StaffOnly");

        group.MapGet("/{id:int}", async (int id, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.GetAsync(id, ct))).RequireAuthorization("StaffOnly");

        group.MapPost("/", async (CreateDeliveryRequest request, CurrentUser user, DeliveryService service, CancellationToken ct) =>
        {
            DeliveryMissionDto dto = await service.CreateAsync(request, user, ct);
            return Results.Created($"/api/deliveries/{dto.Id}", dto);
        }).RequireAuthorization("StaffOnly").RequireLicenseOperational();

        group.MapPut("/{id:int}", async (int id, UpdateDeliveryRequest request, CurrentUser user, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.UpdateAsync(id, request, user, ct))).RequireAuthorization("StaffOnly");

        group.MapPost("/{id:int}/start", async (int id, CurrentUser user, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.StartAsync(id, user, ct))).RequireAuthorization("StaffOnly");

        group.MapPost("/{id:int}/complete", async (int id, CompleteDeliveryRequest request, CurrentUser user, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.CompleteAsync(id, request, user, ct))).RequireAuthorization("StaffOnly");

        group.MapPost("/{id:int}/fail", async (int id, DeliveryReasonRequest request, CurrentUser user, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.FailAsync(id, request.Reason, user, ct))).RequireAuthorization("StaffOnly");

        group.MapPost("/{id:int}/cancel", async (int id, DeliveryReasonRequest request, CurrentUser user, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.CancelAsync(id, request.Reason, user, ct))).RequireAuthorization("StaffOnly");

        group.MapGet("/run-sheet", async (DateTime? date, int? courierId, DeliveryService service, CancellationToken ct) =>
        {
            (byte[] bytes, string fileName) = await service.GetRunSheetAsync(date ?? DateTime.Today, courierId, ct);
            return Results.File(bytes, "application/pdf", fileName);
        }).RequireAuthorization("StaffOnly");

        group.MapGet("/zones", async (bool? includeInactive, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.ListZonesAsync(includeInactive ?? false, ct))).RequireAuthorization("StaffOnly");

        group.MapPost("/zones", async (SaveDeliveryZoneRequest request, CurrentUser user, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.SaveZoneAsync(null, request, user, ct))).RequireAuthorization("ManagerOrAdmin");

        group.MapPut("/zones/{id:int}", async (int id, SaveDeliveryZoneRequest request, CurrentUser user, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.SaveZoneAsync(id, request, user, ct))).RequireAuthorization("ManagerOrAdmin");

        group.MapGet("/couriers", async (bool? includeInactive, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.ListCouriersAsync(includeInactive ?? false, ct))).RequireAuthorization("StaffOnly");

        group.MapPost("/couriers", async (SaveCourierRequest request, CurrentUser user, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.SaveCourierAsync(null, request, user, ct))).RequireAuthorization("ManagerOrAdmin");

        group.MapPut("/couriers/{id:int}", async (int id, SaveCourierRequest request, CurrentUser user, DeliveryService service, CancellationToken ct) =>
            Results.Ok(await service.SaveCourierAsync(id, request, user, ct))).RequireAuthorization("ManagerOrAdmin");

        // Espace client : ses demandes uniquement.
        var portal = app.MapGroup("/api/portal/deliveries").WithTags("Espace client").RequireAuthorization("ClientOnly")
            .RequireLicenseFeature(LicenseFeatures.Portal);

        portal.MapGet("/", async (CurrentUser current, DeliveryService service, CancellationToken ct) =>
            current.ClientId is int id ? Results.Ok(await service.ListForClientAsync(id, ct)) : Results.Unauthorized());

        portal.MapGet("/options", async (CurrentUser current, DeliveryService service, CancellationToken ct) =>
            current.ClientId is null
                ? Results.Unauthorized()
                : Results.Ok(new PortalDeliveryOptionsDto(await service.ListZonesAsync(false, ct), await service.GetSlotsAsync(DateTime.Today, 14, ct))));

        portal.MapPost("/", async (PortalDeliveryRequest request, CurrentUser current, DeliveryService service, CancellationToken ct) =>
            current.ClientId is int id ? Results.Ok(await service.RequestFromPortalAsync(id, request, ct)) : Results.Unauthorized());

        portal.MapPost("/{missionId:int}/cancel", async (int missionId, CurrentUser current, DeliveryService service, CancellationToken ct) =>
            current.ClientId is int id ? Results.Ok(await service.CancelByClientAsync(id, missionId, ct)) : Results.Unauthorized());

        return app;
    }
}

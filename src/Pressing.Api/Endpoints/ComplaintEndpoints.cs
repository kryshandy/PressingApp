using Pressing.Core.Dtos;
using Pressing.Core.Entities.Complaints;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

public static class ComplaintEndpoints
{
    public static IEndpointRouteBuilder MapComplaintEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/complaints")
            .WithTags("Réclamations")
            .RequireAuthorization("StaffOnly");

        group.MapGet("/", async (
            ComplaintService service,
            ComplaintStatus? status,
            int? orderId,
            CancellationToken ct) =>
            Results.Ok(await service.GetAsync(status, orderId, ct)));

        group.MapGet("/{id:int}", async (
            int id,
            ComplaintService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetByIdAsync(id, ct)));

        group.MapPost("/", async (
            CreateComplaintRequest request,
            CurrentUser current,
            ComplaintService service,
            CancellationToken ct) =>
        {
            ComplaintDto dto = await service.CreateAsync(request, current, ct);
            return Results.Created($"/api/complaints/{dto.Id}", dto);
        });

        group.MapPut("/{id:int}", async (
            int id,
            UpdateComplaintRequest request,
            CurrentUser current,
            ComplaintService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateAsync(id, request, current, ct)));

        return app;
    }
}

using Pressing.Core.Dtos;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>Productivité et objectifs par employé : tableau d'équipe pour les managers, avancement personnel pour chacun.</summary>
public static class ProductivityEndpoints
{
    public static IEndpointRouteBuilder MapProductivityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/productivity").WithTags("Productivité");

        group.MapGet("/", async (string? month, ProductivityService productivity, CancellationToken ct) =>
            Results.Ok(await productivity.ReportAsync(month, ct))).RequireAuthorization("ManagerOrAdmin");

        // Chaque employé voit son propre avancement (jamais celui des collègues).
        group.MapGet("/me", async (string? month, CurrentUser user, ProductivityService productivity, CancellationToken ct) =>
        {
            if (user.StaffId is not int staffId) return Results.Forbid();
            ProductivityReportDto report = await productivity.ReportAsync(month, ct);
            StaffProductivityDto? mine = report.Staff.FirstOrDefault(s => s.StaffId == staffId);
            return mine is null ? Results.NotFound() : Results.Ok(mine);
        }).RequireAuthorization("StaffOnly");

        group.MapPut("/staff/{id:int}/objectives", async (int id, StaffObjectivesRequest request, CurrentUser user,
                ProductivityService productivity, CancellationToken ct) =>
            Results.Ok(await productivity.SetObjectivesAsync(id, request, user, ct)))
            .RequireAuthorization("ManagerOrAdmin");

        return app;
    }
}

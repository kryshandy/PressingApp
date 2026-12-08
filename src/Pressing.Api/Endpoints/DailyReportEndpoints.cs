using Pressing.Core.Dtos;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>Rapport de fin de journée : aperçu et envoi immédiat (managers).</summary>
public static class DailyReportEndpoints
{
    public static IEndpointRouteBuilder MapDailyReportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reports/daily").WithTags("Rapport du soir").RequireAuthorization("ManagerOrAdmin");

        group.MapGet("/", async (DateTime? date, DailyReportService reports, CancellationToken ct) =>
            Results.Ok(await reports.BuildAsync(date, ct)));

        group.MapPost("/send", async (SendDailyReportRequest request, DailyReportService reports, CancellationToken ct) =>
            Results.Ok(await reports.SendAsync(request.Date, request.To, ct)));

        return app;
    }
}

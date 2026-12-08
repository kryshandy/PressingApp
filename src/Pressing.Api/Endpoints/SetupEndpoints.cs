using Pressing.Core.Dtos;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>Assistant de première installation (administrateur) : état, enregistrement des réglages, « plus tard ».</summary>
public static class SetupEndpoints
{
    public static IEndpointRouteBuilder MapSetupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/setup").WithTags("Mise en service").RequireAuthorization("AdminOnly");

        group.MapGet("/status", async (SetupService setup, CancellationToken ct) =>
            Results.Ok(await setup.StatusAsync(ct)));

        group.MapPost("/complete", async (CompleteSetupRequest request, CurrentUser user, SetupService setup, CancellationToken ct) =>
            Results.Ok(await setup.CompleteAsync(request, user, ct)));

        group.MapPost("/skip", async (CurrentUser user, SetupService setup, CancellationToken ct) =>
            Results.Ok(await setup.SkipAsync(user, ct)));

        return app;
    }
}

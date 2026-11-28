using Pressing.Core.Dtos;
using Pressing.Core.Options;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>Photos de l'état des articles au dépôt : ajout et consultation par le personnel, consultation par le client concerné.</summary>
public static class PhotoEndpoints
{
    public static IEndpointRouteBuilder MapPhotoEndpoints(this IEndpointRouteBuilder app)
    {
        var staff = app.MapGroup("/api").WithTags("Photos").RequireAuthorization("StaffOnly");

        staff.MapPost("/orders/{orderId:int}/items/{itemId:int}/photos", async (
            int orderId,
            int itemId,
            IFormFile? file,
            [Microsoft.AspNetCore.Mvc.FromForm] string? caption,
            CurrentUser current,
            PhotoService photos,
            CancellationToken ct) =>
        {
            if (file is null || file.Length == 0)
                return Results.BadRequest(new { message = "Aucun fichier reçu : joignez une photo (champ « file »)." });

            // La taille annoncée est vérifiée avant toute lecture ; le service relit sous la même limite.
            await using Stream stream = file.OpenReadStream();
            ItemPhotoDto dto = await photos.AddAsync(orderId, itemId, stream, caption, current, ct);
            return Results.Created($"/api/photos/{dto.Id}", dto);
        })
        .DisableAntiforgery()
        .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(PhotoOptions.DefaultMaxBytes + 512 * 1024));

        staff.MapGet("/orders/{orderId:int}/items/{itemId:int}/photos", async (
            int orderId, int itemId, PhotoService photos, CancellationToken ct) =>
            Results.Ok(await photos.GetForItemAsync(orderId, itemId, ct)));

        staff.MapGet("/orders/{orderId:int}/photos", async (
            int orderId, PhotoService photos, CancellationToken ct) =>
            Results.Ok(await photos.GetForOrderAsync(orderId, ct)));

        staff.MapGet("/photos/{id:int}", async (int id, HttpResponse response, PhotoService photos, CancellationToken ct) =>
            await ServeAsync(await photos.GetFileAsync(id, null, ct), response));

        app.MapDelete("/api/photos/{id:int}", async (int id, CurrentUser current, PhotoService photos, CancellationToken ct) =>
        {
            await photos.DeleteAsync(id, current, ct);
            return Results.NoContent();
        }).WithTags("Photos").RequireAuthorization("ManagerOrAdmin");

        var portal = app.MapGroup("/api/portal").WithTags("Photos").RequireAuthorization("ClientOnly");

        portal.MapGet("/orders/{orderId:int}/photos", async (
            int orderId, CurrentUser current, PhotoService photos, CancellationToken ct) =>
        {
            if (!current.ClientId.HasValue) return Results.Unauthorized();
            IReadOnlyList<ItemPhotoDto>? list = await photos.GetForClientOrderAsync(current.ClientId.Value, orderId, ct);
            return list is null ? Results.NotFound(new { message = "Commande introuvable." }) : Results.Ok(list);
        });

        portal.MapGet("/photos/{id:int}", async (
            int id, CurrentUser current, HttpResponse response, PhotoService photos, CancellationToken ct) =>
        {
            if (!current.ClientId.HasValue) return Results.Unauthorized();
            return await ServeAsync(await photos.GetFileAsync(id, current.ClientId.Value, ct), response);
        });

        return app;
    }

    private static Task<IResult> ServeAsync(PhotoFile? file, HttpResponse response)
    {
        if (file is null)
            return Task.FromResult(Results.NotFound(new { message = "Photo introuvable." }));

        // Le type vient de la signature vérifiée à l'enregistrement, jamais du client ; nosniff empêche toute réinterprétation.
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers.CacheControl = "private, max-age=3600";
        response.Headers.ContentDisposition = "inline";
        return Task.FromResult(Results.File(file.Path, file.ContentType));
    }
}

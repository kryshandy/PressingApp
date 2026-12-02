using Pressing.Core.Dtos;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>Dépenses : saisie par le personnel (sortie de caisse), suppression et résultat réservés aux managers.</summary>
public static class ExpenseEndpoints
{
    public static IEndpointRouteBuilder MapExpenseEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/expenses").WithTags("Dépenses");

        group.MapGet("/categories", () => Results.Ok(ExpenseCategories.All)).RequireAuthorization("StaffOnly");

        group.MapGet("/", async (DateTime? from, DateTime? to, ExpenseService expenses, CancellationToken ct) =>
            Results.Ok(await expenses.ListAsync(from ?? DateTime.Today.AddDays(-29), to ?? DateTime.Today, ct)))
            .RequireAuthorization("StaffOnly");

        group.MapPost("/", async (CreateExpenseRequest request, CurrentUser user, ExpenseService expenses, CancellationToken ct) =>
        {
            ExpenseDto dto = await expenses.CreateAsync(request, user, ct);
            return Results.Created($"/api/expenses/{dto.Id}", dto);
        }).RequireAuthorization("StaffOnly");

        group.MapDelete("/{id:int}", async (int id, CurrentUser user, ExpenseService expenses, CancellationToken ct) =>
        {
            await expenses.DeleteAsync(id, user, ct);
            return Results.NoContent();
        }).RequireAuthorization("ManagerOrAdmin");

        group.MapGet("/summary", async (DateTime? from, DateTime? to, ExpenseService expenses, CancellationToken ct) =>
            Results.Ok(await expenses.SummaryAsync(from ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), to ?? DateTime.Today, ct)))
            .RequireAuthorization("ManagerOrAdmin");

        return app;
    }
}

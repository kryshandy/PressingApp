using Pressing.Api.Infrastructure;
using Pressing.Core.Dtos;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

/// <summary>
/// Comptes entreprises et factures groupées. Lecture du compte pour tout le personnel (dépôt sur compte au
/// comptoir) ; fiche, rattachement, facturation et annulation réservés aux managers ; règlement d'une facture
/// ouvert au personnel (encaissement au comptoir).
/// </summary>
public static class CorporateAccountEndpoints
{
    public static IEndpointRouteBuilder MapCorporateAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var accounts = app.MapGroup("/api/corporate-accounts").WithTags("Comptes entreprises");

        accounts.MapGet("/", async (bool? includeInactive, CorporateAccountService service, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(includeInactive ?? false, ct))).RequireAuthorization("StaffOnly");

        accounts.MapGet("/{id:int}", async (int id, CorporateAccountService service, CancellationToken ct) =>
            Results.Ok(await service.GetAsync(id, ct))).RequireAuthorization("StaffOnly");

        accounts.MapPost("/", async (SaveCorporateAccountRequest request, CurrentUser user, CorporateAccountService service, CancellationToken ct) =>
        {
            CorporateAccountDto dto = await service.CreateAsync(request, user, ct);
            return Results.Created($"/api/corporate-accounts/{dto.Id}", dto);
        }).RequireAuthorization("ManagerOrAdmin").RequireLicenseOperational();

        accounts.MapPut("/{id:int}", async (int id, SaveCorporateAccountRequest request, CurrentUser user, CorporateAccountService service, CancellationToken ct) =>
            Results.Ok(await service.UpdateAsync(id, request, user, ct))).RequireAuthorization("ManagerOrAdmin");

        accounts.MapGet("/{id:int}/statement", async (int id, CorporateAccountService service, CancellationToken ct) =>
            Results.Ok(await service.GetStatementAsync(id, ct))).RequireAuthorization("ManagerOrAdmin");

        accounts.MapPut("/clients/{clientId:int}", async (int clientId, SetClientCorporateAccountRequest request, CurrentUser user,
                CorporateAccountService service, CancellationToken ct) =>
            Results.Ok(await service.SetClientAccountAsync(clientId, request.CorporateAccountId, user, ct)))
            .RequireAuthorization("ManagerOrAdmin");

        accounts.MapPost("/{id:int}/invoices", async (int id, CreateCorporateInvoiceRequest request, CurrentUser user,
            CorporateAccountService service, CancellationToken ct) =>
        {
            CorporateInvoiceDto dto = await service.CreateInvoiceAsync(id, request, user, ct);
            return Results.Created($"/api/corporate-invoices/{dto.Id}", dto);
        }).RequireAuthorization("ManagerOrAdmin").RequireLicenseOperational();

        var invoices = app.MapGroup("/api/corporate-invoices").WithTags("Comptes entreprises");

        invoices.MapGet("/{id:int}", async (int id, CorporateAccountService service, CancellationToken ct) =>
            Results.Ok(await service.GetInvoiceAsync(id, ct))).RequireAuthorization("StaffOnly");

        invoices.MapGet("/{id:int}/pdf", async (int id, CorporateAccountService service, CancellationToken ct) =>
        {
            (byte[] bytes, string fileName) = await service.GetInvoicePdfAsync(id, ct);
            return Results.File(bytes, "application/pdf", fileName);
        }).RequireAuthorization("StaffOnly");

        invoices.MapPost("/{id:int}/payments", async (int id, PayCorporateInvoiceRequest request, CurrentUser user,
                CorporateAccountService service, CancellationToken ct) =>
            Results.Ok(await service.PayInvoiceAsync(id, request, user, ct))).RequireAuthorization("StaffOnly");

        invoices.MapPost("/{id:int}/cancel", async (int id, CurrentUser user, CorporateAccountService service, CancellationToken ct) =>
            Results.Ok(await service.CancelInvoiceAsync(id, user, ct))).RequireAuthorization("ManagerOrAdmin");

        return app;
    }
}

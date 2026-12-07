using Pressing.Core.Dtos;

namespace Pressing.Client;

/// <summary>Comptes entreprises et factures groupées.</summary>
public sealed partial class PressingApiClient
{
    public Task<List<CorporateAccountDto>?> GetCorporateAccountsAsync(bool includeInactive = false, CancellationToken ct = default) =>
        GetAsync<List<CorporateAccountDto>>($"api/corporate-accounts?includeInactive={(includeInactive ? "true" : "false")}", ct);

    public Task<CorporateAccountDto?> GetCorporateAccountAsync(int id, CancellationToken ct = default) =>
        GetAsync<CorporateAccountDto>($"api/corporate-accounts/{id}", ct);

    public Task<CorporateAccountDto?> CreateCorporateAccountAsync(SaveCorporateAccountRequest request, CancellationToken ct = default) =>
        PostAsync<CorporateAccountDto>("api/corporate-accounts", request, ct);

    public Task<CorporateAccountDto?> UpdateCorporateAccountAsync(int id, SaveCorporateAccountRequest request, CancellationToken ct = default) =>
        PutAsync<CorporateAccountDto>($"api/corporate-accounts/{id}", request, ct);

    public Task<CorporateStatementDto?> GetCorporateStatementAsync(int id, CancellationToken ct = default) =>
        GetAsync<CorporateStatementDto>($"api/corporate-accounts/{id}/statement", ct);

    public Task<ClientDto?> SetClientCorporateAccountAsync(int clientId, int? accountId, CancellationToken ct = default) =>
        PutAsync<ClientDto>($"api/corporate-accounts/clients/{clientId}", new SetClientCorporateAccountRequest(accountId), ct);

    public Task<CorporateInvoiceDto?> CreateCorporateInvoiceAsync(int accountId, CreateCorporateInvoiceRequest request, CancellationToken ct = default) =>
        PostAsync<CorporateInvoiceDto>($"api/corporate-accounts/{accountId}/invoices", request, ct);

    public Task<CorporateInvoiceDto?> GetCorporateInvoiceAsync(int id, CancellationToken ct = default) =>
        GetAsync<CorporateInvoiceDto>($"api/corporate-invoices/{id}", ct);

    public Task<byte[]> GetCorporateInvoicePdfAsync(int id, CancellationToken ct = default) =>
        GetBytesAsync($"api/corporate-invoices/{id}/pdf", ct);

    public Task<CorporateInvoiceDto?> PayCorporateInvoiceAsync(int id, PayCorporateInvoiceRequest request, CancellationToken ct = default) =>
        PostAsync<CorporateInvoiceDto>($"api/corporate-invoices/{id}/payments", request, ct);

    public Task<CorporateInvoiceDto?> CancelCorporateInvoiceAsync(int id, CancellationToken ct = default) =>
        PostAsync<CorporateInvoiceDto>($"api/corporate-invoices/{id}/cancel", null, ct);
}

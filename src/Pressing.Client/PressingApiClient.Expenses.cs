using System.Globalization;
using Pressing.Core.Dtos;

namespace Pressing.Client;

public sealed partial class PressingApiClient
{
    private static string Day(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public Task<List<string>?> GetExpenseCategoriesAsync(CancellationToken ct = default) =>
        GetAsync<List<string>>("api/expenses/categories", ct);

    public Task<List<ExpenseDto>?> GetExpensesAsync(DateTime from, DateTime to, CancellationToken ct = default) =>
        GetAsync<List<ExpenseDto>>($"api/expenses?from={Day(from)}&to={Day(to)}", ct);

    public Task<ExpenseDto?> CreateExpenseAsync(CreateExpenseRequest request, CancellationToken ct = default) =>
        PostAsync<ExpenseDto>("api/expenses", request, ct);

    public Task DeleteExpenseAsync(int id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"api/expenses/{id}", null, false, ct);

    public Task<ExpenseSummaryDto?> GetExpenseSummaryAsync(DateTime from, DateTime to, CancellationToken ct = default) =>
        GetAsync<ExpenseSummaryDto>($"api/expenses/summary?from={Day(from)}&to={Day(to)}", ct);
}

public sealed partial class PressingApiClient
{
    /// <summary>Import de clients depuis un CSV : <paramref name="dryRun"/> = simulation (rien n'est écrit).</summary>
    public Task<Pressing.Core.Services.ClientImportResultDto?> ImportClientsAsync(string csv, bool dryRun, CancellationToken ct = default) =>
        PostAsync<Pressing.Core.Services.ClientImportResultDto>("api/clients/import", new Pressing.Core.Services.ImportClientsRequest(csv, dryRun), ct);
}

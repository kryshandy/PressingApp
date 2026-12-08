using Pressing.Core.Dtos;

namespace Pressing.Client;

/// <summary>Productivité et objectifs par employé.</summary>
public sealed partial class PressingApiClient
{
    public Task<ProductivityReportDto?> GetProductivityAsync(string? month = null, CancellationToken ct = default) =>
        GetAsync<ProductivityReportDto>("api/productivity" + (month is null ? string.Empty : $"?month={Uri.EscapeDataString(month)}"), ct);

    public Task<StaffProductivityDto?> GetMyProductivityAsync(string? month = null, CancellationToken ct = default) =>
        GetAsync<StaffProductivityDto>("api/productivity/me" + (month is null ? string.Empty : $"?month={Uri.EscapeDataString(month)}"), ct);

    public Task<StaffProductivityDto?> SetStaffObjectivesAsync(int staffId, StaffObjectivesRequest request, CancellationToken ct = default) =>
        PutAsync<StaffProductivityDto>($"api/productivity/staff/{staffId}/objectives", request, ct);
}

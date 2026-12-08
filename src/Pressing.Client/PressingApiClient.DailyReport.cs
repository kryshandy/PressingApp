using Pressing.Core.Dtos;

namespace Pressing.Client;

/// <summary>Rapport de fin de journée du gérant.</summary>
public sealed partial class PressingApiClient
{
    public Task<DailyReportDto?> GetDailyReportAsync(DateTime? date = null, CancellationToken ct = default) =>
        GetAsync<DailyReportDto>("api/reports/daily" + (date is DateTime d ? $"?date={Day(d)}" : string.Empty), ct);

    public Task<SendDailyReportResponse?> SendDailyReportAsync(SendDailyReportRequest request, CancellationToken ct = default) =>
        PostAsync<SendDailyReportResponse>("api/reports/daily/send", request, ct);
}

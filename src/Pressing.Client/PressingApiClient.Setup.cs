using Pressing.Core.Dtos;

namespace Pressing.Client;

/// <summary>Assistant de première installation.</summary>
public sealed partial class PressingApiClient
{
    public Task<SetupStatusDto?> GetSetupStatusAsync(CancellationToken ct = default) =>
        GetAsync<SetupStatusDto>("api/setup/status", ct);

    public Task<CompleteSetupResponse?> CompleteSetupAsync(CompleteSetupRequest request, CancellationToken ct = default) =>
        PostAsync<CompleteSetupResponse>("api/setup/complete", request, ct);

    public Task<SetupStatusDto?> SkipSetupAsync(CancellationToken ct = default) =>
        PostAsync<SetupStatusDto>("api/setup/skip", null, ct);
}

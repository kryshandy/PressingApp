namespace Pressing.Client;

public sealed record IntegrationValueInfo(
    string Key, string Group, string Label, string Help, bool Secret, List<string>? Options, bool Multiple, string? Value, bool IsSet);

public sealed record IntegrationsInfo(string EnvFile, bool RestartRequired, List<IntegrationValueInfo> Settings);

public sealed record WhatsAppTestResult(bool Success, bool Simulated, string Provider, string? Error);

public sealed partial class PressingApiClient
{
    public Task<IntegrationsInfo?> GetIntegrationsAsync(CancellationToken ct = default) =>
        GetAsync<IntegrationsInfo>("api/admin/integrations", ct);

    /// <summary>Secret laissé vide = inchangé ; <paramref name="clear"/> efface explicitement des secrets.</summary>
    public Task<IntegrationsInfo?> UpdateIntegrationsAsync(Dictionary<string, string> values, IEnumerable<string>? clear = null, CancellationToken ct = default) =>
        PutAsync<IntegrationsInfo>("api/admin/integrations", new { values, clear = clear?.ToList() ?? [] }, ct);

    public Task<WhatsAppTestResult?> TestWhatsAppAsync(string to, CancellationToken ct = default) =>
        PostAsync<WhatsAppTestResult>("api/admin/integrations/test-whatsapp", new { to }, ct);

    /// <summary>Même réponse que le test WhatsApp (succès, simulé, fournisseur, erreur).</summary>
    public Task<WhatsAppTestResult?> TestSmsAsync(string to, CancellationToken ct = default) =>
        PostAsync<WhatsAppTestResult>("api/admin/integrations/test-sms", new { to }, ct);
}

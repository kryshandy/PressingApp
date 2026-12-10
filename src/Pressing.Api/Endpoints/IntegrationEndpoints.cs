using Pressing.Core;
using Pressing.Core.Configuration;
using Pressing.Core.Messaging;
using Pressing.Core.Security;
using Pressing.Core.Services;

namespace Pressing.Api.Endpoints;

public sealed record IntegrationValueDto(
    string Key, string Group, string Label, string Help, bool Secret, IReadOnlyList<string>? Options, bool Multiple,
    string? Value, bool IsSet);

public sealed record IntegrationsDto(string EnvFile, bool RestartRequired, IReadOnlyList<IntegrationValueDto> Settings);

/// <param name="Values">Clé → nouvelle valeur. Pour un secret, une valeur vide signifie « inchangé ».</param>
/// <param name="Clear">Secrets à effacer explicitement.</param>
public sealed record UpdateIntegrationsRequest(Dictionary<string, string> Values, IReadOnlyList<string>? Clear);

public sealed record TestWhatsAppRequest(string To);

public sealed record TestSmsRequest(string To);

/// <summary>
/// Intégrations (administrateur) : agrégateurs de paiement, e-mails, WhatsApp, tunnel. Les valeurs sont écrites dans le
/// .env du serveur et prennent effet au redémarrage de l'API. Les secrets ne sont jamais renvoyés.
/// </summary>
public static class IntegrationEndpoints
{
    private static DateTime? _lastWrite;

    public static IEndpointRouteBuilder MapIntegrationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/integrations").WithTags("Intégrations").RequireAuthorization("AdminOnly");

        group.MapGet("/", () => Results.Ok(Describe()));

        group.MapPut("/", async (UpdateIntegrationsRequest request, AuditService audit, CurrentUser user, CancellationToken ct) =>
        {
            var changes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string key, string raw) in request.Values ?? [])
            {
                IntegrationSetting setting = IntegrationCatalog.Find(key)
                                             ?? throw new ArgumentException($"Réglage inconnu : {key}.");
                string value = (raw ?? string.Empty).Trim();
                if (setting.Secret && value.Length == 0) continue; // secret laissé vide : inchangé
                if (setting.Multiple) value = string.Join(',', value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToLowerInvariant();
                if (IntegrationCatalog.Validate(setting, value) is { } error) throw new ArgumentException(error);
                changes[key] = value;
            }

            foreach (string key in request.Clear ?? [])
            {
                IntegrationSetting setting = IntegrationCatalog.Find(key) ?? throw new ArgumentException($"Réglage inconnu : {key}.");
                if (!setting.Secret) throw new ArgumentException($"{setting.Label} n'est pas un secret : videz simplement le champ.");
                changes[key] = string.Empty;
            }

            if (changes.Count > 0)
            {
                string envPath = EnvFile.ResolveWritablePath();
                try
                {
                    EnvFileWriter.Update(envPath, changes);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    // Installation dans Program Files sans droit d'écriture : message clair au lieu d'une erreur 500.
                    return Results.Problem(
                        title: "Réglages non enregistrés",
                        detail: $"Le fichier de configuration n'est pas modifiable ({envPath}). Réinstallez la version à jour ou, " +
                                "dans un PowerShell administrateur : icacls \"" + envPath + "\" /grant *S-1-5-32-545:M",
                        statusCode: StatusCodes.Status409Conflict);
                }
                _lastWrite = DateTime.Now;
                // Journal : les noms des réglages, jamais leurs valeurs.
                await audit.LogAsync(user, "integrations-update", "Settings", null,
                    "Intégrations modifiées : " + string.Join(", ", changes.Keys.OrderBy(k => k)), ct: ct);
            }

            return Results.Ok(Describe());
        });

        // Message de test avec la configuration EN COURS (avant redémarrage, l'ancienne s'applique).
        group.MapPost("/test-whatsapp", async (TestWhatsAppRequest request, IWhatsAppTransport whatsApp, SettingsService settings, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.To)) throw new ArgumentException("Indiquez le numéro qui doit recevoir le test.");
            string shop = await settings.GetAsync(SettingsKeys.ShopName, "Pressing", ct);
            WhatsAppSendResult result = await whatsApp.SendAsync(
                new WhatsAppMessage(request.To.Trim(), $"Message de test de {shop} : l'envoi WhatsApp fonctionne."), ct);
            return Results.Ok(new { result.Success, result.Simulated, Provider = whatsApp.Provider, result.Error });
        });

        group.MapPost("/test-sms", async (TestSmsRequest request, ISmsTransport sms, SettingsService settings, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.To)) throw new ArgumentException("Indiquez le numéro qui doit recevoir le test.");
            if (!sms.Enabled) throw new InvalidOperationException("L'envoi de SMS n'est pas configuré (SMS_PROVIDER = none ou passerelle sans adresse).");
            string shop = await settings.GetAsync(SettingsKeys.ShopName, "Pressing", ct);
            SmsSendResult result = await sms.SendAsync(request.To.Trim(), $"Message de test de {shop} : l'envoi de SMS fonctionne.", ct);
            return Results.Ok(new { result.Success, result.Simulated, Provider = sms.Provider, result.Error });
        });

        return app;
    }

    private static IntegrationsDto Describe()
    {
        string path = EnvFile.ResolveWritablePath();
        Dictionary<string, string> file = EnvFileWriter.Read(path);
        var settings = IntegrationCatalog.All.Select(s =>
        {
            string? value = file.TryGetValue(s.Key, out string? v) ? v : Environment.GetEnvironmentVariable(s.Key);
            bool isSet = !string.IsNullOrEmpty(value);
            return new IntegrationValueDto(s.Key, s.Group, s.Label, s.Help, s.Secret, s.Options, s.Multiple,
                s.Secret ? null : value ?? string.Empty, isSet);
        }).ToList();
        return new IntegrationsDto(path, _lastWrite is not null, settings);
    }
}

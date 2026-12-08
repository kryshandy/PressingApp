using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Pressing.Core.Messaging;

/// <summary>Configuration SMS (variables SMS_* du .env).</summary>
public sealed class SmsOptions
{
    /// <summary>none (aucun SMS), simulated (démonstration) ou http (passerelle d'un agrégateur).</summary>
    public string Provider { get; set; } = "none";

    /// <summary>Adresse de la passerelle HTTP : POST JSON { to, from, text } (format des agrégateurs africains usuels).</summary>
    public string ApiUrl { get; set; } = string.Empty;

    /// <summary>Clé d'API envoyée en « Authorization: Bearer ».</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Nom d'expéditeur (11 caractères au plus, selon l'opérateur).</summary>
    public string Sender { get; set; } = "PRESSING";

    /// <summary>Indicatif ajouté aux numéros locaux (237 Cameroun, 225 Côte d'Ivoire).</summary>
    public string DefaultCountryCode { get; set; } = "237";

    public bool Enabled => !Provider.Equals("none", StringComparison.OrdinalIgnoreCase) && Provider.Length > 0;
}

public record SmsSendResult(bool Success, bool Simulated, string? ProviderMessageId, string? Error);

/// <summary>Envoi de SMS : canal de secours quand WhatsApp est absent ou échoue.</summary>
public interface ISmsTransport
{
    string Provider { get; }

    bool Enabled { get; }

    Task<SmsSendResult> SendAsync(string to, string text, CancellationToken ct = default);

    /// <summary>Numéro international sans « + » (ex. 237699112233) ; null si le numéro est inexploitable.</summary>
    static string? ToInternational(string? phone, string defaultCountryCode)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        string digits = new(phone.Where(char.IsDigit).ToArray());
        if (phone.TrimStart().StartsWith("00", StringComparison.Ordinal) || digits.StartsWith("00", StringComparison.Ordinal)) digits = digits.TrimStart('0');
        else if (!phone.TrimStart().StartsWith('+') && digits.Length is >= 8 and <= 10 && !string.IsNullOrEmpty(defaultCountryCode))
            digits = defaultCountryCode + digits;   // le 0 initial fait partie des numéros ivoiriens à 10 chiffres
        return digits.Length is >= 10 and <= 15 ? digits : null;
    }

    /// <summary>Un SMS reste court : 3 segments (459 caractères) au plus, coupé proprement.</summary>
    static string Fit(string text) => text.Length <= 459 ? text : text[..456] + "...";
}

/// <summary>Aucun SMS (configuration par défaut).</summary>
public sealed class DisabledSmsTransport : ISmsTransport
{
    public string Provider => "none";

    public bool Enabled => false;

    public Task<SmsSendResult> SendAsync(string to, string text, CancellationToken ct = default) =>
        Task.FromResult(new SmsSendResult(false, false, null, "L'envoi de SMS n'est pas configuré (SMS_PROVIDER)."));
}

/// <summary>SMS simulés : rien n'est envoyé, utile en démonstration et dans les tests.</summary>
public sealed class SimulatedSmsTransport(SmsOptions options) : ISmsTransport
{
    public string Provider => "simulated";

    public bool Enabled => true;

    public Task<SmsSendResult> SendAsync(string to, string text, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (ISmsTransport.ToInternational(to, options.DefaultCountryCode) is null)
            return Task.FromResult(new SmsSendResult(false, true, null, "Numéro de téléphone invalide."));
        if (string.IsNullOrWhiteSpace(text))
            return Task.FromResult(new SmsSendResult(false, true, null, "Message vide."));
        return Task.FromResult(new SmsSendResult(true, true, "simulated", null));
    }
}

/// <summary>
/// Passerelle HTTP générique : POST JSON <c>{ "to": "2376…", "from": "PRESSING", "text": "…" }</c> avec la clé en
/// Bearer. Une réponse 2xx vaut envoi accepté ; l'identifiant éventuel (<c>id</c> ou <c>messageId</c>) est conservé.
/// </summary>
public sealed class HttpSmsTransport(HttpClient http, SmsOptions options) : ISmsTransport
{
    public string Provider => "http";

    public bool Enabled => !string.IsNullOrWhiteSpace(options.ApiUrl);

    public async Task<SmsSendResult> SendAsync(string to, string text, CancellationToken ct = default)
    {
        if (!Enabled) return new SmsSendResult(false, false, null, "Adresse de la passerelle SMS manquante (SMS_API_URL).");
        string? number = ISmsTransport.ToInternational(to, options.DefaultCountryCode);
        if (number is null) return new SmsSendResult(false, false, null, "Numéro de téléphone invalide.");
        if (string.IsNullOrWhiteSpace(text)) return new SmsSendResult(false, false, null, "Message vide.");

        using var request = new HttpRequestMessage(HttpMethod.Post, options.ApiUrl)
        {
            Content = JsonContent.Create(new { to = number, from = options.Sender, text = ISmsTransport.Fit(text) })
        };
        if (!string.IsNullOrWhiteSpace(options.ApiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);

        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, ct);
            string body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                return new SmsSendResult(false, false, null, $"Passerelle SMS : HTTP {(int)response.StatusCode} {Short(body)}".Trim());
            return new SmsSendResult(true, false, ExtractId(body), null);
        }
        catch (HttpRequestException ex)
        {
            return new SmsSendResult(false, false, null, "Passerelle SMS injoignable : " + ex.Message);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new SmsSendResult(false, false, null, "Passerelle SMS : délai dépassé.");
        }
    }

    private static string Short(string body) => body.Length <= 160 ? body : body[..160];

    private static string? ExtractId(string body)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            foreach (string name in new[] { "id", "messageId", "message_id" })
            {
                if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object &&
                    doc.RootElement.TryGetProperty(name, out var value))
                    return value.ToString();
            }
        }
        catch (System.Text.Json.JsonException)
        {
        }

        return null;
    }
}

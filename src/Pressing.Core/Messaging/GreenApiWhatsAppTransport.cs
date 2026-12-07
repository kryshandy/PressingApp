using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Pressing.Core.Messaging;

/// <summary>
/// Envoi WhatsApp par GREEN-API (https://green-api.com) : un compte WhatsApp ordinaire relié à une « instance »
/// (comme WhatsApp Web), sans validation Meta ni modèles approuvés. Pratique pour une démonstration ou un petit
/// volume ; le plan gratuit « Developer » ne permet d'échanger qu'avec 3 contacts différents par mois (erreur 466
/// au-delà). Route : POST {apiUrl}/waInstance{idInstance}/sendMessage/{apiTokenInstance} avec { chatId, message }.
/// Le jeton fait partie de l'URL : il n'apparaît jamais dans les erreurs ni les journaux.
/// </summary>
public sealed class GreenApiWhatsAppTransport : IWhatsAppTransport
{
    /// <summary>Longueur maximale d'un message texte GREEN-API.</summary>
    public const int MaxMessageLength = 20000;

    private readonly HttpClient _http;
    private readonly WhatsAppOptions _options;

    public GreenApiWhatsAppTransport(HttpClient http, WhatsAppOptions options)
    {
        _http = http;
        _options = options;
    }

    public string Provider => "greenapi";

    public async Task<WhatsAppSendResult> SendAsync(WhatsAppMessage message, CancellationToken ct = default)
    {
        if (!_options.IsGreenApiConfigured)
            return new(false, false, null, "Configuration GREEN-API incomplète (GREENAPI_API_URL, GREENAPI_ID_INSTANCE, GREENAPI_API_TOKEN).");

        string? chatId = ToChatId(message.To, _options.DefaultCountryCode);
        if (chatId is null)
            return new(false, false, null, "Numéro WhatsApp invalide : indiquez l'indicatif du pays (ex. +237 6XX XX XX XX).");

        if (string.IsNullOrWhiteSpace(message.Body))
            return new(false, false, null, "Message vide.");

        string body = message.Body.Length <= MaxMessageLength ? message.Body : message.Body[..MaxMessageLength];
        string url = $"{_options.GreenApiUrl.TrimEnd('/')}/waInstance{_options.GreenApiIdInstance.Trim()}/sendMessage/{_options.GreenApiToken.Trim()}";

        try
        {
            using HttpResponseMessage response = await _http.PostAsJsonAsync(url, new { chatId, message = body }, ct).ConfigureAwait(false);
            string content = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                return new(false, false, null, Describe(response.StatusCode, content));

            using JsonDocument json = JsonDocument.Parse(content);
            string? id = json.RootElement.TryGetProperty("idMessage", out JsonElement idElement) ? idElement.GetString() : null;
            return id is null
                ? new(false, false, null, "Réponse GREEN-API inattendue (aucun identifiant de message).")
                : new(true, false, id, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Jamais ex.Message : il peut contenir l'URL, donc le jeton.
            return new(false, false, null, "GREEN-API injoignable ou réponse illisible (" + ex.GetType().Name + ").");
        }
    }

    /// <summary>
    /// « +237 678 23 96 36 », « 00237678239636 » ou « 678239636 » → « 237678239636@c.us ». Un numéro de 10 chiffres
    /// au plus est considéré comme national et reçoit l'indicatif par défaut (WHATSAPP_DEFAULT_COUNTRY_CODE).
    /// </summary>
    public static string? ToChatId(string? phone, string defaultCountryCode)
    {
        string digits = new((phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.StartsWith("00", StringComparison.Ordinal)) digits = digits[2..];
        if (digits.Length is >= 8 and <= 10 && !string.IsNullOrWhiteSpace(defaultCountryCode))
            digits = new string(defaultCountryCode.Where(char.IsDigit).ToArray()) + digits;
        return digits.Length is >= 11 and <= 15 ? digits + "@c.us" : null;
    }

    private static string Describe(HttpStatusCode status, string content) => (int)status switch
    {
        466 => "Limite GREEN-API atteinte : le plan Developer ne permet d'écrire qu'à 3 contacts par mois (passer au plan Business pour plus).",
        401 or 403 => "Identifiants GREEN-API refusés : vérifiez GREENAPI_ID_INSTANCE et GREENAPI_API_TOKEN.",
        429 => "Trop d'envois vers GREEN-API : réessayez dans un instant.",
        400 when content.Contains("not authorized", StringComparison.OrdinalIgnoreCase)
                 || content.Contains("starting", StringComparison.OrdinalIgnoreCase)
            => "L'instance GREEN-API n'est pas connectée : rescannez le QR code depuis la console GREEN-API.",
        _ => $"GREEN-API a refusé l'envoi (HTTP {(int)status})."
    };
}

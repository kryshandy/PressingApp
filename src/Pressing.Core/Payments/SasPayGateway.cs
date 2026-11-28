using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Pressing.Core.Options;

namespace Pressing.Core.Payments;

/// <summary>
/// Passerelle SasPay (https://docs.saspay.me) : session de checkout hébergé. L'URL de base vient de SASPAY_ENVIRONMENT
/// (sandbox-api.saspay.me ou api.saspay.me), jamais du préfixe de la clé. Les réponses sont lues avec ou sans
/// l'enveloppe <c>{"success", "data"}</c>. Le statut « payé » n'est retenu qu'après <c>GET /payments/{id}/verify/</c>
/// (règle d'intégration officielle). La clé n'est jamais journalisée ni renvoyée dans un message d'erreur.
/// </summary>
public sealed class SasPayGateway : IPaymentGateway
{
    private readonly HttpClient _http;
    private readonly OnlinePaymentOptions _options;
    private readonly ILogger<SasPayGateway> _logger;

    public SasPayGateway(HttpClient http, OnlinePaymentOptions options, ILogger<SasPayGateway> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public string Provider => PaymentProviders.SasPay;

    private SasPayOptions Settings => _options.SasPay;

    private string Url(string path) => Settings.BaseUrl.TrimEnd('/') + "/" + path.TrimStart('/');

    public async Task<GatewayInitiateResult> InitiateAsync(GatewayInitiateRequest request, CancellationToken ct = default)
    {
        if (!Settings.HasKey)
            return GatewayInitiateResult.Fail("Le paiement SasPay n'est pas configuré sur ce serveur.");

        string email = !string.IsNullOrWhiteSpace(request.CustomerEmail) ? request.CustomerEmail! : Settings.FallbackEmail;
        if (string.IsNullOrWhiteSpace(email))
            return GatewayInitiateResult.Fail("SasPay exige une adresse e-mail : ajoutez-en une à la fiche du client.");

        var body = new Dictionary<string, object?>
        {
            ["amount"] = request.Amount.ToString("0.00", CultureInfo.InvariantCulture),
            ["currency"] = string.IsNullOrWhiteSpace(Settings.Currency) ? request.Currency : Settings.Currency,
            ["description"] = $"Solde {request.InvoiceId}",
            ["country"] = Settings.Country,
            ["customer_email"] = email,
            ["customer_name"] = request.CustomerName,
            ["return_url"] = request.ReturnUrl,
            ["metadata"] = new Dictionary<string, string> { ["invoice_id"] = request.InvoiceId }
        };
        if (!string.IsNullOrWhiteSpace(request.CustomerPhone)) body["customer_phone"] = request.CustomerPhone!.Replace(" ", string.Empty);

        try
        {
            // La documentation précise que « Idempotency-Key » n'est pas pris en charge sur cette route : on ne l'envoie pas.
            // Le doublon est évité côté application (réutilisation du paiement récent en attente).
            using var message = new HttpRequestMessage(HttpMethod.Post, Url("checkout-sessions/"))
            {
                Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
            };
            Authorize(message);
            using HttpResponseMessage response = await _http.SendAsync(message, ct);
            string text = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("SasPay a refusé la création du paiement {Invoice} : HTTP {Status}",
                    request.InvoiceId, (int)response.StatusCode);
                return GatewayInitiateResult.Fail(DescribeError(response.StatusCode, text));
            }

            using JsonDocument doc = JsonDocument.Parse(text);
            JsonElement data = Unwrap(doc.RootElement);
            string? id = Str(data, "id");
            string? url = Str(data, "checkout_url");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(url) ||
                !Uri.TryCreate(url, UriKind.Absolute, out Uri? target) || target.Scheme != Uri.UriSchemeHttps)
                return GatewayInitiateResult.Fail("SasPay a répondu sans lien de paiement. Réessayez dans un instant.");

            return new GatewayInitiateResult(true, id, "pending", url, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (ct.IsCancellationRequested) throw;
            _logger.LogWarning("SasPay injoignable à la création du paiement {Invoice} : {Type}", request.InvoiceId, ex.GetType().Name);
            return GatewayInitiateResult.Fail("Le service de paiement SasPay ne répond pas. Réessayez dans quelques instants.");
        }
    }

    public async Task<GatewayStatusResult> GetStatusAsync(string transactionUuid, CancellationToken ct = default)
    {
        if (!Settings.HasKey)
            return GatewayStatusResult.Unreachable("Le paiement SasPay n'est pas configuré sur ce serveur.");
        if (!Guid.TryParse(transactionUuid, out Guid sessionId))
            return new GatewayStatusResult(true, false, "pending", null, null, null, null, "Identifiant de session SasPay invalide.");

        try
        {
            (HttpStatusCode code, string text) = await GetAsync($"checkout-sessions/{sessionId}/status/", ct);
            if (code == HttpStatusCode.NotFound)
                return new GatewayStatusResult(true, false, "pending", null, null, null, null, "Session inconnue de SasPay.");
            if ((int)code is < 200 or > 299)
            {
                _logger.LogWarning("SasPay : relecture du statut refusée, HTTP {Status}", (int)code);
                return GatewayStatusResult.Unreachable(DescribeError(code, text));
            }

            using JsonDocument doc = JsonDocument.Parse(text);
            JsonElement data = Unwrap(doc.RootElement);
            string session = (Str(data, "status") ?? "PENDING").ToUpperInvariant();
            string tx = (Str(data, "transaction_status") ?? string.Empty).ToUpperInvariant();
            string? transactionId = Str(data, "transaction_id");

            if (session == "PAID" || tx == "SUCCESS")
                return await VerifyPaidAsync(transactionId, ct);

            return tx switch
            {
                "FAILED" => new GatewayStatusResult(true, true, "failed", null, null, null, "Le paiement a été refusé par l'opérateur.", null),
                "CANCELLED" => new GatewayStatusResult(true, true, "cancelled", null, null, null, "Le paiement a été annulé.", null),
                _ => session switch
                {
                    "EXPIRED" => new GatewayStatusResult(true, true, "expired", null, null, null, "La session de paiement a expiré.", null),
                    "CANCELLED" => new GatewayStatusResult(true, true, "cancelled", null, null, null, "La session de paiement a été annulée.", null),
                    _ => new GatewayStatusResult(true, true, "pending", null, null, null, null, null)
                }
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (ct.IsCancellationRequested) throw;
            _logger.LogWarning("SasPay injoignable pour relire un statut : {Type}", ex.GetType().Name);
            return GatewayStatusResult.Unreachable("Le service de paiement SasPay ne répond pas.");
        }
    }

    /// <summary>Confirme « SUCCESS » auprès de SasPay et lit le montant demandé (<c>requested_amount</c>).</summary>
    private async Task<GatewayStatusResult> VerifyPaidAsync(string? transactionId, CancellationToken ct)
    {
        if (!Guid.TryParse(transactionId, out Guid id))
            return GatewayStatusResult.Unreachable("SasPay n'a pas encore fourni la transaction du paiement.");

        (HttpStatusCode code, string text) = await GetAsync($"payments/{id}/verify/", ct);
        if ((int)code is < 200 or > 299)
        {
            _logger.LogWarning("SasPay : vérification du paiement refusée, HTTP {Status}", (int)code);
            return GatewayStatusResult.Unreachable(DescribeError(code, text));
        }

        using JsonDocument doc = JsonDocument.Parse(text);
        JsonElement data = Unwrap(doc.RootElement);
        string status = (Str(data, "status") ?? string.Empty).ToUpperInvariant();
        decimal? amount = ParseAmount(Str(data, "requested_amount"));
        DateTime? paidAt = DateTimeOffset.TryParse(Str(data, "updated_at"), CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out DateTimeOffset when) ? when.LocalDateTime : null;

        return status switch
        {
            "SUCCESS" => new GatewayStatusResult(true, true, "completed", amount, "saspay", paidAt, null, null),
            "FAILED" => new GatewayStatusResult(true, true, "failed", null, null, null, "Le paiement a été refusé par l'opérateur.", null),
            "CANCELLED" => new GatewayStatusResult(true, true, "cancelled", null, null, null, "Le paiement a été annulé.", null),
            _ => new GatewayStatusResult(true, true, "pending", null, null, null, null, null)
        };
    }

    private async Task<(HttpStatusCode Code, string Text)> GetAsync(string path, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, Url(path));
        Authorize(message);
        using HttpResponseMessage response = await _http.SendAsync(message, ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(ct));
    }

    private void Authorize(HttpRequestMessage message)
    {
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Settings.ApiKey);
        message.Headers.Accept.ParseAdd("application/json");
    }

    /// <summary>Ouvre l'enveloppe <c>{"success": true, "data": {…}}</c> si elle est présente ; sinon la racine.</summary>
    internal static JsonElement Unwrap(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out JsonElement data) &&
        data.ValueKind == JsonValueKind.Object
            ? data
            : root;

    private static string? Str(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out JsonElement value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };
    }

    public static decimal? ParseAmount(string? text) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value) ? value : null;

    private static string DescribeError(HttpStatusCode status, string body)
    {
        string? code = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            code = Str(doc.RootElement, "code");
        }
        catch (JsonException)
        {
        }

        return status switch
        {
            HttpStatusCode.Unauthorized => "SasPay a refusé la clé d'API : vérifiez SASPAY_API_KEY et l'environnement (sandbox ou production).",
            HttpStatusCode.Forbidden when code == "api_key_scope_forbidden" =>
                "La clé SasPay n'est pas autorisée pour les encaissements (portée PAYIN ou BOTH requise).",
            HttpStatusCode.Forbidden => "SasPay a refusé l'opération pour cette clé d'API.",
            HttpStatusCode.TooManyRequests => "SasPay reçoit trop de demandes. Réessayez dans un instant.",
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity =>
                "SasPay a refusé les informations du paiement (montant, devise ou coordonnées du client).",
            >= HttpStatusCode.InternalServerError => "Le service de paiement SasPay est momentanément indisponible.",
            _ => "SasPay n'a pas pu traiter la demande."
        };
    }
}

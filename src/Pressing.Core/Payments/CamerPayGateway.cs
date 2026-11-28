using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Pressing.Core.Options;

namespace Pressing.Core.Payments;

/// <summary>
/// Passerelle CamerPay (https://camerpay.biz/api). Comportements vérifiés en sandbox le 28/11/2026 : la relecture du
/// statut est à plat (« transaction_uuid », « status », « amount » en chaîne) et non imbriquée comme dans la
/// documentation publique ; l'analyse accepte les deux formes. Le jeton n'est jamais journalisé.
/// </summary>
public sealed class CamerPayGateway : IPaymentGateway
{
    private readonly HttpClient _http;
    private readonly OnlinePaymentOptions _options;
    private readonly ILogger<CamerPayGateway> _logger;

    public CamerPayGateway(HttpClient http, OnlinePaymentOptions options, ILogger<CamerPayGateway> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public string Provider => "camerpay";

    private string Url(string path) => _options.ApiBaseUrl + "/" + path.TrimStart('/');

    public async Task<GatewayInitiateResult> InitiateAsync(GatewayInitiateRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiToken))
            return GatewayInitiateResult.Fail("Le paiement en ligne n'est pas configuré sur ce serveur.");

        var body = new Dictionary<string, object?>
        {
            ["amount"] = request.Amount,
            ["currency"] = request.Currency,
            ["customer_name"] = request.CustomerName,
            ["merchant_invoice_id"] = request.InvoiceId,
            ["merchant_callback_url"] = request.CallbackUrl,
            ["merchant_return_url"] = request.ReturnUrl,
            ["source"] = "api",
            ["idempotency_key"] = request.InvoiceId
        };
        if (!string.IsNullOrWhiteSpace(request.Method)) body["payment_method"] = request.Method;
        if (!string.IsNullOrWhiteSpace(request.CustomerPhone)) body["customer_phone"] = request.CustomerPhone;
        if (!string.IsNullOrWhiteSpace(request.CustomerEmail)) body["customer_email"] = request.CustomerEmail;

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, Url("payment/initiate"))
            {
                Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
            };
            Authorize(message);
            using HttpResponseMessage response = await _http.SendAsync(message, ct);
            string text = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("CamerPay a refusé la création du paiement {Invoice} : HTTP {Status}",
                    request.InvoiceId, (int)response.StatusCode);
                return GatewayInitiateResult.Fail(DescribeError(response.StatusCode, text));
            }

            using JsonDocument doc = JsonDocument.Parse(text);
            JsonElement root = doc.RootElement;
            string? uuid = Str(root, "transaction_uuid") ?? Str(Nested(root), "transaction_uuid") ?? Str(Nested(root), "uuid");
            string? payUrl = Str(root, "pay_url") ?? Str(root, "redirect_url") ?? Str(Nested(root), "pay_url");
            if (string.IsNullOrWhiteSpace(uuid) || string.IsNullOrWhiteSpace(payUrl))
                return GatewayInitiateResult.Fail("CamerPay a répondu sans lien de paiement. Réessayez dans un instant.");

            return new GatewayInitiateResult(true, uuid, (Str(root, "status") ?? "pending").ToLowerInvariant(), payUrl, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (ct.IsCancellationRequested) throw;
            _logger.LogWarning("CamerPay injoignable à la création du paiement {Invoice} : {Type}", request.InvoiceId, ex.GetType().Name);
            return GatewayInitiateResult.Fail("Le service de paiement ne répond pas. Réessayez dans quelques instants.");
        }
    }

    public async Task<GatewayStatusResult> GetStatusAsync(string transactionUuid, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiToken))
            return GatewayStatusResult.Unreachable("Le paiement en ligne n'est pas configuré sur ce serveur.");

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Get,
                Url($"payment/{Uri.EscapeDataString(transactionUuid)}/status"));
            Authorize(message);
            using HttpResponseMessage response = await _http.SendAsync(message, ct);
            string text = await response.Content.ReadAsStringAsync(ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return new GatewayStatusResult(true, false, "pending", null, null, null, null, "Transaction inconnue de CamerPay.");

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("CamerPay : relecture du statut refusée, HTTP {Status}", (int)response.StatusCode);
                return GatewayStatusResult.Unreachable(DescribeError(response.StatusCode, text));
            }

            return ParseStatus(text);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            if (ct.IsCancellationRequested) throw;
            _logger.LogWarning("CamerPay injoignable pour relire un statut : {Type}", ex.GetType().Name);
            return GatewayStatusResult.Unreachable("Le service de paiement ne répond pas.");
        }
    }

    private void Authorize(HttpRequestMessage message)
    {
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiToken);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <summary>
    /// Analyse tolérante de la réponse « statut » : forme à plat (réelle) ou objet « transaction » imbriqué (documentation),
    /// montant en chaîne (« 150.00 ») ou en nombre.
    /// </summary>
    public static GatewayStatusResult ParseStatus(string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return GatewayStatusResult.Unreachable("Réponse inattendue de CamerPay.");

            JsonElement source = root.TryGetProperty("status", out JsonElement flat) && flat.ValueKind == JsonValueKind.String
                ? root
                : Nested(root) is { ValueKind: JsonValueKind.Object } nested ? nested : root;

            string? status = Str(source, "status");
            if (string.IsNullOrWhiteSpace(status))
                return GatewayStatusResult.Unreachable("Réponse inattendue de CamerPay.");

            decimal? amount = Amount(source, "amount");
            DateTime? paidAt = null;
            if (Str(source, "paid_at") is { Length: > 0 } rawDate &&
                DateTime.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime parsed))
            {
                paidAt = parsed.ToLocalTime();
            }

            string? reason = Str(source, "failure_reason") ?? Str(source, "failure_message") ?? Str(root, "failure_reason") ?? Str(root, "message");
            return new GatewayStatusResult(true, true, status.Trim().ToLowerInvariant(), amount, Str(source, "payment_method"), paidAt, reason, null);
        }
        catch (JsonException)
        {
            return GatewayStatusResult.Unreachable("Réponse inattendue de CamerPay.");
        }
    }

    /// <summary>Montant « 150.00 », 150 ou « 10000 » → décimal ; <c>null</c> si absent ou illisible.</summary>
    public static decimal? ParseAmount(string? text) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value) ? value : null;

    private static JsonElement Nested(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("transaction", out JsonElement t) && t.ValueKind == JsonValueKind.Object
            ? t
            : default;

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

    private static decimal? Amount(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out JsonElement value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetDecimal(out decimal d) ? d : null,
            JsonValueKind.String => ParseAmount(value.GetString()),
            _ => null
        };
    }

    private static string DescribeError(HttpStatusCode status, string body)
    {
        string? detail = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            JsonElement root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("errors", out JsonElement errors) && errors.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty field in errors.EnumerateObject())
                    {
                        string first = field.Value.ValueKind == JsonValueKind.Array && field.Value.GetArrayLength() > 0
                            ? field.Value[0].ToString()
                            : field.Value.ToString();
                        detail = $"{field.Name} : {first}";
                        break;
                    }
                }

                detail ??= Str(root, "message");
            }
        }
        catch (JsonException)
        {
            // Corps non JSON : on se contente du code HTTP.
        }

        string reason = status switch
        {
            HttpStatusCode.UnprocessableEntity =>
                "CamerPay a refusé la demande (données invalides). Vérifiez que PRESSING_WEB_URL et PRESSING_PUBLIC_API_URL sont des adresses https publiques (tunnel cloudflared ou ngrok en local).",
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                "CamerPay a refusé l'accès : vérifiez CAMERPAY_API_TOKEN.",
            HttpStatusCode.BadRequest => "CamerPay n'a pas pu initier le paiement.",
            _ => "Le service de paiement a rencontré une erreur."
        };
        return string.IsNullOrWhiteSpace(detail) ? reason : $"{reason} Détail : {Truncate(detail, 200)}";
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max] + "…";
}

namespace Pressing.Core.Payments;

public sealed record GatewayInitiateRequest(
    decimal Amount,
    string Currency,
    string InvoiceId,
    string? Method,
    string? CustomerPhone,
    string? CustomerEmail,
    string CustomerName,
    string CallbackUrl,
    string ReturnUrl);

/// <summary>Résultat de la création d'une transaction ; <see cref="Error"/> est un message français affichable.</summary>
public sealed record GatewayInitiateResult(bool Ok, string? TransactionUuid, string Status, string? PayUrl, string? Error)
{
    public static GatewayInitiateResult Fail(string error) => new(false, null, "failed", null, error);
}

/// <summary>Statut relu chez l'agrégateur. <see cref="Reachable"/> = false : réponse inexploitable, on réessaiera.</summary>
public sealed record GatewayStatusResult(
    bool Reachable,
    bool Found,
    string Status,
    decimal? Amount,
    string? Method,
    DateTime? PaidAt,
    string? FailureReason,
    string? Error)
{
    public static GatewayStatusResult Unreachable(string error) => new(false, false, "pending", null, null, null, null, error);
}

public interface IPaymentGateway
{
    string Provider { get; }

    Task<GatewayInitiateResult> InitiateAsync(GatewayInitiateRequest request, CancellationToken ct = default);

    Task<GatewayStatusResult> GetStatusAsync(string transactionUuid, CancellationToken ct = default);
}

namespace Pressing.Core.Dtos;

public record WalletTransactionDto(
    int Id,
    WalletTransactionType Type,
    string TypeLabel,
    decimal Amount,
    decimal BalanceAfter,
    PaymentMethod Method,
    string MethodLabel,
    int? OrderId,
    string? Reference,
    string? Note,
    string? StaffName,
    DateTime CreatedAt);

public record ClientPackageDto(
    int Id,
    string Name,
    int CategoryId,
    string CategoryName,
    ServiceType ServiceType,
    string ServiceLabel,
    int TotalQuantity,
    int RemainingQuantity,
    decimal PricePaid,
    DateTime PurchasedAt,
    DateTime ExpiresAt,
    bool IsActive,
    string StatusLabel,
    DateTime? CancelledAt,
    decimal RefundAmount);

/// <summary>Porte-monnaie et forfaits d'un client.</summary>
public record WalletDto(
    int ClientId,
    string ClientName,
    decimal Balance,
    IReadOnlyList<WalletTransactionDto> Transactions,
    IReadOnlyList<ClientPackageDto> Packages);

/// <summary>Recharge : argent reçu (jamais « porte-monnaie ») ; un bonus offert est réservé aux managers.</summary>
public record WalletTopUpRequest(decimal Amount, PaymentMethod Method, string? Reference, decimal Bonus = 0);

/// <summary>Restitution au client d'une partie de son solde (manager).</summary>
public record WalletWithdrawRequest(decimal Amount, PaymentMethod Method, string? Note);

/// <summary>Correction du solde sans mouvement d'argent (manager), montant signé et motif obligatoire.</summary>
public record WalletAdjustRequest(decimal Amount, string Note);

public record PrepaidPackageDto(
    int Id,
    string Name,
    int CategoryId,
    string CategoryName,
    ServiceType ServiceType,
    string ServiceLabel,
    int Quantity,
    decimal Price,
    int ValidityDays,
    bool IsActive,
    decimal CatalogValue)
{
    /// <summary>Économie du client par rapport au prix catalogue des articles.</summary>
    public decimal Saving => Math.Max(0, CatalogValue - Price);
}

public record SavePrepaidPackageRequest(
    string Name,
    int CategoryId,
    ServiceType ServiceType,
    int Quantity,
    decimal Price,
    int ValidityDays,
    bool IsActive);

public record SellPackageRequest(int PrepaidPackageId, PaymentMethod Method, string? Reference);

/// <summary>Annulation d'un forfait : remboursement (≤ part non consommée) en argent ou sur le porte-monnaie.</summary>
public record CancelClientPackageRequest(decimal RefundAmount, PaymentMethod Method, string? Note);

/// <summary>Articles d'un dépôt couverts par un forfait du client.</summary>
public record PackageUseDto(int ClientPackageId, string Name, int Quantity, decimal Value);

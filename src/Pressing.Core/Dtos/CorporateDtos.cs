namespace Pressing.Core.Dtos;

/// <summary>Compte entreprise avec ses chiffres clés (encours, non facturé, échu).</summary>
public record CorporateAccountDto(
    int Id,
    string Name,
    string? ContactName,
    string? Phone,
    string? Email,
    string? BillingAddress,
    string? TaxId,
    decimal DiscountPercent,
    int PaymentTermsDays,
    decimal CreditLimit,
    bool IsActive,
    string? Notes,
    DateTime CreatedAt,
    int ClientCount,
    decimal Outstanding,
    decimal Unbilled,
    decimal Overdue,
    int OpenInvoices)
{
    /// <summary>Encours encore disponible avant le plafond ; null = sans plafond.</summary>
    public decimal? AvailableCredit => CreditLimit > 0 ? Math.Max(0, CreditLimit - Outstanding) : null;
}

public record SaveCorporateAccountRequest(
    string Name,
    string? ContactName,
    string? Phone,
    string? Email,
    string? BillingAddress,
    string? TaxId,
    decimal DiscountPercent,
    int PaymentTermsDays,
    decimal CreditLimit,
    bool IsActive,
    string? Notes);

/// <summary>Rattache un client à un compte entreprise (null = détacher).</summary>
public record SetClientCorporateAccountRequest(int? CorporateAccountId);

public record CorporateClientDto(int Id, string FullName, string Phone);

/// <summary>Dépôt sur compte, tel qu'il apparaît sur un relevé ou une facture.</summary>
public record CorporateOrderLineDto(
    int OrderId,
    string TicketNumber,
    DateTime CreatedAt,
    string ClientName,
    int ItemCount,
    decimal Total,
    decimal Balance,
    OrderStatus Status,
    string StatusLabel);

public record CorporateInvoiceDto(
    int Id,
    string Number,
    int CorporateAccountId,
    string AccountName,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    DateTime IssuedAt,
    DateTime DueDate,
    decimal Total,
    decimal Balance,
    CorporateInvoiceStatus Status,
    string StatusLabel,
    bool IsOverdue,
    string? Notes,
    string CreatedBy,
    DateTime? PaidAt,
    IReadOnlyList<CorporateOrderLineDto> Orders);

public record CreateCorporateInvoiceRequest(DateTime PeriodStart, DateTime PeriodEnd, string? Notes);

public record PayCorporateInvoiceRequest(decimal Amount, PaymentMethod Method, string? Reference);

/// <summary>Relevé de compte : factures, dépôts non encore facturés et clients rattachés.</summary>
public record CorporateStatementDto(
    CorporateAccountDto Account,
    IReadOnlyList<CorporateInvoiceDto> Invoices,
    IReadOnlyList<CorporateOrderLineDto> UnbilledOrders,
    IReadOnlyList<CorporateClientDto> Clients);

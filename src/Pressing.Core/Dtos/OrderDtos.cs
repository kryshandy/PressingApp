namespace Pressing.Core.Dtos;

public record CreateOrderItemRequest(
    int CategoryId,
    ServiceType ServiceType,
    int Quantity,
    decimal? UnitPrice,
    bool IsExpress,
    DateTime? DueDate,
    string? Description,
    string? Notes,
    decimal? WeightKg = null);

public record CreateOrderRequest(
    int ClientId,
    IReadOnlyList<CreateOrderItemRequest> Items,
    bool IsExpress,
    DateTime? DueDate,
    DeliveryType DeliveryType,
    string? DeliveryAddress,
    decimal DeliveryFee,
    decimal DiscountAmount,
    string? PromotionCode,
    int LoyaltyPointsToRedeem,
    string? Notes,
    decimal DepositAmount,
    PaymentMethod DepositMethod,
    string? DepositReference,
    bool ChargeToAccount = false,
    bool UsePackages = true);

public record OrderQuoteRequest(
    IReadOnlyList<CreateOrderItemRequest> Items,
    bool IsExpress,
    DeliveryType DeliveryType,
    decimal DeliveryFee,
    decimal DiscountAmount,
    string? PromotionCode,
    int LoyaltyPointsToRedeem,
    int? ClientId,
    bool ChargeToAccount = false,
    bool UsePackages = true);

public record OrderQuoteDto(
    decimal Subtotal,
    decimal ExpressTotal,
    decimal DeliveryFee,
    decimal DiscountAmount,
    decimal PromotionDiscount,
    decimal LoyaltyDiscount,
    decimal Total,
    int LoyaltyPointsUsed,
    string? PromotionMessage,
    bool PromotionValid,
    decimal AccountDiscount = 0,
    decimal PackageDiscount = 0,
    IReadOnlyList<PackageUseDto>? PackageUses = null);

public record OrderItemDto(
    int Id,
    int CategoryId,
    string CategoryName,
    string CategoryIcon,
    ServiceType ServiceType,
    string ServiceLabel,
    string? Description,
    int Quantity,
    decimal UnitPrice,
    decimal ExpressSupplement,
    bool IsExpress,
    ItemStatus Status,
    string StatusLabel,
    DateTime? DueDate,
    int PickedUpQuantity,
    int RemainingQuantity,
    decimal LineTotal,
    string? Notes,
    int PhotoCount = 0,
    decimal WeightKg = 0,
    decimal BilledWeightKg = 0)
{
    /// <summary>Article facturé au kilo (prix unitaire = prix au kilo).</summary>
    public bool IsWeighed => BilledWeightKg > 0;

    /// <summary>« 3 » ou « 4,25 kg ».</summary>
    public string QuantityText => Services.LinePricing.QuantityText(Quantity, BilledWeightKg);
}

public record PaymentDto(
    int Id,
    int OrderId,
    string TicketNumber,
    decimal Amount,
    PaymentType Type,
    string TypeLabel,
    PaymentMethod Method,
    string MethodLabel,
    DateTime PaidAt,
    string? Reference,
    string? Note,
    string? StaffName);

public record PickupItemDto(int OrderItemId, string CategoryName, string ServiceLabel, int Quantity);

public record PickupDto(
    int Id,
    DateTime PickedUpAt,
    string? StaffName,
    string? Note,
    IReadOnlyList<PickupItemDto> Items);

public record OrderDto(
    int Id,
    string TicketNumber,
    int ClientId,
    string ClientName,
    string ClientPhone,
    string? ClientEmail,
    string? ClientAddress,
    DateTime CreatedAt,
    DateTime DueDate,
    OrderStatus Status,
    string StatusLabel,
    DeliveryType DeliveryType,
    string DeliveryTypeLabel,
    string? DeliveryAddress,
    decimal DeliveryFee,
    decimal Subtotal,
    decimal ExpressTotal,
    decimal DiscountAmount,
    decimal PromotionDiscount,
    string? PromotionCode,
    int LoyaltyPointsRedeemed,
    decimal LoyaltyDiscount,
    decimal Total,
    decimal PaidAmount,
    decimal Balance,
    bool IsExpress,
    string? Notes,
    string? CreatedByStaffName,
    DateTime? ReadyNotifiedAt,
    DateTime? CompletedAt,
    DateTime? CancelledAt,
    string? CancelReason,
    DateTime UpdatedAt,
    IReadOnlyList<OrderItemDto> Items,
    IReadOnlyList<PaymentDto> Payments,
    IReadOnlyList<PickupDto> Pickups,
    int? CorporateAccountId = null,
    decimal AccountDiscount = 0,
    int? CorporateInvoiceId = null,
    decimal PackageDiscount = 0);

public record OrderSummaryDto(
    int Id,
    string TicketNumber,
    int ClientId,
    string ClientName,
    string ClientPhone,
    string? ClientEmail,
    DateTime CreatedAt,
    DateTime DueDate,
    OrderStatus Status,
    string StatusLabel,
    decimal Total,
    decimal PaidAmount,
    decimal Balance,
    bool IsExpress,
    int ItemCount,
    int ReadyCount,
    int PickedUpCount,
    int RemainingItems,
    DeliveryType DeliveryType,
    string DeliveryTypeLabel);

public record AddPaymentRequest(
    decimal Amount,
    PaymentMethod Method,
    string? Reference,
    string? Note,
    DateTime? PaidAt);

public record RefundRequest(
    decimal Amount,
    PaymentMethod Method,
    string? Note);

public record PickupItemRequest(int OrderItemId, int Quantity);

public record PickupRequest(
    IReadOnlyList<PickupItemRequest> Items,
    decimal PaymentAmount,
    PaymentMethod PaymentMethod,
    string? Reference,
    string? Note);

public record UpdateItemStatusRequest(ItemStatus Status);

public record CancelOrderRequest(string Reason);

public record TrackingItemDto(string CategoryName, string ServiceLabel, int Quantity, string StatusLabel);

public record TrackingDto(
    string TicketNumber,
    string Status,
    string StatusLabel,
    DateTime CreatedAt,
    DateTime DueDate,
    bool IsExpress,
    string ShopName,
    string ShopPhone,
    string? ShopAddress,
    IReadOnlyList<TrackingItemDto> Items);

public record UnclaimedItemDto(
    int OrderId,
    string TicketNumber,
    string ClientName,
    string ClientPhone,
    int OrderItemId,
    string CategoryName,
    string? Description,
    ServiceType ServiceType,
    ItemStatus Status,
    DateTime DueDate,
    int DaysOverdue,
    int Quantity,
    int PickedUpQuantity,
    int RemainingQuantity,
    DateTime? NoticeSentAt = null,
    DateTime? DisposableFrom = null,
    bool CanDispose = false,
    string? DisposalBlocker = null);

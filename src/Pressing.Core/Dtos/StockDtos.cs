namespace Pressing.Core.Dtos;

/// <summary>Catégories de consommables (liste fermée pour des rapports comparables).</summary>
public static class StockCategories
{
    public static readonly IReadOnlyList<string> All =
        ["Détergents et lessives", "Détachants", "Cintres", "Housses et sacs", "Étiquettes et tickets", "Emballages", "Autre"];
}

public record StockItemDto(
    int Id,
    string Name,
    string Category,
    string Unit,
    decimal Quantity,
    decimal AlertThreshold,
    decimal UnitCost,
    bool IsActive,
    DateTime UpdatedAt,
    decimal UsedLast30Days)
{
    /// <summary>Stock au seuil d'alerte ou en dessous : à racheter.</summary>
    public bool IsLow => IsActive && AlertThreshold > 0 && Quantity <= AlertThreshold;

    /// <summary>Valeur du stock au dernier coût d'achat.</summary>
    public decimal Value => Math.Max(0, Quantity) * UnitCost;

    /// <summary>Jours de stock restants au rythme des 30 derniers jours ; null = pas de consommation.</summary>
    public int? DaysLeft => UsedLast30Days > 0 ? (int)Math.Floor(Math.Max(0, Quantity) / (UsedLast30Days / 30m)) : null;
}

public record SaveStockItemRequest(string Name, string Category, string Unit, decimal AlertThreshold, bool IsActive);

/// <summary>
/// Mouvement : <c>Purchase</c> (quantité &gt; 0, coût unitaire), <c>Usage</c> et <c>Loss</c> (quantité &gt; 0, sortie),
/// <c>Adjustment</c> (quantité = stock compté à l'inventaire).
/// </summary>
public record StockMovementRequest(
    StockMovementType Type,
    decimal Quantity,
    decimal UnitCost,
    string? Note,
    bool CreateExpense = false,
    PaymentMethod ExpenseMethod = PaymentMethod.Cash,
    bool ExpenseFromTill = false,
    string? Supplier = null);

public record StockMovementDto(
    int Id,
    int StockItemId,
    string ItemName,
    string Unit,
    StockMovementType Type,
    string TypeLabel,
    decimal Quantity,
    decimal QuantityAfter,
    decimal UnitCost,
    int? ExpenseId,
    string? Note,
    string? StaffName,
    DateTime CreatedAt);

/// <summary>Synthèse : valeur du stock, articles à racheter, consommation et achats du mois.</summary>
public record StockSummaryDto(decimal StockValue, int LowCount, decimal PurchasedThisMonth, decimal UsedValueThisMonth);

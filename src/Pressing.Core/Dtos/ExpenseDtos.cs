namespace Pressing.Core.Dtos;

/// <summary>Catégories de dépenses proposées (liste fermée : rapports comparables d'un mois à l'autre).</summary>
public static class ExpenseCategories
{
    public static readonly IReadOnlyList<string> All =
    [
        "Produits et consommables", "Électricité et eau", "Loyer", "Salaires", "Transport et livraison",
        "Entretien et réparations", "Emballages", "Communication", "Taxes et frais", "Autre"
    ];
}

public record ExpenseDto(
    int Id, DateTime Date, string Category, string Label, decimal Amount, PaymentMethod Method, bool FromTill,
    string? Supplier, string CreatedBy, DateTime CreatedAt);

public record CreateExpenseRequest(
    DateTime Date, string Category, string Label, decimal Amount, PaymentMethod Method, bool FromTill, string? Supplier);

public record ExpenseCategoryTotalDto(string Category, decimal Amount, int Count);

/// <summary>Résultat d'une période : encaissements nets − dépenses.</summary>
public record ExpenseSummaryDto(
    DateTime From, DateTime To, decimal Revenue, decimal Expenses, decimal Result,
    IReadOnlyList<ExpenseCategoryTotalDto> ByCategory);

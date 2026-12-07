using System.Globalization;

namespace Pressing.Core.Services;

/// <summary>
/// Calcul d'une ligne de commande, à la pièce ou au kilo. Source unique pour le devis, le dépôt, les reçus,
/// les rapports et l'affichage : un article au kilo se facture « prix au kilo × poids facturé », arrondi à
/// l'unité monétaire (le franc CFA n'a pas de centimes).
/// </summary>
public static class LinePricing
{
    /// <summary>Poids maximal accepté pour une ligne (kg) : au-delà, c'est une erreur de saisie.</summary>
    public const decimal MaxWeightKg = 500m;

    /// <summary>Poids minimum maximal configurable pour une catégorie (kg).</summary>
    public const decimal MaxMinimumKg = 100m;

    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Poids facturé : poids pesé arrondi au centième de kilo, relevé au minimum de la catégorie.</summary>
    public static decimal BillableWeight(decimal measuredKg, decimal minimumKg) =>
        Math.Max(Math.Round(measuredKg, 2, MidpointRounding.AwayFromZero), Math.Max(0, minimumKg));

    /// <summary>Montant hors supplément express.</summary>
    public static decimal Base(decimal unitPrice, int quantity, decimal billedKg) =>
        billedKg > 0
            ? Math.Round(unitPrice * billedKg, 0, MidpointRounding.AwayFromZero)
            : unitPrice * quantity;

    /// <summary>Montant de la ligne, supplément express compris.</summary>
    public static decimal Total(decimal unitPrice, decimal expressSupplement, bool isExpress, int quantity, decimal billedKg)
    {
        decimal unit = unitPrice + (isExpress ? expressSupplement : 0m);
        return billedKg > 0
            ? Math.Round(unit * billedKg, 0, MidpointRounding.AwayFromZero)
            : unit * quantity;
    }

    /// <summary>Supplément express de la ligne (total − base), cohérent avec les arrondis.</summary>
    public static decimal Express(decimal unitPrice, decimal expressSupplement, bool isExpress, int quantity, decimal billedKg) =>
        Total(unitPrice, expressSupplement, isExpress, quantity, billedKg) - Base(unitPrice, quantity, billedKg);

    /// <summary>« 3 » pour un article à la pièce, « 4,25 kg » pour un article au kilo.</summary>
    public static string QuantityText(int quantity, decimal billedKg) =>
        billedKg > 0 ? Kg(billedKg) : quantity.ToString(French);

    /// <summary>« 4,25 kg ».</summary>
    public static string Kg(decimal kg) => kg.ToString("0.##", French) + " kg";
}

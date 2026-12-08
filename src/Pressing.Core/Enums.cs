namespace Pressing.Core;

public enum UserRole
{
    Admin = 0,
    Manager = 1,
    Cashier = 2
}

public enum ServiceType
{
    Washing = 0,
    WashAndIron = 1,
    Ironing = 2,
    DryCleaning = 3,
    StainRemoval = 4
}

public enum OrderStatus
{
    Deposited = 0,
    InProgress = 1,
    Ready = 2,
    PartiallyPickedUp = 3,
    Completed = 4,
    Cancelled = 5
}

public enum ItemStatus
{
    Deposited = 0,
    InProgress = 1,
    Ready = 2,
    PickedUp = 3,
    Cancelled = 4
}

public enum PaymentMethod
{
    Cash = 0,
    MobileMoney = 1,
    Card = 2,
    BankTransfer = 3,
    Other = 4,

    /// <summary>Porte-monnaie prépayé du client (débité au paiement, recrédité au remboursement).</summary>
    Wallet = 5
}

/// <summary>Nature d'un mouvement du porte-monnaie prépayé.</summary>
public enum WalletTransactionType
{
    TopUp = 0,
    Bonus = 1,
    Payment = 2,
    Refund = 3,
    Withdrawal = 4,
    Adjustment = 5
}

public enum PaymentType
{
    Payment = 0,
    Refund = 1
}

/// <summary>Mode de facturation d'une catégorie : à la pièce (par défaut) ou au poids (linge de maison, « machine »).</summary>
public enum PricingUnit
{
    Piece = 0,
    Kilogram = 1
}

/// <summary>Cycle de vie d'une facture de compte entreprise.</summary>
public enum CorporateInvoiceStatus
{
    Issued = 0,
    Paid = 1,
    Cancelled = 2
}

public enum DeliveryType
{
    StorePickup = 0,
    HomeDelivery = 1
}

public enum DeliveryKind
{
    Collection = 0,
    Delivery = 1
}

/// <summary>Demandée (site, à confirmer) → Planifiée → En route → Terminée ; ou Échec / Annulée.</summary>
public enum DeliveryStatus
{
    Requested = 0,
    Scheduled = 1,
    OnTheWay = 2,
    Done = 3,
    Failed = 4,
    Cancelled = 5
}

public enum DeliverySlot
{
    Morning = 0,
    Afternoon = 1,
    Evening = 2
}

public enum DeliverySource
{
    Staff = 0,
    Web = 1
}

/// <summary>Nature d'un mouvement de stock.</summary>
public enum StockMovementType
{
    Purchase = 0,
    Usage = 1,
    Adjustment = 2,
    Loss = 3
}

public enum EmailStatus
{
    Pending = 0,
    Sent = 1,
    Failed = 2,
    Simulated = 3,
    Cancelled = 4
}

public enum PromotionType
{
    Percentage = 0,
    FixedAmount = 1
}

public enum LoyaltyTransactionType
{
    Earned = 0,
    Redeemed = 1,
    Adjusted = 2
}

public enum NotificationKind
{
    Info = 0,
    Success = 1,
    Warning = 2,
    Danger = 3
}

public static class EnumLabels
{
    public static string Label(this UserRole value) => value switch
    {
        UserRole.Admin => "Administrateur",
        UserRole.Manager => "Manager",
        UserRole.Cashier => "Caissier",
        _ => value.ToString()
    };

    public static string Label(this ServiceType value) => value switch
    {
        ServiceType.Washing => "Lavage",
        ServiceType.WashAndIron => "Lavage + repassage",
        ServiceType.Ironing => "Repassage",
        ServiceType.DryCleaning => "Nettoyage à sec",
        ServiceType.StainRemoval => "Détachage",
        _ => value.ToString()
    };

    public static string Label(this OrderStatus value) => value switch
    {
        OrderStatus.Deposited => "Déposé",
        OrderStatus.InProgress => "En traitement",
        OrderStatus.Ready => "Prêt",
        OrderStatus.PartiallyPickedUp => "Partiellement retiré",
        OrderStatus.Completed => "Terminé",
        OrderStatus.Cancelled => "Annulé",
        _ => value.ToString()
    };

    public static string Label(this ItemStatus value) => value switch
    {
        ItemStatus.Deposited => "Déposé",
        ItemStatus.InProgress => "En traitement",
        ItemStatus.Ready => "Prêt",
        ItemStatus.PickedUp => "Retiré",
        ItemStatus.Cancelled => "Annulé",
        _ => value.ToString()
    };

    public static string Label(this PaymentMethod value) => value switch
    {
        PaymentMethod.Cash => "Espèces",
        PaymentMethod.MobileMoney => "Mobile Money",
        PaymentMethod.Card => "Carte bancaire",
        PaymentMethod.BankTransfer => "Virement",
        PaymentMethod.Other => "Autre",
        PaymentMethod.Wallet => "Porte-monnaie",
        _ => value.ToString()
    };

    public static string Label(this WalletTransactionType value) => value switch
    {
        WalletTransactionType.TopUp => "Recharge",
        WalletTransactionType.Bonus => "Bonus offert",
        WalletTransactionType.Payment => "Paiement de commande",
        WalletTransactionType.Refund => "Remboursement de commande",
        WalletTransactionType.Withdrawal => "Retrait rendu au client",
        WalletTransactionType.Adjustment => "Ajustement",
        _ => value.ToString()
    };

    public static string Label(this PricingUnit value) => value switch
    {
        PricingUnit.Piece => "À la pièce",
        PricingUnit.Kilogram => "Au kilo",
        _ => value.ToString()
    };

    public static string Label(this CorporateInvoiceStatus value) => value switch
    {
        CorporateInvoiceStatus.Issued => "Émise",
        CorporateInvoiceStatus.Paid => "Payée",
        CorporateInvoiceStatus.Cancelled => "Annulée",
        _ => value.ToString()
    };

    public static string Label(this DeliveryType value) => value switch
    {
        DeliveryType.StorePickup => "Retrait en boutique",
        DeliveryType.HomeDelivery => "Livraison à domicile",
        _ => value.ToString()
    };

    public static string Label(this DeliveryKind value) => value switch
    {
        DeliveryKind.Collection => "Collecte",
        DeliveryKind.Delivery => "Livraison",
        _ => value.ToString()
    };

    public static string Label(this DeliveryStatus value) => value switch
    {
        DeliveryStatus.Requested => "À confirmer",
        DeliveryStatus.Scheduled => "Planifiée",
        DeliveryStatus.OnTheWay => "En route",
        DeliveryStatus.Done => "Terminée",
        DeliveryStatus.Failed => "Échec",
        DeliveryStatus.Cancelled => "Annulée",
        _ => value.ToString()
    };

    public static string Label(this DeliverySlot value) => value switch
    {
        DeliverySlot.Morning => "Matin (8 h – 12 h)",
        DeliverySlot.Afternoon => "Après-midi (12 h – 16 h)",
        DeliverySlot.Evening => "Soir (16 h – 20 h)",
        _ => value.ToString()
    };

    public static string Label(this StockMovementType value) => value switch
    {
        StockMovementType.Purchase => "Achat",
        StockMovementType.Usage => "Consommation",
        StockMovementType.Adjustment => "Inventaire",
        StockMovementType.Loss => "Perte / casse",
        _ => value.ToString()
    };

    public static string Label(this EmailStatus value) => value switch
    {
        EmailStatus.Pending => "En attente",
        EmailStatus.Sent => "Envoyé",
        EmailStatus.Failed => "Échec",
        EmailStatus.Simulated => "Simulé",
        _ => value.ToString()
    };

    public static string Label(this PromotionType value) => value switch
    {
        PromotionType.Percentage => "Pourcentage",
        PromotionType.FixedAmount => "Montant fixe",
        _ => value.ToString()
    };

    public static string Label(this PaymentType value) => value switch
    {
        PaymentType.Payment => "Encaissement",
        PaymentType.Refund => "Remboursement",
        _ => value.ToString()
    };

    public static string Label(this LoyaltyTransactionType value) => value switch
    {
        LoyaltyTransactionType.Earned => "Points gagnés",
        LoyaltyTransactionType.Redeemed => "Points utilisés",
        LoyaltyTransactionType.Adjusted => "Ajustement",
        _ => value.ToString()
    };
}

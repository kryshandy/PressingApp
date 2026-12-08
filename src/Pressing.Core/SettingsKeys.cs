namespace Pressing.Core;

public static class SettingsKeys
{
    public const string ShopName = "Shop.Name";
    public const string ShopLegalName = "Shop.LegalName";
    public const string ShopAddress = "Shop.Address";
    public const string ShopPhone = "Shop.Phone";
    public const string ShopWhatsApp = "Shop.WhatsApp";
    public const string ShopEmail = "Shop.Email";
    public const string ShopCity = "Shop.City";
    public const string ShopSlogan = "Shop.Slogan";
    public const string Currency = "Shop.Currency";
    public const string ReceiptFooter = "Shop.ReceiptFooter";
    public const string OpeningHours = "Shop.OpeningHours";

    public const string DefaultProcessingDays = "Orders.DefaultProcessingDays";
    public const string ExpressProcessingDays = "Orders.ExpressProcessingDays";
    public const string AllowPickupWithBalance = "Orders.AllowPickupWithBalance";
    public const string MaxDiscountPercent = "Orders.MaxDiscountPercent";

    /// <summary>Missions de collecte / livraison acceptées par créneau et par jour ; 0 = sans limite.</summary>
    public const string DeliverySlotCapacity = "Delivery.SlotCapacity";

    /// <summary>Délai maximal de réservation d'un créneau (jours).</summary>
    public const string DeliveryBookingDays = "Delivery.BookingDays";

    /// <summary>Taux de TVA en % (0 = non assujetti : aucune TVA sur les factures). Ex. 19.25 au Cameroun, 18 en Côte d'Ivoire.</summary>
    public const string InvoiceVatRate = "Invoice.VatRate";

    /// <summary>Numéro d'identifiant fiscal (NIU, compte contribuable) imprimé sur les factures.</summary>
    public const string InvoiceTaxId = "Invoice.TaxId";

    /// <summary>Numéro du registre du commerce (RCCM).</summary>
    public const string InvoiceTradeRegister = "Invoice.TradeRegister";

    /// <summary>Préfixe des numéros de facture (lettres, chiffres, tiret), suivi de l'année et d'un rang sans trou.</summary>
    public const string InvoicePrefix = "Invoice.Prefix";

    /// <summary>Mentions légales en pied de facture (régime fiscal, conditions de paiement, pénalités de retard…).</summary>
    public const string InvoiceLegalMentions = "Invoice.LegalMentions";

    /// <summary>Jours après la date de retrait prévue au-delà desquels un article non réclamé peut sortir du pressing (don, vente, destruction).</summary>
    public const string UnclaimedDisposalDays = "Unclaimed.DisposalDays";

    /// <summary>Délai minimal (jours) entre le dernier avis au client et la sortie de l'article.</summary>
    public const string UnclaimedNoticeDays = "Unclaimed.NoticeDays";

    /// <summary>Rapport de fin de journée envoyé par e-mail au gérant.</summary>
    public const string DailyReportEnabled = "DailyReport.Enabled";

    /// <summary>Destinataires du rapport de fin de journée (adresses e-mail séparées par des virgules, 5 au plus).</summary>
    public const string DailyReportRecipients = "DailyReport.Recipients";

    /// <summary>Heure d'envoi du rapport (0 à 23, heure du serveur).</summary>
    public const string DailyReportHour = "DailyReport.Hour";

    /// <summary>Assistant de première installation terminé (true) ; il n'est plus proposé à l'administrateur.</summary>
    public const string SetupCompleted = "Setup.Completed";

    public const string LoyaltyPointsPerAmount = "Loyalty.PointsPerAmount";
    public const string LoyaltyPointValue = "Loyalty.PointValue";
    public const string LoyaltyEnabled = "Loyalty.Enabled";

    public const string EmailNotifications = "Email.Notifications";
    public const string EmailOrderConfirmation = "Email.OrderConfirmation";
    public const string EmailOrderReady = "Email.OrderReady";
    public const string EmailReceipt = "Email.Receipt";

    public const string ReceiptShowQr = "Receipt.ShowQr";
    public const string ReceiptShowBarcode = "Receipt.ShowBarcode";
    public const string ReceiptPaperSize = "Receipt.PaperSize";

    /// <summary>Nom Windows de l'imprimante de tickets 80 mm (ESC/POS) ; vide = impression thermique désactivée.</summary>
    public const string TicketPrinterName = "Printer.TicketName";

    /// <summary>Ouvre le tiroir-caisse (ESC p) à l'impression du ticket thermique.</summary>
    public const string TicketPrinterOpenDrawer = "Printer.OpenCashDrawer";

    /// <summary>Double authentification (TOTP) exigée des comptes Manager (Administrateur uniquement pour la modifier). Activée par défaut.</summary>
    public const string RequireManagerTwoFactor = "Security.RequireManagerTwoFactor";
    /// <summary>Capacité de l'atelier en articles par jour (charge prévisionnelle) ; entier de 1 à 10 000.</summary>
    public const string WorkshopDailyCapacity = "Workshop.DailyCapacity";
    /// <summary>Couleur principale de l'enseigne (#RRGGBB) : boutons, accents, site, reçus.</summary>
    public const string BrandPrimaryColor = "Brand.PrimaryColor";
    /// <summary>Couleur sombre de l'enseigne (#RRGGBB) : en-tête et pied du site client.</summary>
    public const string BrandSecondaryColor = "Brand.SecondaryColor";

    private static readonly Dictionary<string, string> BaseDefaults = new()
    {
        [ShopName] = "Pressing Éclat",
        [ShopLegalName] = "Pressing Éclat SARL",
        [ShopAddress] = "12, avenue de la Paix",
        [ShopPhone] = "+225 07 00 00 00 00",
        [ShopWhatsApp] = "+225 07 00 00 00 00",
        [ShopEmail] = "contact@pressing-eclat.local",
        [ShopCity] = "Abidjan",
        [ShopSlogan] = "Le soin du détail, l'élégance au quotidien",
        [Currency] = "FCFA",
        [ReceiptFooter] = "Merci de votre confiance. Présentez ce ticket pour retirer vos articles.",
        [OpeningHours] = "Lun–Sam : 7h30 – 19h30",
        [DefaultProcessingDays] = "3",
        [ExpressProcessingDays] = "1",
        [AllowPickupWithBalance] = "false",
        [MaxDiscountPercent] = "30",
        [InvoiceVatRate] = "0",
        [InvoiceTaxId] = string.Empty,
        [InvoiceTradeRegister] = string.Empty,
        [InvoicePrefix] = "F",
        [InvoiceLegalMentions] = "Prix TTC. Facture payable à réception.",
        [UnclaimedDisposalDays] = "90",
        [UnclaimedNoticeDays] = "15",
        [DailyReportEnabled] = "false",
        [DailyReportRecipients] = string.Empty,
        [DailyReportHour] = "20",
        [SetupCompleted] = "false",
        [LoyaltyPointsPerAmount] = "1000",
        [LoyaltyPointValue] = "10",
        [LoyaltyEnabled] = "true",
        [EmailNotifications] = "true",
        [EmailOrderConfirmation] = "true",
        [EmailOrderReady] = "true",
        [EmailReceipt] = "true",
        [ReceiptShowQr] = "true",
        [ReceiptShowBarcode] = "true",
        [ReceiptPaperSize] = "A5",
        [TicketPrinterName] = string.Empty,
        [TicketPrinterOpenDrawer] = "false",
        [RequireManagerTwoFactor] = "true",
        [WorkshopDailyCapacity] = "60",
        [DeliverySlotCapacity] = "10",
        [DeliveryBookingDays] = "30",
        [BrandPrimaryColor] = Branding.BrandPalette.DefaultPrimary,
        [BrandSecondaryColor] = Branding.BrandPalette.DefaultSecondary
    };

    /// <summary>Valeurs par défaut de tous les paramètres modifiables (y compris les messages de rappel).</summary>
    public static readonly IReadOnlyDictionary<string, string> Defaults = BaseDefaults
        .Concat(Messaging.MessageTemplates.DefaultSettings())
        .ToDictionary(p => p.Key, p => p.Value);
}

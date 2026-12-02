namespace Pressing.Core.Licensing;

/// <summary>Modules activables par la licence (voir docs/produit/PRODUIT-ET-LICENCE.md).</summary>
public static class LicenseFeatures
{
    /// <summary>Site client à l'enseigne : compte, suivi, avis.</summary>
    public const string Portal = "portal";

    /// <summary>Paiements Mobile Money en ligne : CamerPay, SasPay, lien de paiement, QR code.</summary>
    public const string OnlinePayments = "online-payments";

    /// <summary>Envois WhatsApp (rappels, confirmations).</summary>
    public const string WhatsApp = "whatsapp";

    /// <summary>Assistant vocal IA local.</summary>
    public const string Assistant = "assistant";

    public static readonly IReadOnlyList<string> All = [Portal, OnlinePayments, WhatsApp, Assistant];

    public static string Label(string feature) => feature switch
    {
        Portal => "Site client",
        OnlinePayments => "Paiements en ligne",
        WhatsApp => "WhatsApp",
        Assistant => "Assistant vocal IA",
        _ => feature
    };
}

/// <summary>Éditions commerciales et leurs droits par défaut.</summary>
public static class LicenseEditions
{
    public const string Essentiel = "essentiel";
    public const string Pro = "pro";
    public const string Entreprise = "entreprise";

    public static readonly IReadOnlyList<string> All = [Essentiel, Pro, Entreprise];

    public static bool IsKnown(string? edition) => edition is Essentiel or Pro or Entreprise;

    public static string Label(string? edition) => edition switch
    {
        Essentiel => "Essentiel",
        Pro => "Pro",
        Entreprise => "Entreprise",
        _ => "Inconnue"
    };

    /// <summary>Nombre de postes inclus ; 0 = illimité.</summary>
    public static int DefaultStations(string edition) => edition switch
    {
        Essentiel => 1,
        Pro => 3,
        _ => 0
    };

    public static IReadOnlyList<string> DefaultFeatures(string edition) => edition switch
    {
        Essentiel => [],
        Pro => [LicenseFeatures.Portal, LicenseFeatures.OnlinePayments, LicenseFeatures.WhatsApp],
        _ => LicenseFeatures.All
    };

    /// <summary>Édition minimale qui inclut le module (pour les messages « Fonction incluse dans l'édition … »).</summary>
    public static string MinimumFor(string feature) =>
        DefaultFeatures(Pro).Contains(feature) ? Label(Pro) : Label(Entreprise);
}

/// <summary>Contenu signé d'une licence.</summary>
/// <param name="Id">Numéro de licence (ex. PE-2026-0042).</param>
/// <param name="Customer">Raison sociale du client.</param>
/// <param name="Edition">essentiel | pro | entreprise.</param>
/// <param name="Stations">Postes autorisés ; 0 = illimité.</param>
/// <param name="Modules">Modules actifs (<see cref="LicenseFeatures"/>).</param>
/// <param name="IssuedAt">Date d'émission.</param>
/// <param name="ExpiresAt">Échéance ; null = licence perpétuelle.</param>
/// <param name="Installation">Code d'installation du serveur ; null = licence non liée (démonstration).</param>
public sealed record LicensePayload(
    string Id,
    string Customer,
    string Edition,
    int Stations,
    IReadOnlyList<string> Modules,
    DateOnly IssuedAt,
    DateOnly? ExpiresAt,
    string? Installation);

/// <summary>États de licence (voir la spécification, section 3).</summary>
public static class LicenseStates
{
    public const string Trial = "trial";
    public const string Active = "active";
    public const string Grace = "grace";
    public const string Restricted = "restricted";
}

/// <summary>État de licence calculé, tel qu'exposé par l'API (GET /api/license).</summary>
public sealed record LicenseStatusDto(
    string State,
    string Edition,
    string EditionLabel,
    string? Customer,
    string? LicenseId,
    DateOnly? ExpiresAt,
    int? DaysLeft,
    int MaxStations,
    int UsedStations,
    IReadOnlyList<string> Features,
    string InstallationCode,
    bool CanCreate,
    string Message,
    string? Problem)
{
    public bool Has(string feature) => Features.Contains(feature);

    /// <summary>Bandeau à afficher : essai, échéance proche, grâce ou mode restreint.</summary>
    public bool NeedsAttention => State is LicenseStates.Trial or LicenseStates.Grace or LicenseStates.Restricted
                                  || (State == LicenseStates.Active && DaysLeft is <= 30);
}

/// <summary>Poste de travail connu du serveur (quota de postes).</summary>
public sealed record LicenseStationDto(string Id, string Name, DateTime LastSeen);

public sealed record ImportLicenseRequest(string License);

/// <summary>Fonction non couverte par la licence (HTTP 402).</summary>
public sealed class LicenseRequiredException(string message) : Exception(message);

/// <summary>Licence illisible, falsifiée ou destinée à une autre installation.</summary>
public sealed class LicenseFormatException(string message) : Exception(message);

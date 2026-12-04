using System.Globalization;

namespace Pressing.Core.Licensing;

/// <summary>
/// Calcul pur de l'état de licence (sans fichier ni base) : essai, active, grâce ou mode restreint.
/// Toutes les règles de la spécification (section 3) sont ici, testables isolément.
/// </summary>
public static class LicenseEvaluator
{
    public const int TrialDays = 30;
    public const int GraceDays = 15;
    public const int RenewalWarningDays = 30;

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <param name="license">Licence vérifiée (signature déjà contrôlée), ou null.</param>
    /// <param name="licenseProblem">Raison du refus d'une licence présente mais invalide (affichée à l'administrateur).</param>
    /// <param name="trialStart">Début de l'essai (première mise en service).</param>
    /// <param name="today">Date du jour.</param>
    /// <param name="installationCode">Code d'installation de ce serveur.</param>
    /// <param name="usedStations">Postes actifs (vus dans les 30 derniers jours).</param>
    public static LicenseStatusDto Evaluate(
        LicensePayload? license, string? licenseProblem, DateOnly trialStart, DateOnly today, string installationCode, int usedStations)
    {
        if (license is not null && LicenseRevocations.IsRevoked(license.Id))
        {
            licenseProblem = $"La licence {license.Id} a été révoquée par l'éditeur. Contactez votre revendeur.";
            license = null;
        }

        if (license is not null && license.Installation is not null && !InstallationCode.Matches(license.Installation, installationCode))
        {
            licenseProblem = $"La licence {license.Id} a été émise pour une autre installation ({license.Installation}). " +
                             $"Code de ce serveur : {installationCode}.";
            license = null;
        }

        if (license is not null)
        {
            string edition = LicenseEditions.Label(license.Edition);
            if (license.ExpiresAt is not { } expires)
            {
                return Status(LicenseStates.Active, license, null, null, installationCode, usedStations, canCreate: true,
                    $"Licence {edition} perpétuelle au nom de {license.Customer}.", null);
            }

            int daysLeft = expires.DayNumber - today.DayNumber;
            if (daysLeft >= 0)
            {
                string message = daysLeft <= RenewalWarningDays
                    ? $"Licence {edition} : échéance le {expires.ToString("d MMMM yyyy", Fr)} ({Days(daysLeft)}). Pensez à la renouveler."
                    : $"Licence {edition} active jusqu'au {expires.ToString("d MMMM yyyy", Fr)}.";
                return Status(LicenseStates.Active, license, expires, daysLeft, installationCode, usedStations, true, message, null);
            }

            int graceLeft = GraceDays + daysLeft;
            if (graceLeft >= 0)
            {
                return Status(LicenseStates.Grace, license, expires, graceLeft, installationCode, usedStations, true,
                    $"Licence expirée le {expires.ToString("d MMMM yyyy", Fr)} : renouvelez-la avant {Days(graceLeft)} " +
                    "pour éviter le mode restreint.", null);
            }

            return Restricted(license, expires, installationCode, usedStations,
                $"Licence expirée le {expires.ToString("d MMMM yyyy", Fr)} : mode restreint. Les commandes en cours restent " +
                "consultables, encaissables et retirables ; renouvelez la licence pour enregistrer de nouveaux dépôts.", null);
        }

        int trialLeft = trialStart.AddDays(TrialDays).DayNumber - today.DayNumber;
        if (trialLeft > 0)
        {
            return new LicenseStatusDto(LicenseStates.Trial, LicenseEditions.Entreprise, "Essai (toutes fonctions)", null, null,
                trialStart.AddDays(TrialDays), trialLeft, 0, usedStations, LicenseFeatures.All, installationCode, true,
                $"Version d'essai : {Days(trialLeft)} restants, toutes les fonctions sont actives.", licenseProblem);
        }

        return Restricted(null, trialStart.AddDays(TrialDays), installationCode, usedStations,
            "Période d'essai terminée : mode restreint. Les commandes en cours restent consultables, encaissables et " +
            "retirables ; activez une licence pour enregistrer de nouveaux dépôts.", licenseProblem);
    }

    private static LicenseStatusDto Status(
        string state, LicensePayload license, DateOnly? expires, int? daysLeft, string installationCode, int usedStations,
        bool canCreate, string message, string? problem) =>
        new(state, license.Edition, LicenseEditions.Label(license.Edition), license.Customer, license.Id, expires, daysLeft,
            license.Stations, usedStations, license.Modules, installationCode, canCreate, message, problem);

    private static LicenseStatusDto Restricted(
        LicensePayload? license, DateOnly? expires, string installationCode, int usedStations, string message, string? problem) =>
        new(LicenseStates.Restricted, license?.Edition ?? LicenseEditions.Essentiel, "Mode restreint", license?.Customer,
            license?.Id, expires, 0, license?.Stations ?? 1, usedStations, [], installationCode, false, message, problem);

    private static string Days(int days) => days <= 1 ? $"{days} jour" : $"{days} jours";
}

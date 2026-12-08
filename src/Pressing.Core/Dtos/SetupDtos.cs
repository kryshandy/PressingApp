namespace Pressing.Core.Dtos;

/// <summary>État de la mise en service : l'assistant est proposé tant qu'il n'est pas terminé sur une base sans activité.</summary>
/// <param name="Completed">Assistant terminé (ou ignoré).</param>
/// <param name="HasActivity">Des commandes réelles existent déjà : l'installation est en service, l'assistant n'est pas imposé.</param>
/// <param name="ShouldPrompt">L'assistant doit s'ouvrir à la connexion de l'administrateur.</param>
/// <param name="DefaultAdminPassword">Le compte administrateur utilise encore le mot de passe initial.</param>
public record SetupStatusDto(bool Completed, bool HasActivity, bool ShouldPrompt, bool DefaultAdminPassword, int CategoryCount);

/// <summary>Réglages saisis dans l'assistant (identité, fiscalité, impression) et ajustement facultatif des tarifs.</summary>
/// <param name="Settings">Paramètres à enregistrer (mêmes clés et mêmes règles que l'écran Paramètres).</param>
/// <param name="PriceAdjustmentPercent">Hausse (+) ou baisse (−) de tous les tarifs en %, arrondis à la dizaine ; 0 = inchangés.</param>
public record CompleteSetupRequest(Dictionary<string, string> Settings, decimal PriceAdjustmentPercent);

/// <param name="PricesUpdated">Nombre de tarifs (catégorie × service) recalculés.</param>
public record CompleteSetupResponse(SetupStatusDto Status, int PricesUpdated);

namespace Pressing.Core.Dtos;

/// <summary>Activité d'un employé sur un mois et avancement de ses objectifs.</summary>
/// <param name="Orders">Commandes enregistrées (dépôts) par l'employé, hors commandes annulées.</param>
/// <param name="Items">Articles déposés dans ces commandes.</param>
/// <param name="Sales">Chiffre d'affaires de ces commandes (total TTC).</param>
/// <param name="Collected">Encaissements saisis par l'employé (remboursements déduits).</param>
/// <param name="Pickups">Retraits remis aux clients par l'employé.</param>
/// <param name="OrderProgress">Avancement de l'objectif de dépôts en % (null sans objectif).</param>
/// <param name="SalesProgress">Avancement de l'objectif de chiffre d'affaires en % (null sans objectif).</param>
public record StaffProductivityDto(
    int StaffId,
    string FullName,
    string Role,
    bool IsActive,
    int Orders,
    int Items,
    decimal Sales,
    decimal Collected,
    int Pickups,
    decimal AverageTicket,
    int OrderTarget,
    decimal SalesTarget,
    decimal? OrderProgress,
    decimal? SalesProgress);

/// <param name="Month">Mois au format aaaa-MM.</param>
/// <param name="ExpectedProgress">Part du mois écoulée en % (100 pour un mois terminé) : repère pour juger l'avancement.</param>
public record ProductivityReportDto(
    string Month,
    DateTime From,
    DateTime To,
    decimal ExpectedProgress,
    IReadOnlyList<StaffProductivityDto> Staff,
    int TotalOrders,
    int TotalItems,
    decimal TotalSales,
    decimal TotalCollected);

/// <summary>Objectifs mensuels d'un employé ; 0 = aucun objectif.</summary>
public record StaffObjectivesRequest(int MonthlyOrderTarget, decimal MonthlySalesTarget);

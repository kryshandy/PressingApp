namespace Pressing.Core.Dtos;

public record DailyMethodDto(string Method, decimal Amount);

/// <summary>Rapport de fin de journée du gérant : recette, activité, impayés, dépenses, stock et livraisons.</summary>
public record DailyReportDto(
    DateTime Date,
    string ShopName,
    decimal NetRevenue,
    decimal Refunds,
    IReadOnlyList<DailyMethodDto> ByMethod,
    int Orders,
    int Items,
    decimal Sales,
    int Pickups,
    int ReadyWaiting,
    int OverdueOrders,
    decimal Outstanding,
    decimal Expenses,
    IReadOnlyList<string> LowStock,
    int NewComplaints,
    int DeliveriesDone,
    int DeliveriesFailed);

/// <summary>Envoi immédiat du rapport : date (aujourd'hui par défaut) et destinataire (sinon ceux des paramètres).</summary>
public record SendDailyReportRequest(DateTime? Date, string? To);

public record SendDailyReportResponse(DateTime Date, IReadOnlyList<string> Recipients);

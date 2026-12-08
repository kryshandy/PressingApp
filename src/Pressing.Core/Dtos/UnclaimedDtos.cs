using Pressing.Core.Entities;

namespace Pressing.Core.Dtos;

/// <summary>Politique des articles non réclamés (paramètres).</summary>
public record UnclaimedPolicyDto(int DisposalDays, int NoticeDays);

/// <summary>Dernier avis au client : message (WhatsApp, e-mail, SMS selon son choix) ou avis donné autrement et noté.</summary>
/// <param name="Manual">Avis donné hors logiciel (appel, visite, lettre) : <paramref name="Note"/> obligatoire.</param>
public record UnclaimedNoticeRequest(bool Manual, string? Note);

public record UnclaimedNoticeResultDto(int OrderId, string TicketNumber, DateTime NoticeAt, string Channel, DateTime DisposableFrom);

/// <param name="Amount">Montant encaissé pour une vente (obligatoire et positif pour une vente, 0 sinon).</param>
public record DisposeItemRequest(int Quantity, DisposalMethod Method, decimal Amount, string? Recipient, string? Note);

public record UnclaimedDisposalDto(
    int Id,
    int OrderId,
    string TicketNumber,
    int OrderItemId,
    string CategoryName,
    string ClientName,
    int Quantity,
    DisposalMethod Method,
    string MethodLabel,
    decimal Amount,
    string? Recipient,
    string? Note,
    string? StaffName,
    DateTime CreatedAt);

public static class DisposalMethodLabels
{
    public static string Label(this DisposalMethod method) => method switch
    {
        DisposalMethod.Donated => "Don",
        DisposalMethod.Sold => "Vente",
        _ => "Destruction"
    };
}

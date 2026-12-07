using Pressing.Core.Dtos;
using Pressing.Core.Entities.Complaints;

namespace Pressing.Client;

public sealed partial class PressingApiClient
{
    /// <summary>Liste les réclamations, avec filtres facultatifs.</summary>
    public Task<List<ComplaintDto>?> GetComplaintsAsync(
        ComplaintStatus? status = null,
        int? orderId = null,
        CancellationToken ct = default) =>
        GetAsync<List<ComplaintDto>>(
            "api/complaints" + Query(("status", status), ("orderId", orderId)), ct);

    /// <summary>Consulte une réclamation avec son historique.</summary>
    public Task<ComplaintDto?> GetComplaintAsync(
        int id,
        CancellationToken ct = default) =>
        GetAsync<ComplaintDto>($"api/complaints/{id}", ct);

    /// <summary>Crée une réclamation liée à une commande.</summary>
    public Task<ComplaintDto?> CreateComplaintAsync(
        CreateComplaintRequest request,
        CancellationToken ct = default) =>
        PostAsync<ComplaintDto>("api/complaints", request, ct);

    /// <summary>Met à jour le statut, la résolution et l'affectation.</summary>
    public Task<ComplaintDto?> UpdateComplaintAsync(
        int id,
        UpdateComplaintRequest request,
        CancellationToken ct = default) =>
        PutAsync<ComplaintDto>($"api/complaints/{id}", request, ct);
}

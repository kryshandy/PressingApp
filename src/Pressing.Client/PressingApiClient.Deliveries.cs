using Pressing.Core;
using Pressing.Core.Dtos;

namespace Pressing.Client;

/// <summary>Collecte et livraison.</summary>
public sealed partial class PressingApiClient
{
    public Task<List<DeliveryMissionDto>?> GetDeliveriesAsync(DateTime from, DateTime to, DeliveryStatus? status = null,
        int? courierId = null, CancellationToken ct = default) =>
        GetAsync<List<DeliveryMissionDto>>($"api/deliveries?from={Day(from)}&to={Day(to)}" +
                                           (status is null ? string.Empty : $"&status={status}") +
                                           (courierId is null ? string.Empty : $"&courierId={courierId}"), ct);

    public Task<List<DeliveryMissionDto>?> GetDeliveryRequestsAsync(CancellationToken ct = default) =>
        GetAsync<List<DeliveryMissionDto>>("api/deliveries/requests", ct);

    public Task<List<DeliverySlotDto>?> GetDeliverySlotsAsync(DateTime from, int days = 7, CancellationToken ct = default) =>
        GetAsync<List<DeliverySlotDto>>($"api/deliveries/slots?from={Day(from)}&days={days}", ct);

    public Task<DeliveryMissionDto?> CreateDeliveryAsync(CreateDeliveryRequest request, CancellationToken ct = default) =>
        PostAsync<DeliveryMissionDto>("api/deliveries", request, ct);

    public Task<DeliveryMissionDto?> UpdateDeliveryAsync(int id, UpdateDeliveryRequest request, CancellationToken ct = default) =>
        PutAsync<DeliveryMissionDto>($"api/deliveries/{id}", request, ct);

    public Task<DeliveryMissionDto?> StartDeliveryAsync(int id, CancellationToken ct = default) =>
        PostAsync<DeliveryMissionDto>($"api/deliveries/{id}/start", null, ct);

    public Task<DeliveryMissionDto?> CompleteDeliveryAsync(int id, CompleteDeliveryRequest request, CancellationToken ct = default) =>
        PostAsync<DeliveryMissionDto>($"api/deliveries/{id}/complete", request, ct);

    public Task<DeliveryMissionDto?> FailDeliveryAsync(int id, string reason, CancellationToken ct = default) =>
        PostAsync<DeliveryMissionDto>($"api/deliveries/{id}/fail", new DeliveryReasonRequest(reason), ct);

    public Task<DeliveryMissionDto?> CancelDeliveryAsync(int id, string reason, CancellationToken ct = default) =>
        PostAsync<DeliveryMissionDto>($"api/deliveries/{id}/cancel", new DeliveryReasonRequest(reason), ct);

    public Task<byte[]> GetRunSheetPdfAsync(DateTime date, int? courierId = null, CancellationToken ct = default) =>
        GetBytesAsync($"api/deliveries/run-sheet?date={Day(date)}" + (courierId is null ? string.Empty : $"&courierId={courierId}"), ct);

    public Task<List<DeliveryZoneDto>?> GetDeliveryZonesAsync(bool includeInactive = false, CancellationToken ct = default) =>
        GetAsync<List<DeliveryZoneDto>>($"api/deliveries/zones?includeInactive={(includeInactive ? "true" : "false")}", ct);

    public Task<DeliveryZoneDto?> SaveDeliveryZoneAsync(int? id, SaveDeliveryZoneRequest request, CancellationToken ct = default) =>
        id is int z ? PutAsync<DeliveryZoneDto>($"api/deliveries/zones/{z}", request, ct) : PostAsync<DeliveryZoneDto>("api/deliveries/zones", request, ct);

    public Task<List<CourierDto>?> GetCouriersAsync(bool includeInactive = false, CancellationToken ct = default) =>
        GetAsync<List<CourierDto>>($"api/deliveries/couriers?includeInactive={(includeInactive ? "true" : "false")}", ct);

    public Task<CourierDto?> SaveCourierAsync(int? id, SaveCourierRequest request, CancellationToken ct = default) =>
        id is int c ? PutAsync<CourierDto>($"api/deliveries/couriers/{c}", request, ct) : PostAsync<CourierDto>("api/deliveries/couriers", request, ct);

    // ---- Espace client

    public Task<List<DeliveryMissionDto>?> GetPortalDeliveriesAsync(CancellationToken ct = default) =>
        GetAsync<List<DeliveryMissionDto>>("api/portal/deliveries", ct);

    public Task<PortalDeliveryOptionsDto?> GetPortalDeliveryOptionsAsync(CancellationToken ct = default) =>
        GetAsync<PortalDeliveryOptionsDto>("api/portal/deliveries/options", ct);

    public Task<DeliveryMissionDto?> RequestPortalDeliveryAsync(PortalDeliveryRequest request, CancellationToken ct = default) =>
        PostAsync<DeliveryMissionDto>("api/portal/deliveries", request, ct);

    public Task<DeliveryMissionDto?> CancelPortalDeliveryAsync(int id, CancellationToken ct = default) =>
        PostAsync<DeliveryMissionDto>($"api/portal/deliveries/{id}/cancel", null, ct);
}

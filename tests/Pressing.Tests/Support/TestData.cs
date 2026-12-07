using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;

namespace Pressing.Tests.Support;

/// <summary>Données de test communes aux nouveaux modules (kilo, comptes entreprises, porte-monnaie, livraison).</summary>
public static class TestData
{
    public static string UniquePhone()
    {
        string digits = Random.Shared.NextInt64(10_000_000, 99_999_999).ToString();
        return $"+225 07 {digits[..2]} {digits[2..4]} {digits[4..6]} {digits[6..]}";
    }

    public static async Task<ClientDto> ClientAsync(PressingApiClient api, string last = "Test")
    {
        string phone = UniquePhone();
        return (await api.CreateClientAsync(new CreateClientRequest(
            "Essai", last, phone, phone, $"{last.ToLowerInvariant()}-{Guid.NewGuid():N}@example.com",
            "Bastos, Yaoundé", null, null, false)))!;
    }

    public static async Task<CreateOrderItemRequest> ShirtsAsync(PressingApiClient api, int quantity = 1)
    {
        CategoryDto chemise = (await api.GetCatalogAsync())!.Single(c => c.Name == "Chemise");
        return new CreateOrderItemRequest(chemise.Id, ServiceType.WashAndIron, quantity, null, false, null, null, null);
    }

    public static CreateOrderRequest Order(int clientId, IReadOnlyList<CreateOrderItemRequest> items, decimal deposit = 0,
        PaymentMethod method = PaymentMethod.Cash) =>
        new(clientId, items, false, null, DeliveryType.StorePickup, null, 0, 0, null, 0, null, deposit, method, null);

    /// <summary>Catégorie au kilo créée par un manager : lavage 800 F/kg (express +300 F/kg), minimum 3 kg.</summary>
    public static async Task<CategoryDto> KiloCategoryAsync(PressingApiClient manager, decimal minimumKg = 3)
    {
        return (await manager.CreateCategoryAsync(new CreateCategoryRequest(
            $"Linge au kilo {Guid.NewGuid():N}"[..24], string.Empty, 500,
            [
                new UpdateCategoryPriceRequest(ServiceType.Washing, 800, 300, 2, true),
                new UpdateCategoryPriceRequest(ServiceType.WashAndIron, 1200, 400, 3, true)
            ],
            PricingUnit.Kilogram, minimumKg)))!;
    }
}

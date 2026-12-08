using Pressing.Core.Entities;

namespace Pressing.Tests.Unit;

public class LowStockAlertTests
{
    [Fact]
    public void Stock_est_faible_quand_quantite_inferieure_au_seuil()
    {
        var consumable = new Consumable
        {
            QuantityOnHand = 3,
            MinimumQuantity = 5
        };

        Assert.True(consumable.IsLowStock);
    }

    [Fact]
    public void Stock_est_faible_quand_quantite_egale_au_seuil()
    {
        var consumable = new Consumable
        {
            QuantityOnHand = 5,
            MinimumQuantity = 5
        };

        Assert.True(consumable.IsLowStock);
    }

    [Fact]
    public void Stock_est_suffisant_quand_quantite_superieure_au_seuil()
    {
        var consumable = new Consumable
        {
            QuantityOnHand = 8,
            MinimumQuantity = 5
        };

        Assert.False(consumable.IsLowStock);
    }

    [Fact]
    public void Consommable_inactif_ne_declenche_pas_une_alerte()
    {
        var consumable = new Consumable
        {
            QuantityOnHand = 2,
            MinimumQuantity = 5,
            IsActive = false
        };

        Assert.False(consumable.IsLowStock);
    }
}
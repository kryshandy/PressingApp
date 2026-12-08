using Pressing.Core.Entities;

namespace Pressing.Tests.Unit;

public class ConsumableTests
{
    [Fact]
    public void Nouveau_consumable_possede_les_valeurs_par_defaut()
    {
        var consumable = new Consumable();

        Assert.Equal(0, consumable.Id);
        Assert.Equal(string.Empty, consumable.Name);
        Assert.Equal(string.Empty, consumable.Category);
        Assert.Equal(string.Empty, consumable.Unit);
        Assert.Equal(0m, consumable.QuantityOnHand);
        Assert.Equal(0m, consumable.MinimumQuantity);
        Assert.Equal(0m, consumable.UnitCost);
        Assert.True(consumable.IsActive);
        Assert.Null(consumable.UpdatedAt);
    }

    [Fact]
    public void Consumable_accepte_les_informations_de_stock()
    {
        var consumable = new Consumable
        {
            Name = "Lessive",
            Category = "Nettoyage",
            Unit = "Litre",
            QuantityOnHand = 25m,
            MinimumQuantity = 5m,
            UnitCost = 1500m
        };

        Assert.Equal("Lessive", consumable.Name);
        Assert.Equal("Nettoyage", consumable.Category);
        Assert.Equal("Litre", consumable.Unit);
        Assert.Equal(25m, consumable.QuantityOnHand);
        Assert.Equal(5m, consumable.MinimumQuantity);
        Assert.Equal(1500m, consumable.UnitCost);
    }
}

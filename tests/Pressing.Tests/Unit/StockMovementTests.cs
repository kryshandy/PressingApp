using Pressing.Core.Entities;

namespace Pressing.Tests.Unit;

public class StockMovementTests
{
    [Fact]
    public void Nouveau_mouvement_possede_les_valeurs_par_defaut()
    {
        var movement = new StockMovement();

        Assert.Equal(0, movement.Id);
        Assert.Equal(0, movement.ConsumableId);
        Assert.Null(movement.Consumable);
        Assert.Equal(StockMovementType.Entry, movement.Type);
        Assert.Equal(0m, movement.Quantity);
        Assert.Null(movement.Reason);
    }

    [Fact]
    public void Mouvement_accepte_les_differents_types()
    {
        var entry = new StockMovement { Type = StockMovementType.Entry };
        var exit = new StockMovement { Type = StockMovementType.Exit };
        var adjustment = new StockMovement { Type = StockMovementType.Adjustment };

        Assert.Equal(StockMovementType.Entry, entry.Type);
        Assert.Equal(StockMovementType.Exit, exit.Type);
        Assert.Equal(StockMovementType.Adjustment, adjustment.Type);
    }

    [Fact]
    public void Mouvement_enregistre_la_quantite_et_le_motif()
    {
        var movement = new StockMovement
        {
            Quantity = 5,
            Reason = "Utilisation pour les commandes"
        };

        Assert.Equal(5m, movement.Quantity);
        Assert.Equal("Utilisation pour les commandes", movement.Reason);
    }
}
using Pressing.Core.Entities;

namespace Pressing.Tests.Unit;

public class SupplyTests
{
    [Fact]
    public void Nouvel_approvisionnement_possede_les_valeurs_par_defaut()
    {
        var supply = new Supply();

        Assert.Equal(0, supply.Id);
        Assert.Equal(0, supply.SupplierId);
        Assert.Null(supply.Supplier);
        Assert.Equal(string.Empty, supply.ProductName);
        Assert.Equal(0m, supply.Quantity);
        Assert.Equal(0m, supply.UnitPrice);
        Assert.Null(supply.Notes);
    }

    [Fact]
    public void Approvisionnement_calcule_le_montant_total()
    {
        var supply = new Supply
        {
            ProductName = "Lessive",
            Quantity = 5,
            UnitPrice = 2500
        };

        Assert.Equal(12500m, supply.TotalAmount);
    }

    [Fact]
    public void Approvisionnement_accepte_un_fournisseur()
    {
        var supplier = new Supplier
        {
            CompanyName = "Fournitures SARL"
        };

        var supply = new Supply
        {
            SupplierId = 1,
            Supplier = supplier
        };

        Assert.Equal(1, supply.SupplierId);
        Assert.Equal("Fournitures SARL", supply.Supplier.CompanyName);
    }
}
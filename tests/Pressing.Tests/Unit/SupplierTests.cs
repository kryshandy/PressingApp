using Pressing.Core.Entities;

namespace Pressing.Tests.Unit;

public class SupplierTests
{
    [Fact]
    public void Nouveau_fournisseur_possede_les_valeurs_par_defaut()
    {
        var supplier = new Supplier();

        Assert.Equal(0, supplier.Id);
        Assert.Equal(string.Empty, supplier.CompanyName);
        Assert.Equal(string.Empty, supplier.ContactName);
        Assert.Equal(string.Empty, supplier.Phone);
        Assert.Equal(string.Empty, supplier.WhatsApp);
        Assert.Null(supplier.Email);
        Assert.Null(supplier.Address);
        Assert.Null(supplier.SuppliedProducts);
        Assert.Null(supplier.Notes);
        Assert.True(supplier.IsActive);
    }

    [Fact]
    public void Fournisseur_accepte_les_informations_de_contact()
    {
        var supplier = new Supplier
        {
            CompanyName = "Pressing Fournitures SARL",
            ContactName = "Jean",
            Phone = "699000000",
            WhatsApp = "699000000",
            Email = "contact@example.com",
            Address = "Yaounde",
            SuppliedProducts = "Lessive et detergents",
            Notes = "Livraison chaque semaine"
        };

        Assert.Equal("Pressing Fournitures SARL", supplier.CompanyName);
        Assert.Equal("Jean", supplier.ContactName);
        Assert.Equal("699000000", supplier.Phone);
        Assert.Equal("699000000", supplier.WhatsApp);
        Assert.Equal("contact@example.com", supplier.Email);
        Assert.Equal("Yaounde", supplier.Address);
        Assert.Equal("Lessive et detergents", supplier.SuppliedProducts);
        Assert.Equal("Livraison chaque semaine", supplier.Notes);
    }

    [Fact]
    public void Fournisseur_peut_etre_desactive()
    {
        var supplier = new Supplier { IsActive = false };

        Assert.False(supplier.IsActive);
    }
}

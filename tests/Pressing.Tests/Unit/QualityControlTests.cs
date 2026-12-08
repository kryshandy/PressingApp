using Pressing.Core;
using Pressing.Core.Entities;

namespace Pressing.Tests.Unit;

public class QualityControlTests
{
    [Fact]
    public void Nouveau_vetement_n_est_pas_encore_controle()
    {
        var item = new OrderItem();

        Assert.Null(item.QualityApproved);
        Assert.Null(item.QualityCheckedAt);
        Assert.Null(item.QualityNotes);
    }

    [Fact]
    public void Controle_qualite_peut_etre_accepte()
    {
        var item = new OrderItem
        {
            QualityApproved = true,
            QualityCheckedAt = DateTime.Now,
            QualityNotes = "Vêtement propre et conforme"
        };

        Assert.True(item.QualityApproved);
        Assert.NotNull(item.QualityCheckedAt);
        Assert.Equal("Vêtement propre et conforme", item.QualityNotes);
    }

    [Fact]
    public void Controle_qualite_peut_etre_refuse()
    {
        var item = new OrderItem
        {
            QualityApproved = false,
            QualityCheckedAt = DateTime.Now,
            QualityNotes = "Tache encore présente"
        };

        Assert.False(item.QualityApproved);
        Assert.NotNull(item.QualityCheckedAt);
        Assert.Equal("Tache encore présente", item.QualityNotes);
    }
}
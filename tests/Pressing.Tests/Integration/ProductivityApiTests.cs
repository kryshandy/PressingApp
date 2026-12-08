using System.Net;
using Pressing.Client;
using Pressing.Core.Dtos;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Productivité par employé : dépôts, articles, chiffre d'affaires et encaissements attribués à l'employé qui les
/// saisit, objectifs fixés par un manager, tableau d'équipe interdit aux caissiers, avancement personnel visible.
/// </summary>
[Collection("Api")]
public class ProductivityApiTests
{
    [Fact]
    public async Task Depot_et_encaissement_comptes_pour_l_employe_qui_les_saisit()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        PressingApiClient cashier = await factory.CashierAsync();

        StaffProductivityDto before = (await cashier.GetMyProductivityAsync())!;
        ClientDto client = await TestData.ClientAsync(cashier, "Productivite");
        OrderDto order = (await cashier.CreateOrderAsync(TestData.Order(client.Id, [await TestData.ShirtsAsync(cashier, 3)], deposit: 1000)))!;

        StaffProductivityDto after = (await cashier.GetMyProductivityAsync())!;
        Assert.Equal(before.Orders + 1, after.Orders);
        Assert.Equal(before.Items + 3, after.Items);
        Assert.Equal(before.Sales + order.Total, after.Sales);
        Assert.Equal(before.Collected + 1000, after.Collected);

        ProductivityReportDto report = (await manager.GetProductivityAsync())!;
        Assert.Contains(report.Staff, s => s.StaffId == after.StaffId && s.Orders == after.Orders);
        Assert.Equal(report.Staff.Sum(s => s.Sales), report.TotalSales);
        Assert.InRange(report.ExpectedProgress, 0, 100);
    }

    [Fact]
    public async Task Objectifs_fixes_par_un_manager_et_avancement_calcule()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        PressingApiClient cashier = await factory.CashierAsync();
        StaffProductivityDto me = (await cashier.GetMyProductivityAsync())!;

        StaffProductivityDto updated = (await manager.SetStaffObjectivesAsync(me.StaffId,
            new StaffObjectivesRequest(me.Orders + 4, 0)))!;
        Assert.Equal(me.Orders + 4, updated.OrderTarget);
        Assert.Null(updated.SalesProgress);   // 0 = aucun objectif de CA
        Assert.Equal(Math.Round(me.Orders * 100m / (me.Orders + 4), 1), updated.OrderProgress);

        var interdit = await Assert.ThrowsAsync<ApiException>(() =>
            cashier.SetStaffObjectivesAsync(me.StaffId, new StaffObjectivesRequest(1, 1)));
        Assert.Equal(HttpStatusCode.Forbidden, interdit.StatusCode);
        var tableau = await Assert.ThrowsAsync<ApiException>(() => cashier.GetProductivityAsync());
        Assert.Equal(HttpStatusCode.Forbidden, tableau.StatusCode);

        var negatif = await Assert.ThrowsAsync<ApiException>(() =>
            manager.SetStaffObjectivesAsync(me.StaffId, new StaffObjectivesRequest(-1, 0)));
        Assert.Equal(HttpStatusCode.BadRequest, negatif.StatusCode);
        var mois = await Assert.ThrowsAsync<ApiException>(() => manager.GetProductivityAsync("12/2026"));
        Assert.Contains("aaaa-MM", mois.Message);
    }

    [Fact]
    public async Task Mois_passe_sans_activite_et_mois_termine_a_100_pour_cent()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();

        ProductivityReportDto report = (await manager.GetProductivityAsync("2001-01"))!;
        Assert.Equal("2001-01", report.Month);
        Assert.Equal(100, report.ExpectedProgress);
        Assert.Equal(0, report.TotalOrders);
        Assert.All(report.Staff, s => Assert.Equal(0, s.Orders));
    }
}

using System.Net;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Dépenses : saisie par le personnel, sortie de caisse déduite à la clôture, suppression réservée aux managers,
/// caisse validée intouchable, résultat du mois. Chaque test a sa propre base (la clôture du jour est partagée sinon).
/// </summary>
[Collection("Api")]
public class ExpenseApiTests
{
    private static CreateExpenseRequest Till(decimal amount, string label = "Détergent 20 L") =>
        new(DateTime.Today, "Produits et consommables", label, amount, PaymentMethod.Cash, true, "Quincaillerie du marché");

    [Fact]
    public async Task Sortie_de_caisse_deduite_des_especes_attendues_a_la_cloture()
    {
        using var factory = new ApiFactory();
        PressingApiClient cashier = await factory.CashierAsync();
        CashClosingPreviewDto before = (await cashier.PreviewCashClosingAsync(DateTime.Today))!;

        ExpenseDto expense = (await cashier.CreateExpenseAsync(Till(4500)))!;
        Assert.True(expense.FromTill);
        Assert.Equal("Quincaillerie du marché", expense.Supplier);
        // Une dépense par Mobile Money ne touche pas au tiroir, même si « tiroir » est demandé.
        ExpenseDto momo = (await cashier.CreateExpenseAsync(Till(2000) with { Method = PaymentMethod.MobileMoney }))!;
        Assert.False(momo.FromTill);

        CashClosingPreviewDto preview = (await cashier.PreviewCashClosingAsync(DateTime.Today))!;
        Assert.Equal(before.CashExpenses + 4500, preview.CashExpenses);
        Assert.Equal(before.ExpectedCash, preview.ExpectedCash);   // les encaissements ne changent pas

        PressingApiClient manager = await factory.ManagerAsync();
        CashClosingDto closing = (await manager.CreateCashClosingAsync(
            new CashClosingRequest(DateTime.Today, 10000, 10000 + preview.ExpectedCash - preview.CashExpenses, null)))!;
        Assert.Equal(0, closing.Variance);
        Assert.Equal(preview.CashExpenses, closing.CashExpenses);
        Assert.Equal(10000 + preview.ExpectedCash - preview.CashExpenses, closing.ExpectedCashInDrawer);

        await manager.ValidateCashClosingAsync(closing.Id);
        var fermee = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateExpenseAsync(Till(1000)));
        Assert.Equal(HttpStatusCode.BadRequest, fermee.StatusCode);
        Assert.Contains("clôturée", fermee.Message);
        var suppression = await Assert.ThrowsAsync<ApiException>(() => manager.DeleteExpenseAsync(expense.Id));
        Assert.Contains("clôturée", suppression.Message);
        // Hors caisse : toujours possible (facture payée par virement, par exemple).
        Assert.NotNull(await cashier.CreateExpenseAsync(Till(1000) with { Method = PaymentMethod.BankTransfer, FromTill = false }));
    }

    [Fact]
    public async Task Suppression_reservee_aux_managers_et_validations_lisibles()
    {
        using var factory = new ApiFactory();
        PressingApiClient cashier = await factory.CashierAsync();
        ExpenseDto expense = (await cashier.CreateExpenseAsync(Till(1500)))!;

        var refus = await Assert.ThrowsAsync<ApiException>(() => cashier.DeleteExpenseAsync(expense.Id));
        Assert.Equal(HttpStatusCode.Forbidden, refus.StatusCode);
        await (await factory.ManagerAsync()).DeleteExpenseAsync(expense.Id);
        Assert.DoesNotContain((await cashier.GetExpensesAsync(DateTime.Today, DateTime.Today))!, e => e.Id == expense.Id);

        var futur = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateExpenseAsync(Till(100) with { Date = DateTime.Today.AddDays(2) }));
        Assert.Contains("futur", futur.Message);
        var categorie = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateExpenseAsync(Till(100) with { Category = "Divers" }));
        Assert.Contains("Catégorie", categorie.Message);
        var negatif = await Assert.ThrowsAsync<ApiException>(() => cashier.CreateExpenseAsync(Till(-5)));
        Assert.Equal(HttpStatusCode.BadRequest, negatif.StatusCode);

        Assert.Contains("Loyer", (await cashier.GetExpenseCategoriesAsync())!);
    }

    [Fact]
    public async Task Resultat_du_mois_encaisse_moins_depense_reserve_aux_managers()
    {
        using var factory = new ApiFactory();
        PressingApiClient cashier = await factory.CashierAsync();
        await cashier.CreateExpenseAsync(Till(3000));
        await cashier.CreateExpenseAsync(new CreateExpenseRequest(DateTime.Today, "Loyer", "Loyer du mois", 50000, PaymentMethod.BankTransfer, false, null));

        var interdit = await Assert.ThrowsAsync<ApiException>(() => cashier.GetExpenseSummaryAsync(DateTime.Today, DateTime.Today));
        Assert.Equal(HttpStatusCode.Forbidden, interdit.StatusCode);

        ExpenseSummaryDto summary = (await (await factory.ManagerAsync()).GetExpenseSummaryAsync(DateTime.Today, DateTime.Today))!;
        Assert.Equal(53000, summary.Expenses);
        Assert.Equal(summary.Revenue - 53000, summary.Result);
        Assert.Equal("Loyer", summary.ByCategory[0].Category);
        Assert.Equal(2, summary.ByCategory.Count);
    }
}

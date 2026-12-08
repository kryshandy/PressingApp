using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Core.Services;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Rapport de fin de journée : chiffres du jour, envoi immédiat (destinataire explicite ou des paramètres), envoi
/// automatique une seule fois par jour, paramètres validés, réservé aux managers, contenu HTML échappé.
/// </summary>
[Collection("Api")]
public class DailyReportApiTests
{
    [Fact]
    public async Task Chiffres_du_jour_et_envoi_immediat()
    {
        using var factory = new ApiFactory();
        PressingApiClient manager = await factory.ManagerAsync();
        PressingApiClient cashier = await factory.CashierAsync();

        DailyReportDto before = (await manager.GetDailyReportAsync())!;
        ClientDto client = await TestData.ClientAsync(cashier, "Bilan");
        OrderDto order = (await cashier.CreateOrderAsync(TestData.Order(client.Id, [await TestData.ShirtsAsync(cashier, 2)], deposit: 1000)))!;
        DailyReportDto after = (await manager.GetDailyReportAsync())!;

        Assert.Equal(DateTime.Today, after.Date);
        Assert.Equal(before.Orders + 1, after.Orders);
        Assert.Equal(before.Items + 2, after.Items);
        Assert.Equal(before.Sales + order.Total, after.Sales);
        Assert.Equal(before.NetRevenue + 1000, after.NetRevenue);
        Assert.Equal(after.NetRevenue, after.ByMethod.Sum(m => m.Amount));

        var sansDestinataire = await Assert.ThrowsAsync<ApiException>(() =>
            manager.SendDailyReportAsync(new SendDailyReportRequest(null, null)));
        Assert.Contains("destinataire", sansDestinataire.Message);

        SendDailyReportResponse sent = (await manager.SendDailyReportAsync(new SendDailyReportRequest(null, "gerant@example.com")))!;
        Assert.Equal(new[] { "gerant@example.com" }, sent.Recipients);
        PagedResult<EmailMessageDto> outbox = (await manager.GetEmailsAsync(pageSize: 50))!;
        Assert.Contains(outbox.Items, m => m.Template == "daily-report" && m.ToEmail == "gerant@example.com" && m.Subject.Contains("bilan"));

        var caissier = await Assert.ThrowsAsync<ApiException>(() => cashier.GetDailyReportAsync());
        Assert.Equal(HttpStatusCode.Forbidden, caissier.StatusCode);
    }

    [Fact]
    public async Task Envoi_automatique_une_seule_fois_par_jour()
    {
        using var factory = new ApiFactory();
        PressingApiClient admin = await factory.AdminAsync();

        foreach (var (key, value) in new[] { (SettingsKeys.DailyReportHour, "24"), (SettingsKeys.DailyReportRecipients, "pas-une-adresse") })
        {
            var ex = await Assert.ThrowsAsync<ApiException>(() => admin.UpdateSettingsAsync(new Dictionary<string, string> { [key] = value }));
            Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        }

        using (IServiceScope scope = factory.Services.CreateScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<DailyReportService>().SendIfDueAsync());   // désactivé par défaut

        await admin.UpdateSettingsAsync(new Dictionary<string, string>
        {
            [SettingsKeys.DailyReportEnabled] = "true",
            [SettingsKeys.DailyReportRecipients] = "gerant@example.com, associe@example.com",
            [SettingsKeys.DailyReportHour] = "0"
        });

        using (IServiceScope scope = factory.Services.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<DailyReportService>().SendIfDueAsync());
        using (IServiceScope scope = factory.Services.CreateScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<DailyReportService>().SendIfDueAsync());   // déjà envoyé aujourd'hui

        PagedResult<EmailMessageDto> outbox = (await admin.GetEmailsAsync(pageSize: 50))!;
        Assert.Equal(2, outbox.Items.Count(m => m.Template == "daily-report"));
    }

    [Fact]
    public void Contenu_html_echappe()
    {
        var report = new DailyReportDto(new DateTime(2026, 12, 8), "<Pressing & Co>", 15000, 0,
            [new DailyMethodDto("Espèces", 15000)], 3, 7, 21000, 2, 4, 1, 50000, 2000, ["Lessive (2 L)"], 0, 0, 0);

        string html = DailyReportService.RenderHtml(report);
        Assert.Contains("&lt;Pressing &amp; Co&gt;", html);
        Assert.DoesNotContain("<Pressing", html);
        Assert.Contains("Lessive (2 L)", DailyReportService.RenderText(report));
    }
}

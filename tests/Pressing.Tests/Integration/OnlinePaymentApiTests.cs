using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Payments;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>Paiement du solde en ligne : routes du portail, webhook signé et relecture du statut (passerelle simulée).</summary>
[Collection("Api")]
public class OnlinePaymentApiTests : IClassFixture<ApiFactory>
{
    private const string Awa = "+225 07 11 22 33 44";
    private const string Koffi = "+225 05 22 33 44 55";
    private static int _counter = 500;

    private readonly ApiFactory _factory;

    public OnlinePaymentApiTests(ApiFactory factory) => _factory = factory;

    private SimulatedPaymentGateway Gateway => _factory.Services.GetRequiredService<SimulatedPaymentGateway>();

    private async Task<(PressingApiClient Portal, int ClientId)> PortalAsync(string identifier)
    {
        PressingApiClient portal = await _factory.PortalClientAsync(identifier);
        return (portal, (await portal.GetProfileAsync())!.Id);
    }

    private async Task<(int Id, string Ticket)> OrderAsync(int clientId, decimal total, decimal paid = 0,
        OrderStatus status = OrderStatus.Deposited)
    {
        int n = Interlocked.Increment(ref _counter);
        using IServiceScope scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();
        var order = new Order
        {
            TicketNumber = $"PRESS-2026-7{n:0000}",
            ClientId = clientId,
            Status = status,
            DueDate = DateTime.Today,
            Total = total,
            PaidAmount = paid
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return (order.Id, order.TicketNumber);
    }

    private async Task<T> InDbAsync<T>(Func<PressingDbContext, Task<T>> action)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<PressingDbContext>());
    }

    private Task<List<Payment>> PaymentsOfAsync(int orderId) =>
        InDbAsync(db => db.Payments.AsNoTracking().Where(p => p.OrderId == orderId).ToListAsync());

    private Task<OnlinePayment> OnlineAsync(int id) =>
        InDbAsync(db => db.OnlinePayments.AsNoTracking().SingleAsync(p => p.Id == id));

    /// <summary>Démarre un paiement dont la transaction reste « pending » tant qu'un test ne la change pas.</summary>
    private async Task<(OnlinePayment Op, int OrderId, string Ticket)> PendingPaymentAsync(string identifier = Awa, decimal total = 5000, decimal paid = 0)
    {
        (PressingApiClient portal, int clientId) = await PortalAsync(identifier);
        (int orderId, string ticket) = await OrderAsync(clientId, total, paid);
        string previous = Gateway.DefaultStatus;
        Gateway.DefaultStatus = "pending";
        try
        {
            StartOnlinePaymentResponse started = (await portal.StartPortalPaymentAsync(orderId))!;
            return (await OnlineAsync(started.Id), orderId, ticket);
        }
        finally
        {
            Gateway.DefaultStatus = previous;
        }
    }

    private async Task<HttpResponseMessage> WebhookAsync(string uuid, string invoice, string status, string amount,
        string? secret = ApiFactory.WebhookSecret, string? signatureOverride = null, bool useHeader = false)
    {
        string signature = signatureOverride ?? CamerPaySignature.Compute(secret ?? "", uuid, invoice, status, amount);
        var fields = new Dictionary<string, string>
        {
            ["uuid"] = uuid, ["invoice_id"] = invoice, ["status"] = status, ["amount"] = amount
        };
        if (!useHeader) fields["signature"] = signature;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/public/payments/camerpay/webhook")
        {
            Content = new FormUrlEncodedContent(fields)
        };
        if (useHeader) request.Headers.Add("X-CamerPay-Signature", signature);
        request.Headers.Add("X-CamerPay-Event-Id", Guid.NewGuid().ToString());
        return await _factory.CreateClient().SendAsync(request);
    }

    // ------------------------------------------------------------------ démarrage

    [Fact]
    public async Task Payer_le_solde_cree_un_paiement_en_attente_et_reutilise_le_paiement_recent()
    {
        (PressingApiClient portal, int clientId) = await PortalAsync(Awa);
        (int orderId, string ticket) = await OrderAsync(clientId, 8000, paid: 3000);
        Gateway.DefaultStatus = "pending";
        try
        {
            StartOnlinePaymentResponse first = (await portal.StartPortalPaymentAsync(orderId, "orange_money"))!;
            StartOnlinePaymentResponse second = (await portal.StartPortalPaymentAsync(orderId, "orange_money"))!;
            Assert.False(string.IsNullOrWhiteSpace(first.PayUrl));
            Assert.Equal(first.Id, second.Id);

            OnlinePayment op = await OnlineAsync(first.Id);
            Assert.Equal(5000m, op.Amount);
            Assert.Equal($"{ticket}-P01", op.InvoiceId);
            Assert.Equal("orange_money", op.Method);
            Assert.Equal(OnlinePaymentStatus.Pending, op.Status);
            Assert.NotNull(op.TransactionUuid);
            Assert.Empty(await PaymentsOfAsync(orderId));
        }
        finally
        {
            Gateway.DefaultStatus = "completed";
        }
    }

    [Fact]
    public async Task Commande_dun_autre_client_donne_404()
    {
        (_, int koffiId) = await PortalAsync(Koffi);
        (PressingApiClient awa, _) = await PortalAsync(Awa);
        (int orderId, _) = await OrderAsync(koffiId, 4000);

        var ex = await Assert.ThrowsAsync<ApiException>(() => awa.StartPortalPaymentAsync(orderId));
        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
        Assert.Empty(await InDbAsync(db => db.OnlinePayments.AsNoTracking().Where(p => p.OrderId == orderId).ToListAsync()));
    }

    [Fact]
    public async Task Solde_nul_ou_commande_annulee_refuses_en_400()
    {
        (PressingApiClient portal, int clientId) = await PortalAsync(Awa);
        (int paidId, _) = await OrderAsync(clientId, 4000, paid: 4000);
        (int cancelledId, _) = await OrderAsync(clientId, 4000, status: OrderStatus.Cancelled);

        var paid = await Assert.ThrowsAsync<ApiException>(() => portal.StartPortalPaymentAsync(paidId));
        var cancelled = await Assert.ThrowsAsync<ApiException>(() => portal.StartPortalPaymentAsync(cancelledId));
        Assert.Equal(HttpStatusCode.BadRequest, paid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, cancelled.StatusCode);
    }

    [Fact]
    public async Task Mode_de_paiement_inconnu_refuse_en_400()
    {
        (PressingApiClient portal, int clientId) = await PortalAsync(Awa);
        (int orderId, _) = await OrderAsync(clientId, 4000);
        var ex = await Assert.ThrowsAsync<ApiException>(() => portal.StartPortalPaymentAsync(orderId, "bitcoin"));
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
    }

    [Fact]
    public async Task Routes_refusent_les_roles_non_autorises()
    {
        (PressingApiClient awa, int clientId) = await PortalAsync(Awa);
        (int orderId, _) = await OrderAsync(clientId, 4000);
        PressingApiClient anonymous = _factory.NewApiClient();
        PressingApiClient cashier = await _factory.CashierAsync();

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Assert.ThrowsAsync<ApiException>(() => anonymous.StartPortalPaymentAsync(orderId))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Assert.ThrowsAsync<ApiException>(() => anonymous.GetOnlinePaymentsAsync())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Assert.ThrowsAsync<ApiException>(() => cashier.StartPortalPaymentAsync(orderId))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Assert.ThrowsAsync<ApiException>(() => cashier.GetOnlinePaymentsAsync())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Assert.ThrowsAsync<ApiException>(() => awa.GetOnlinePaymentsAsync())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Assert.ThrowsAsync<ApiException>(() => awa.CheckOnlinePaymentAsync(1))).StatusCode);
        Assert.NotNull(await (await _factory.ManagerAsync()).GetOnlinePaymentsAsync());
    }

    [Fact]
    public async Task Simulation_desactivee_le_paiement_est_indisponible_en_503()
    {
        (PressingApiClient portal, int clientId) = await PortalAsync(Awa);
        (int orderId, _) = await OrderAsync(clientId, 4000);
        var options = _factory.Services.GetRequiredService<OnlinePaymentOptions>();
        options.SimulationEnabled = false;
        try
        {
            Assert.False((await portal.GetOnlinePaymentConfigAsync())!.Enabled);
            var ex = await Assert.ThrowsAsync<ApiException>(() => portal.StartPortalPaymentAsync(orderId));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
        }
        finally
        {
            options.SimulationEnabled = true;
        }

        Assert.True((await portal.GetOnlinePaymentConfigAsync())!.Enabled);
    }

    // ------------------------------------------------------------------ relecture du statut

    [Fact]
    public async Task Page_de_retour_encaisse_une_seule_fois_en_mobile_money()
    {
        (PressingApiClient portal, int clientId) = await PortalAsync(Awa);
        (int orderId, _) = await OrderAsync(clientId, 6000, paid: 1000);

        StartOnlinePaymentResponse started = (await portal.StartPortalPaymentAsync(orderId))!;
        OnlinePaymentDto first = (await portal.GetPortalPaymentAsync(started.Id))!;
        Assert.Equal(OnlinePaymentStatus.Completed, first.Status);
        Assert.True(first.IsFinal);

        // Relectures répétées (retour du client, tâche de fond, bouton du Desktop) : toujours un seul encaissement.
        await portal.GetPortalPaymentAsync(started.Id);
        PressingApiClient cashier = await _factory.CashierAsync();
        await cashier.CheckOnlinePaymentAsync(started.Id);
        await cashier.CheckOnlinePaymentAsync(started.Id);

        List<Payment> payments = await PaymentsOfAsync(orderId);
        Payment payment = Assert.Single(payments);
        Assert.Equal(5000m, payment.Amount);
        Assert.Equal(PaymentMethod.MobileMoney, payment.Method);
        Assert.Equal((await OnlineAsync(started.Id)).TransactionUuid, payment.Reference);
        Assert.Equal(payment.Id, (await OnlineAsync(started.Id)).PaymentId);

        OrderDto order = (await portal.GetPortalOrderAsync(orderId))!;
        Assert.Equal(6000m, order.PaidAmount);
        Assert.Equal("Paiement en ligne", order.Payments.Single(p => p.Id == payment.Id).StaffName);

        List<OnlinePaymentDto> onOrder = (await cashier.GetOrderOnlinePaymentsAsync(orderId))!;
        Assert.Equal(OnlinePaymentStatus.Completed, Assert.Single(onOrder).Status);
    }

    [Fact]
    public async Task Echec_met_a_jour_le_statut_avec_la_raison_sans_encaisser()
    {
        (PressingApiClient portal, _) = await PortalAsync(Awa);
        (OnlinePayment op, int orderId, _) = await PendingPaymentAsync();
        Gateway.Force(op.TransactionUuid!, "failed", "Solde Mobile Money insuffisant");

        OnlinePaymentDto dto = (await portal.GetPortalPaymentAsync(op.Id))!;
        Assert.Equal(OnlinePaymentStatus.Failed, dto.Status);
        Assert.Equal("Solde Mobile Money insuffisant", dto.FailureReason);
        Assert.Empty(await PaymentsOfAsync(orderId));
    }

    [Fact]
    public async Task Paiement_dun_autre_client_introuvable_en_404()
    {
        (OnlinePayment op, _, _) = await PendingPaymentAsync(Awa);
        (PressingApiClient koffi, _) = await PortalAsync(Koffi);
        Assert.Null(await koffi.GetPortalPaymentAsync(op.Id));
    }

    [Fact]
    public async Task Montant_insuffisant_a_la_relecture_nest_pas_encaisse()
    {
        (PressingApiClient portal, _) = await PortalAsync(Awa);
        (OnlinePayment op, int orderId, _) = await PendingPaymentAsync();
        Gateway.Force(op.TransactionUuid!, "completed", paidAmount: 100);

        OnlinePaymentDto dto = (await portal.GetPortalPaymentAsync(op.Id))!;
        Assert.Equal(OnlinePaymentStatus.AmountMismatch, dto.Status);
        Assert.Empty(await PaymentsOfAsync(orderId));
        Assert.Equal(0m, (await InDbAsync(db => db.Orders.AsNoTracking().SingleAsync(o => o.Id == orderId))).PaidAmount);
    }

    [Fact]
    public async Task Reconciliation_encaisse_les_paiements_en_attente_une_seule_fois()
    {
        (OnlinePayment op, int orderId, _) = await PendingPaymentAsync();
        Gateway.Force(op.TransactionUuid!, "completed");

        using IServiceScope scope = _factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<Pressing.Core.Services.OnlinePaymentService>();
        Assert.True(await service.ReconcilePendingAsync() >= 1);
        await service.ReconcilePendingAsync();

        Assert.Single(await PaymentsOfAsync(orderId));
        Assert.Equal(OnlinePaymentStatus.Completed, (await OnlineAsync(op.Id)).Status);
    }

    // ------------------------------------------------------------------ webhook

    [Fact]
    public async Task Webhook_signature_fausse_401_et_sans_secret_503()
    {
        (OnlinePayment op, int orderId, _) = await PendingPaymentAsync();

        HttpResponseMessage wrong = await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "completed", "5000.00",
            signatureOverride: new string('a', 64));
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        HttpResponseMessage malformed = await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "completed", "5000.00",
            signatureOverride: "pas-hexadecimal");
        Assert.Equal(HttpStatusCode.Unauthorized, malformed.StatusCode);
        // Signature d'un autre statut : refusée (on ne peut pas transformer un échec en succès).
        HttpResponseMessage swapped = await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "completed", "5000.00",
            signatureOverride: CamerPaySignature.Compute(ApiFactory.WebhookSecret, op.TransactionUuid!, op.InvoiceId, "failed", "5000.00"));
        Assert.Equal(HttpStatusCode.Unauthorized, swapped.StatusCode);
        Assert.Empty(await PaymentsOfAsync(orderId));

        var options = _factory.Services.GetRequiredService<OnlinePaymentOptions>();
        string secret = options.WebhookSecret;
        options.WebhookSecret = "";
        try
        {
            HttpResponseMessage none = await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "completed", "5000.00");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, none.StatusCode);
        }
        finally
        {
            options.WebhookSecret = secret;
        }

        Assert.Empty(await PaymentsOfAsync(orderId));
    }

    [Fact]
    public async Task Webhook_signe_encaisse_et_son_rejeu_ne_double_pas()
    {
        (OnlinePayment op, int orderId, _) = await PendingPaymentAsync(total: 7000);

        HttpResponseMessage ok = await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "completed", "7000.00");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("OK", await ok.Content.ReadAsStringAsync());
        // Rejeu (même événement, même statut) et signature passée par l'en-tête : toujours « OK », jamais deux encaissements.
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "completed", "7000.00")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "completed", "7000.00", useHeader: true)).StatusCode);

        Payment payment = Assert.Single(await PaymentsOfAsync(orderId));
        Assert.Equal(7000m, payment.Amount);
        Assert.Equal(PaymentMethod.MobileMoney, payment.Method);
        Assert.Equal(7000m, (await InDbAsync(db => db.Orders.AsNoTracking().SingleAsync(o => o.Id == orderId))).PaidAmount);
    }

    [Fact]
    public async Task Webhook_failed_puis_completed_repris_est_encaisse_une_seule_fois()
    {
        (OnlinePayment op, int orderId, _) = await PendingPaymentAsync();

        await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "failed", "5000.00");
        Assert.Equal(OnlinePaymentStatus.Failed, (await OnlineAsync(op.Id)).Status);
        Assert.Empty(await PaymentsOfAsync(orderId));

        await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "completed", "5000.00");
        await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "completed", "5000.00");
        // Un « failed » tardif ne défait pas un paiement encaissé.
        await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "failed", "5000.00");

        Assert.Single(await PaymentsOfAsync(orderId));
        Assert.Equal(OnlinePaymentStatus.Completed, (await OnlineAsync(op.Id)).Status);
    }

    [Fact]
    public async Task Webhook_montant_insuffisant_nest_pas_encaisse()
    {
        (OnlinePayment op, int orderId, _) = await PendingPaymentAsync(total: 5000);

        HttpResponseMessage response = await WebhookAsync(op.TransactionUuid!, op.InvoiceId, "completed", "1000.00");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(OnlinePaymentStatus.AmountMismatch, (await OnlineAsync(op.Id)).Status);
        Assert.Empty(await PaymentsOfAsync(orderId));
    }

    [Fact]
    public async Task Webhook_facture_inconnue_ou_autre_transaction_ne_change_rien()
    {
        (OnlinePayment op, int orderId, _) = await PendingPaymentAsync();

        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(Guid.NewGuid().ToString(), "FACT-001", "completed", "10000.00")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await WebhookAsync(Guid.NewGuid().ToString(), op.InvoiceId, "completed", "5000.00")).StatusCode);

        Assert.Empty(await PaymentsOfAsync(orderId));
        Assert.Equal(OnlinePaymentStatus.Pending, (await OnlineAsync(op.Id)).Status);
    }
}

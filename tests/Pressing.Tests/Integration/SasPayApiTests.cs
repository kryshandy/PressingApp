using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Payments;
using Pressing.Core.Reports;
using Pressing.Core.Security;
using Pressing.Core.Services;
using Pressing.Tests.Support;
using Pressing.Tests.Unit;

namespace Pressing.Tests.Integration;

/// <summary>
/// SasPay de bout en bout contre l'API en mémoire : la passerelle réelle est branchée sur un FAUX gestionnaire HTTP
/// (aucun appel vers api.saspay.me ni sandbox-api.saspay.me), avec plusieurs fournisseurs actifs à la fois.
/// </summary>
[Collection("Api")]
public class SasPayApiTests : IClassFixture<ApiFactory>
{
    private const string Awa = "+225 07 11 22 33 44";
    private const string Link = "https://link.saspay.me/demo-tests";
    private static int _counter = 700;

    private readonly ApiFactory _baseFactory;

    public SasPayApiTests(ApiFactory factory) => _baseFactory = factory;

    /// <summary>Faux SasPay : sessions créées en mémoire, paiement déclenché à la demande par le test.</summary>
    private sealed class FakeSasPay
    {
        public readonly Dictionary<string, (decimal Amount, string ReturnUrl)> Sessions = new();
        public readonly HashSet<string> Paid = [];
        public StubHandler Handler { get; }

        public FakeSasPay()
        {
            Handler = new StubHandler((request, body) =>
            {
                string path = request.RequestUri!.AbsolutePath;
                if (request.Method == HttpMethod.Post && path.EndsWith("/checkout-sessions/"))
                {
                    using JsonDocument doc = JsonDocument.Parse(body!);
                    string id = Guid.NewGuid().ToString();
                    lock (Sessions)
                        Sessions[id] = (decimal.Parse(doc.RootElement.GetProperty("amount").GetString()!, System.Globalization.CultureInfo.InvariantCulture),
                            doc.RootElement.GetProperty("return_url").GetString()!);
                    return (HttpStatusCode.Created, JsonSerializer.Serialize(new
                    {
                        success = true,
                        data = new { id, checkout_url = $"https://sandbox-checkout.saspay.me/checkout/{id}", status = "PENDING" },
                        code = 201
                    }));
                }

                if (path.EndsWith("/status/"))
                {
                    string id = path.Split('/')[^3];
                    bool paid = Paid.Contains(id);
                    return (HttpStatusCode.OK, JsonSerializer.Serialize(new
                    {
                        success = true,
                        data = new
                        {
                            id, slug = "s", status = paid ? "PAID" : "PENDING",
                            transaction_id = paid ? TransactionOf(id) : null,
                            transaction_status = paid ? "SUCCESS" : "PENDING"
                        }
                    }));
                }

                if (path.EndsWith("/verify/"))
                {
                    string tx = path.Split('/')[^3];
                    string session = Sessions.Keys.First(s => TransactionOf(s) == tx);
                    return (HttpStatusCode.OK, JsonSerializer.Serialize(new
                    {
                        success = true,
                        data = new
                        {
                            message = "ok", id = tx, status = "SUCCESS", currency = "XAF",
                            requested_amount = Sessions[session].Amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                            updated_at = "2026-11-28T10:15:00Z"
                        }
                    }));
                }

                return (HttpStatusCode.NotFound, "{}");
            });
        }

        public static string TransactionOf(string session) =>
            new Guid(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(session))).ToString();
    }

    private sealed class Harness : IDisposable
    {
        public required WebApplicationFactory<Program> Factory { get; init; }
        public required FakeSasPay Sas { get; init; }
        public required OnlinePaymentOptions Options { get; init; }

        public void Dispose() => Factory.Dispose();
    }

    private Harness NewHarness(params string[] providers)
    {
        var sas = new FakeSasPay();
        var options = new OnlinePaymentOptions
        {
            Providers = providers.Length == 0 ? [PaymentProviders.SasPay, PaymentProviders.SasPayLink] : providers,
            SimulationEnabled = true,
            WebUrl = "http://site.test",
            PublicApiUrl = "http://api.test",
            SasPay = new SasPayOptions
            {
                Environment = "sandbox", ApiKey = "sk_test_fakekey", WebhookSecret = ApiFactory.SasPayWebhookSecret,
                PaymentLinkUrl = Link, FallbackEmail = "comptoir@example.test"
            }
        };
        WebApplicationFactory<Program> factory = _baseFactory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<OnlinePaymentOptions>();
            services.AddSingleton(options);
            services.RemoveAll<IPaymentGateway>();
            services.AddSingleton<IPaymentGateway>(_ => new SasPayGateway(new HttpClient(sas.Handler), options, NullLogger<SasPayGateway>.Instance));
        }));
        return new Harness { Factory = factory, Sas = sas, Options = options };
    }

    private static async Task<PressingApiClient> LoginAsync(Harness h, string role)
    {
        var api = new PressingApiClient(h.Factory.CreateClient());
        if (role == "client") await api.LoginClientAsync(Awa, ApiFactory.ClientPassword);
        else if (role == "caisse") await api.LoginStaffAsync("caisse", ApiFactory.CashierPassword);
        else if (role == "manager") await api.LoginStaffAsync("manager", ApiFactory.ManagerPassword);
        return api;
    }

    private static async Task<(int OrderId, int ClientId, string Ticket)> OrderAsync(Harness h, PressingApiClient portal, decimal total, decimal paid = 0)
    {
        int clientId = (await portal.GetProfileAsync())!.Id;
        int n = Interlocked.Increment(ref _counter);
        using IServiceScope scope = h.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();
        var order = new Order
        {
            TicketNumber = $"PRESS-2026-8{n:0000}", ClientId = clientId, Status = OrderStatus.Deposited,
            DueDate = DateTime.Today, Total = total, PaidAmount = paid
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return (order.Id, clientId, order.TicketNumber);
    }

    private static async Task<T> InDbAsync<T>(Harness h, Func<PressingDbContext, Task<T>> action)
    {
        using IServiceScope scope = h.Factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<PressingDbContext>());
    }

    private static Task<List<Payment>> PaymentsOfAsync(Harness h, int orderId) =>
        InDbAsync(h, db => db.Payments.AsNoTracking().Where(p => p.OrderId == orderId).ToListAsync());

    private static Task<OnlinePayment> OnlineAsync(Harness h, int id) =>
        InDbAsync(h, db => db.OnlinePayments.AsNoTracking().SingleAsync(p => p.Id == id));

    private static async Task<HttpResponseMessage> WebhookAsync(
        Harness h, string body, string? secret = ApiFactory.SasPayWebhookSecret, DateTimeOffset? at = null,
        string? signatureOverride = null, string? timestampOverride = null)
    {
        string timestamp = timestampOverride ?? (at ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds().ToString();
        string signature = signatureOverride ?? SasPaySignature.Compute(secret ?? "x", timestamp, Encoding.UTF8.GetBytes(body));
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/public/payments/saspay/webhook")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add(SasPaySignature.SignatureHeader, signature);
        request.Headers.Add(SasPaySignature.TimestampHeader, timestamp);
        request.Headers.Add(SasPaySignature.EventHeader, "transaction.success");
        return await h.Factory.CreateClient().SendAsync(request);
    }

    private const string HookBody = """{"event":"transaction.success","data":{"id":"x","reference":"TXN-1","status":"SUCCESS"}}""";

    // ------------------------------------------------------------------ choix du fournisseur

    [Fact]
    public async Task La_configuration_liste_les_fournisseurs_actifs_dans_l_ordre()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        OnlinePaymentConfigDto config = (await portal.GetOnlinePaymentConfigAsync())!;
        Assert.True(config.Enabled);
        Assert.Equal("saspay", config.Provider);
        Assert.Equal(["saspay", "saspay-link"], config.Providers!.Select(p => p.Id));
        Assert.Equal("SasPay — Mobile Money / carte", config.Providers![0].Label);
        Assert.Equal("Lien SasPay", config.Providers![1].Label);
        Assert.True(config.Providers![1].ManualConfirmation);
        Assert.Null(config.PaymentLinkUrl); // l'adresse du lien n'est donnée qu'au personnel
    }

    [Fact]
    public async Task Choix_d_un_fournisseur_inactif_ou_inconnu_refuse()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        (int orderId, _, _) = await OrderAsync(h, portal, 5000);

        ApiException inactive = await Assert.ThrowsAsync<ApiException>(() => portal.StartPortalPaymentAsync(orderId, provider: "camerpay"));
        Assert.Equal(HttpStatusCode.BadRequest, inactive.StatusCode);
        ApiException unknown = await Assert.ThrowsAsync<ApiException>(() => portal.StartPortalPaymentAsync(orderId, provider: "paypal-direct"));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Empty(h.Sas.Handler.Calls);
        Assert.Empty(await InDbAsync(h, db => db.OnlinePayments.Where(p => p.OrderId == orderId).ToListAsync()));
    }

    [Fact]
    public async Task Payer_avec_saspay_cree_la_session_au_solde_exact_et_garde_le_fournisseur()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        (int orderId, _, string ticket) = await OrderAsync(h, portal, 8000, paid: 3000);

        StartOnlinePaymentResponse started = (await portal.StartPortalPaymentAsync(orderId, provider: "saspay"))!;
        Assert.StartsWith("https://sandbox-checkout.saspay.me/checkout/", started.PayUrl);

        OnlinePayment op = await OnlineAsync(h, started.Id);
        Assert.Equal("saspay", op.Provider);
        Assert.Equal(5000m, op.Amount);
        Assert.Equal($"{ticket}-P01", op.InvoiceId);
        Assert.NotNull(op.TransactionUuid);
        Assert.Equal(5000m, h.Sas.Sessions[op.TransactionUuid!].Amount);
        Assert.Equal("http://site.test/compte/paiements/" + op.Id + "/retour", h.Sas.Sessions[op.TransactionUuid!].ReturnUrl);
        Assert.All(h.Sas.Handler.Calls, c => Assert.Equal("sandbox-api.saspay.me", c.Uri.Host));

        // Deuxième clic : le paiement récent est réutilisé, pas de seconde session.
        StartOnlinePaymentResponse again = (await portal.StartPortalPaymentAsync(orderId, provider: "saspay"))!;
        Assert.Equal(started.Id, again.Id);
        Assert.Single(h.Sas.Sessions);
    }

    // ------------------------------------------------------------------ encaissement unique

    [Fact]
    public async Task Encaissement_unique_malgre_relectures_webhooks_rejoues_et_demandes_simultanees()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        PressingApiClient staff = await LoginAsync(h, "caisse");
        (int orderId, _, _) = await OrderAsync(h, portal, 5000);
        StartOnlinePaymentResponse started = (await portal.StartPortalPaymentAsync(orderId, provider: "saspay"))!;
        OnlinePayment op = await OnlineAsync(h, started.Id);

        // Pas encore payé : la relecture ne change rien.
        Assert.Equal(OnlinePaymentStatus.Pending, (await portal.GetPortalPaymentAsync(started.Id))!.Status);
        Assert.Empty(await PaymentsOfAsync(h, orderId));

        h.Sas.Paid.Add(op.TransactionUuid!);
        await Task.WhenAll(
            portal.GetPortalPaymentAsync(started.Id), staff.CheckOnlinePaymentAsync(started.Id),
            portal.GetPortalPaymentAsync(started.Id), staff.CheckOnlinePaymentAsync(started.Id),
            WebhookAsync(h, HookBody), WebhookAsync(h, HookBody));
        // Webhook rejoué et relectures supplémentaires.
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(h, HookBody)).StatusCode);
        await staff.CheckOnlinePaymentAsync(started.Id);
        await portal.GetPortalPaymentAsync(started.Id);

        OnlinePayment done = await OnlineAsync(h, started.Id);
        Assert.Equal(OnlinePaymentStatus.Completed, done.Status);
        List<Payment> payments = await PaymentsOfAsync(h, orderId);
        Payment single = Assert.Single(payments);
        Assert.Equal(5000m, single.Amount);
        Assert.Equal(PaymentMethod.MobileMoney, single.Method);
        Assert.Contains("SasPay", single.Note);
    }

    [Fact]
    public async Task Sans_webhook_la_relecture_du_statut_suffit()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        (int orderId, _, _) = await OrderAsync(h, portal, 4200);
        StartOnlinePaymentResponse started = (await portal.StartPortalPaymentAsync(orderId, provider: "saspay"))!;
        h.Sas.Paid.Add((await OnlineAsync(h, started.Id)).TransactionUuid!);

        OnlinePaymentDto dto = (await portal.GetPortalPaymentAsync(started.Id))!;
        Assert.Equal(OnlinePaymentStatus.Completed, dto.Status);
        Assert.Equal("saspay", dto.Provider);
        Assert.Single(await PaymentsOfAsync(h, orderId));
    }

    // ------------------------------------------------------------------ webhook

    [Fact]
    public async Task Webhook_valide_declenche_la_relecture_et_encaisse()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        (int orderId, _, _) = await OrderAsync(h, portal, 5000);
        StartOnlinePaymentResponse started = (await portal.StartPortalPaymentAsync(orderId, provider: "saspay"))!;
        h.Sas.Paid.Add((await OnlineAsync(h, started.Id)).TransactionUuid!);

        HttpResponseMessage response = await WebhookAsync(h, HookBody); // route anonyme : aucun jeton
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OnlinePaymentStatus.Completed, (await OnlineAsync(h, started.Id)).Status);
        Assert.Single(await PaymentsOfAsync(h, orderId));
    }

    [Fact]
    public async Task Webhook_un_corps_qui_pretend_payer_n_encaisse_rien_sans_confirmation_de_saspay()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        (int orderId, _, _) = await OrderAsync(h, portal, 5000);
        StartOnlinePaymentResponse started = (await portal.StartPortalPaymentAsync(orderId, provider: "saspay"))!;

        // Signature correcte (secret volé, par hypothèse) mais SasPay ne confirme rien à la relecture : rien n'est encaissé.
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(h, HookBody)).StatusCode);
        Assert.Equal(OnlinePaymentStatus.Pending, (await OnlineAsync(h, started.Id)).Status);
        Assert.Empty(await PaymentsOfAsync(h, orderId));
    }

    [Fact]
    public async Task Webhook_signature_fausse_ou_horodatage_perime_401_et_sans_secret_503()
    {
        using Harness h = NewHarness();
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(h, HookBody, signatureOverride: new string('a', 64))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(h, HookBody, signatureOverride: "pas-de-l-hexa")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(h, HookBody, secret: "autre-secret")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(h, HookBody, at: DateTimeOffset.UtcNow.AddMinutes(-6))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(h, HookBody, at: DateTimeOffset.UtcNow.AddMinutes(6))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(h, HookBody, timestampOverride: "abc")).StatusCode);

        // Signature valide pour un autre corps : refusée.
        string ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        string forOther = SasPaySignature.Compute(ApiFactory.SasPayWebhookSecret, ts, Encoding.UTF8.GetBytes("""{"event":"webhook.test"}"""));
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(h, HookBody, signatureOverride: forOther, timestampOverride: ts)).StatusCode);

        // Sans en-têtes du tout.
        using var bare = new HttpRequestMessage(HttpMethod.Post, "api/public/payments/saspay/webhook") { Content = new StringContent(HookBody) };
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Factory.CreateClient().SendAsync(bare)).StatusCode);

        h.Options.SasPay.WebhookSecret = "";
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await WebhookAsync(h, HookBody)).StatusCode);
    }

    // ------------------------------------------------------------------ lien SasPay fixe

    [Fact]
    public async Task Lien_saspay_reste_a_confirmer_puis_est_encaisse_une_seule_fois_par_un_responsable()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        PressingApiClient cashier = await LoginAsync(h, "caisse");
        PressingApiClient manager = await LoginAsync(h, "manager");
        (int orderId, _, string ticket) = await OrderAsync(h, portal, 6500);

        StartOnlinePaymentResponse started = (await portal.StartPortalPaymentAsync(orderId, provider: "saspay-link"))!;
        Assert.Equal(Link, started.PayUrl);
        Assert.Empty(h.Sas.Handler.Calls); // aucun appel à SasPay : le lien ne passe pas par l'API

        OnlinePaymentDto dto = (await portal.GetPortalPaymentAsync(started.Id))!;
        Assert.Equal(OnlinePaymentStatus.Pending, dto.Status);
        Assert.True(dto.NeedsManualConfirmation);
        Assert.Equal(6500m, dto.Amount);
        Assert.Equal(ticket, dto.TicketNumber);
        await manager.CheckOnlinePaymentAsync(started.Id); // la relecture ne change rien pour un lien
        Assert.Empty(await PaymentsOfAsync(h, orderId));

        // 401 sans session, 403 pour la caisse et pour un client, 400 sans référence.
        using var anonymous = h.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync($"api/online-payments/{started.Id}/confirm", new ConfirmManualPaymentRequest("SP-1"))).StatusCode);
        Assert.True((await Assert.ThrowsAsync<ApiException>(() => cashier.ConfirmOnlinePaymentAsync(started.Id, "SP-1"))).IsForbidden);
        Assert.True((await Assert.ThrowsAsync<ApiException>(() => portal.ConfirmOnlinePaymentAsync(started.Id, "SP-1"))).IsForbidden);
        Assert.Equal(HttpStatusCode.BadRequest, (await Assert.ThrowsAsync<ApiException>(() => manager.ConfirmOnlinePaymentAsync(started.Id, " "))).StatusCode);
        Assert.Empty(await PaymentsOfAsync(h, orderId));

        OnlinePaymentDto confirmed = (await manager.ConfirmOnlinePaymentAsync(started.Id, "SP-REF-0001"))!;
        Assert.Equal(OnlinePaymentStatus.Completed, confirmed.Status);
        Assert.False(confirmed.NeedsManualConfirmation);
        Payment payment = Assert.Single(await PaymentsOfAsync(h, orderId));
        Assert.Equal(6500m, payment.Amount);
        Assert.Equal("SP-REF-0001", payment.Reference);

        // Seconde confirmation (même référence ou autre) : refusée, toujours un seul encaissement ; audit présent.
        Assert.Equal(HttpStatusCode.BadRequest, (await Assert.ThrowsAsync<ApiException>(() => manager.ConfirmOnlinePaymentAsync(started.Id, "SP-REF-0002"))).StatusCode);
        await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ =>
        {
            try { await manager.ConfirmOnlinePaymentAsync(started.Id, "SP-REF-0001"); }
            catch (ApiException) { /* attendu : déjà confirmé */ }
        }));
        Assert.Single(await PaymentsOfAsync(h, orderId));
        Assert.True(await InDbAsync(h, db => db.AuditLogs.AnyAsync(a => a.Action == "online-payment-manual-confirm" && a.Details!.Contains("SP-REF-0001"))));
    }

    [Fact]
    public async Task Une_reference_saspay_ne_confirme_qu_un_seul_paiement_et_un_paiement_saspay_ne_se_confirme_pas_a_la_main()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        PressingApiClient manager = await LoginAsync(h, "manager");
        (int firstOrder, _, _) = await OrderAsync(h, portal, 1000);
        (int secondOrder, _, _) = await OrderAsync(h, portal, 2000);
        (int apiOrder, _, _) = await OrderAsync(h, portal, 3000);

        int first = (await portal.StartPortalPaymentAsync(firstOrder, provider: "saspay-link"))!.Id;
        int second = (await portal.StartPortalPaymentAsync(secondOrder, provider: "saspay-link"))!.Id;
        await manager.ConfirmOnlinePaymentAsync(first, "SP-SHARED");
        Assert.Equal(HttpStatusCode.BadRequest, (await Assert.ThrowsAsync<ApiException>(() => manager.ConfirmOnlinePaymentAsync(second, "SP-SHARED"))).StatusCode);
        Assert.Empty(await PaymentsOfAsync(h, secondOrder));

        int automatic = (await portal.StartPortalPaymentAsync(apiOrder, provider: "saspay"))!.Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await Assert.ThrowsAsync<ApiException>(() => manager.ConfirmOnlinePaymentAsync(automatic, "SP-HAND"))).StatusCode);
        Assert.Empty(await PaymentsOfAsync(h, apiOrder));
    }

    // ------------------------------------------------------------------ paiement au comptoir (QR du Desktop)

    [Fact]
    public async Task Le_personnel_demarre_un_paiement_par_QR_et_les_droits_sont_controles()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        PressingApiClient cashier = await LoginAsync(h, "caisse");
        (int orderId, _, _) = await OrderAsync(h, portal, 3000, paid: 500);

        StartOnlinePaymentResponse started = (await cashier.StartStaffOnlinePaymentAsync(orderId, "saspay"))!;
        Assert.StartsWith("https://sandbox-checkout.saspay.me/checkout/", started.PayUrl);
        OnlinePayment op = await OnlineAsync(h, started.Id);
        Assert.Equal(2500m, op.Amount);
        Assert.True(await InDbAsync(h, db => db.AuditLogs.AnyAsync(a => a.Action == "online-payment-start" && a.Actor != "Awa" && a.EntityType == nameof(OnlinePayment) && a.EntityId == started.Id.ToString())));

        h.Sas.Paid.Add(op.TransactionUuid!);
        Assert.Equal(OnlinePaymentStatus.Completed, (await cashier.CheckOnlinePaymentAsync(started.Id))!.Status);
        await cashier.CheckOnlinePaymentAsync(started.Id);
        Assert.Single(await PaymentsOfAsync(h, orderId));

        using var anonymous = h.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync($"api/orders/{orderId}/online-payments", new StartOnlinePaymentRequest(Provider: "saspay"))).StatusCode);
        var clientCall = await Assert.ThrowsAsync<ApiException>(() => portal.StartStaffOnlinePaymentAsync(orderId, "saspay"));
        Assert.True(clientCall.IsForbidden || clientCall.IsUnauthorized);

        // L'adresse du lien n'est donnée qu'au personnel.
        OnlinePaymentConfigDto staffConfig = (await cashier.GetStaffOnlinePaymentConfigAsync())!;
        Assert.Equal(Link, staffConfig.PaymentLinkUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("api/online-payments/config")).StatusCode);
    }

    // ------------------------------------------------------------------ jeton « pay » (QR du reçu et du site)

    private static string TokenFor(Harness h, int orderId, int clientId) =>
        h.Factory.Services.GetRequiredService<TokenService>().CreatePayToken(orderId, clientId);

    [Fact]
    public async Task Jeton_pay_ouvre_la_page_et_demarre_un_paiement_de_sa_commande_uniquement()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        (int orderId, int clientId, string ticket) = await OrderAsync(h, portal, 7000, paid: 2000);
        (int otherOrder, _, _) = await OrderAsync(h, portal, 9000);
        string token = TokenFor(h, orderId, clientId);
        var anonymous = new PressingApiClient(h.Factory.CreateClient());

        PayLinkInfoDto info = (await anonymous.GetPayLinkInfoAsync(token))!;
        Assert.Equal(ticket, info.TicketNumber);
        Assert.Equal(5000m, info.Balance);
        Assert.True(info.CanPay);
        Assert.Equal(["saspay", "saspay-link"], info.Providers.Select(p => p.Id));

        // Ouvrir la page ne crée rien ; le paiement naît à la validation, avec une adresse de retour vers /payer/retour.
        Assert.Empty(await InDbAsync(h, db => db.OnlinePayments.Where(p => p.OrderId == orderId).ToListAsync()));
        StartOnlinePaymentResponse started = (await anonymous.StartPayLinkAsync(token, "saspay"))!;
        OnlinePayment op = await OnlineAsync(h, started.Id);
        Assert.Equal(orderId, op.OrderId);
        Assert.Equal(5000m, op.Amount);
        Assert.StartsWith("http://site.test/payer/retour/" + op.Id + "?t=", h.Sas.Sessions[op.TransactionUuid!].ReturnUrl);

        h.Sas.Paid.Add(op.TransactionUuid!);
        PayLinkPaymentDto status = (await anonymous.GetPayLinkPaymentAsync(token, started.Id))!;
        Assert.Equal(OnlinePaymentStatus.Completed, status.Status);
        await anonymous.GetPayLinkPaymentAsync(token, started.Id);
        Assert.Single(await PaymentsOfAsync(h, orderId));

        // Un paiement d'une autre commande n'est pas lisible avec ce jeton.
        PressingApiClient other = new(h.Factory.CreateClient());
        await other.LoginClientAsync(Awa, ApiFactory.ClientPassword);
        int foreign = (await other.StartPortalPaymentAsync(otherOrder, provider: "saspay"))!.Id;
        Assert.Null(await anonymous.GetPayLinkPaymentAsync(token, foreign));

        // Commande soldée : la page l'indique et ne propose plus rien.
        PayLinkInfoDto settled = (await anonymous.GetPayLinkInfoAsync(token))!;
        Assert.False(settled.CanPay);
        Assert.Empty(settled.Providers);
        ApiException tooLate = await Assert.ThrowsAsync<ApiException>(() => anonymous.StartPayLinkAsync(token, "saspay"));
        Assert.Equal(HttpStatusCode.BadRequest, tooLate.StatusCode);
    }

    [Fact]
    public async Task Jeton_pay_invalide_expire_ou_d_un_autre_type_est_refuse()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        (int orderId, int clientId, _) = await OrderAsync(h, portal, 7000);
        var anonymous = new PressingApiClient(h.Factory.CreateClient());
        var tokens = h.Factory.Services.GetRequiredService<TokenService>();

        // Expiré (fabriqué à la main, avec la vraie clé de test) et falsifié.
        string expired = ManualToken("pay", orderId, clientId, DateTime.UtcNow.AddDays(-2), DateTime.UtcNow.AddDays(-1));
        string valid = tokens.CreatePayToken(orderId, clientId);
        string tampered = valid[..^3] + (valid[^3] == 'A' ? "BBB" : "AAA");
        // Autres types de jetons du système : refusés ici.
        string feedback = tokens.CreateFeedbackToken(orderId, clientId);
        string unsubscribe = tokens.CreateUnsubscribeToken(clientId);
        string clientToken = (await new PressingApiClient(h.Factory.CreateClient()).LoginClientAsync(Awa, ApiFactory.ClientPassword))!.Token;

        foreach (string bad in new[] { expired, tampered, feedback, unsubscribe, clientToken, "n-importe-quoi", "" })
        {
            ApiException read = await Assert.ThrowsAsync<ApiException>(() => anonymous.GetPayLinkInfoAsync(bad));
            Assert.Equal(HttpStatusCode.BadRequest, read.StatusCode);
            ApiException start = await Assert.ThrowsAsync<ApiException>(() => anonymous.StartPayLinkAsync(bad, "saspay"));
            Assert.Equal(HttpStatusCode.BadRequest, start.StatusCode);
        }

        Assert.Empty(await InDbAsync(h, db => db.OnlinePayments.Where(p => p.OrderId == orderId).ToListAsync()));
        Assert.Null(tokens.ReadPayToken(expired));
        Assert.Null(tokens.ReadPayToken(feedback));
        Assert.Equal((orderId, clientId), tokens.ReadPayToken(valid));
    }

    [Fact]
    public async Task Le_jeton_pay_n_ouvre_aucune_autre_route_authentifiee()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        (int orderId, int clientId, _) = await OrderAsync(h, portal, 7000);
        string token = TokenFor(h, orderId, clientId);

        foreach (string url in new[] { "api/portal/orders", "api/portal/profile", "api/orders", "api/clients", "api/online-payments", "api/portal/payments/config", $"api/portal/orders/{orderId}/pay-link" })
        {
            using HttpClient http = h.Factory.CreateClient();
            http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            HttpResponseMessage response = await http.GetAsync(url);
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{url} a répondu {(int)response.StatusCode} avec un jeton « pay »");
        }

        using HttpClient post = h.Factory.CreateClient();
        post.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await post.PostAsJsonAsync($"api/portal/orders/{orderId}/pay", new StartOnlinePaymentRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await post.PostAsJsonAsync($"api/online-payments/1/confirm", new ConfirmManualPaymentRequest("SP-X"))).StatusCode);
    }

    private static string ManualToken(string type, int orderId, int clientId, DateTime notBefore, DateTime expires)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("tests-only-jwt-key-0123456789-abcdefghijklmnopqrstuvwxyz"));
        var jwt = new JwtSecurityToken("pressing-eclat", "pressing-clients",
            [new Claim("order_id", orderId.ToString()), new Claim("client_id", clientId.ToString()), new Claim("token_type", type)],
            notBefore, expires, new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }

    // ------------------------------------------------------------------ QR : contenu attendu

    [Fact]
    public async Task Le_QR_du_solde_pointe_vers_l_adresse_stable_du_site_et_disparait_une_fois_soldee()
    {
        using Harness h = NewHarness();
        PressingApiClient portal = await LoginAsync(h, "client");
        (int orderId, int clientId, _) = await OrderAsync(h, portal, 7000, paid: 1000);

        string url = (await portal.GetPortalPayLinkAsync(orderId))!.Url!;
        Assert.StartsWith("http://site.test/payer/", url);
        string token = url["http://site.test/payer/".Length..];
        Assert.Equal((orderId, clientId), h.Factory.Services.GetRequiredService<TokenService>().ReadPayToken(token));

        // Le QR (PNG) encode exactement cette adresse : même matrice de modules que le QR attendu.
        byte[] png = PaymentQr.Png(url);
        Assert.Equal(png, PaymentQr.Png(url));
        Assert.NotEqual(png, PaymentQr.Png(url + "x"));
        Assert.StartsWith("data:image/png;base64,", PaymentQr.DataUri(url));

        // Le reçu PDF porte le QR tant qu'il y a un solde (le PDF est plus volumineux qu'avec une commande soldée).
        var builder = h.Factory.Services.GetRequiredService<PayLinkBuilder>();
        Order withBalance = await InDbAsync(h, db => db.Orders.Include(o => o.Client).Include(o => o.Items).Include(o => o.Payments).SingleAsync(o => o.Id == orderId));
        Assert.Equal(url[..url.LastIndexOf('/')], builder.BuildUrl(withBalance)![..builder.BuildUrl(withBalance)!.LastIndexOf('/')]);
        var shop = new ShopInfo("Pressing Éclat", "Pressing Éclat SARL", "Rue 1", "Abidjan", "+225 00", "+225 00", "contact@example.test", "Slogan", "FCFA", "Merci", "8h-18h");
        var receipts = h.Factory.Services.CreateScope().ServiceProvider.GetRequiredService<ReceiptService>();
        byte[] without = receipts.GeneratePdf(withBalance, shop);
        byte[] with = receipts.GeneratePdf(withBalance, shop, builder.BuildUrl(withBalance));
        Assert.True(with.Length > without.Length, "le reçu avec QR « payer le solde » doit être plus riche");

        withBalance.PaidAmount = withBalance.Total;
        Assert.Null(builder.BuildUrl(withBalance));
        withBalance.PaidAmount = 0;
        withBalance.Status = OrderStatus.Cancelled;
        Assert.Null(builder.BuildUrl(withBalance));
    }
}

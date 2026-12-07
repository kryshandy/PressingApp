using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Pressing.Core.Options;
using Pressing.Core.Payments;
using Pressing.Core.Services;

namespace Pressing.Tests.Unit;

public class CamerPayTests
{
    private const string Secret = "test_secret_key_123";
    private const string Uuid = "5add2319-f71b-4f2d-a4f4-97fe0d11c1d4";
    private const string OfficialSignature = "feab3068de64a00e07ecddc6990570a621eb3d725f9efb728b6a9ca2e455bc37";

    [Fact]
    public void Signature_du_vecteur_officiel()
    {
        Assert.Equal(OfficialSignature, CamerPaySignature.Compute(Secret, Uuid, "FACT-001", "completed", "10000.00"));
        Assert.True(CamerPaySignature.IsValid(Secret, Uuid, "FACT-001", "completed", "10000.00", OfficialSignature));
        Assert.True(CamerPaySignature.IsValid(Secret, Uuid, "FACT-001", "completed", "10000.00", OfficialSignature.ToUpperInvariant()));
    }

    [Theory]
    [InlineData("FACT-002", "completed", "10000.00")]
    [InlineData("FACT-001", "failed", "10000.00")]
    [InlineData("FACT-001", "completed", "10000.01")]
    public void Signature_refuse_toute_donnee_modifiee(string invoice, string status, string amount) =>
        Assert.False(CamerPaySignature.IsValid(Secret, Uuid, invoice, status, amount, OfficialSignature));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("zz")]
    [InlineData("feab")]
    public void Signature_absente_ou_mal_formee_refusee(string? supplied) =>
        Assert.False(CamerPaySignature.IsValid(Secret, Uuid, "FACT-001", "completed", "10000.00", supplied));

    [Fact]
    public void Signature_sans_secret_refusee() =>
        Assert.False(CamerPaySignature.IsValid("", Uuid, "FACT-001", "completed", "10000.00", OfficialSignature));

    [Fact]
    public void Statut_a_plat_avec_montant_en_chaine()
    {
        GatewayStatusResult r = CamerPayGateway.ParseStatus(
            """{"success":true,"transaction_uuid":"abc","status":"completed","payment_method":"orange_money","amount":"150.00","currency":"XAF","paid_at":"2026-11-28T10:15:00Z","pay_url":"https://x/pay/abc"}""");
        Assert.True(r.Reachable);
        Assert.Equal("completed", r.Status);
        Assert.Equal(150m, r.Amount);
        Assert.Equal("orange_money", r.Method);
        Assert.NotNull(r.PaidAt);
    }

    [Fact]
    public void Statut_imbrique_avec_montant_nombre()
    {
        GatewayStatusResult r = CamerPayGateway.ParseStatus(
            """{"success":true,"transaction":{"uuid":"abc","status":"Failed","amount":2500,"failure_reason":"Solde insuffisant"}}""");
        Assert.Equal("failed", r.Status);
        Assert.Equal(2500m, r.Amount);
        Assert.Equal("Solde insuffisant", r.FailureReason);
        Assert.Null(r.PaidAt);
    }

    [Theory]
    [InlineData("""{"success":false}""")]
    [InlineData("pas du json")]
    [InlineData("[]")]
    public void Statut_inexploitable_est_injoignable(string json) =>
        Assert.False(CamerPayGateway.ParseStatus(json).Reachable);

    [Theory]
    [InlineData("150.00", 150)]
    [InlineData("10000", 10000)]
    [InlineData("1234.5", 1234.5)]
    public void Montant_texte_analyse(string text, double expected) =>
        Assert.Equal((decimal)expected, CamerPayGateway.ParseAmount(text));

    [Fact]
    public void Montant_illisible_est_nul() => Assert.Null(CamerPayGateway.ParseAmount("beaucoup"));

    [Theory]
    [InlineData("690000001", "+237 690 00 00 01")]
    [InlineData("+237 690 00 00 01", "+237 690 00 00 01")]
    [InlineData("00237690000001", "+237 690 00 00 01")]
    [InlineData("0711223344", null)]
    [InlineData("", null)]
    public void Telephone_au_format_camerpay(string phone, string? expected) =>
        Assert.Equal(expected, OnlinePaymentService.FormatPhone(phone));

    // ------------------------------------------------------------------ passerelle HTTP (réponses simulées)

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static (CamerPayGateway Gateway, StubHandler Handler) Gateway(HttpStatusCode status, string body)
    {
        var handler = new StubHandler(status, body);
        var options = new OnlinePaymentOptions { Provider = "camerpay", ApiToken = "jeton-secret-de-test" };
        return (new CamerPayGateway(new HttpClient(handler), options, NullLogger<CamerPayGateway>.Instance), handler);
    }

    private static GatewayInitiateRequest Request() => new(
        5000, "XAF", "PRESS-2026-00012-P01", "orange_money", "+237 690 00 00 01", null, "Awa Koné",
        "https://api.exemple.cm/api/public/payments/camerpay/webhook", "https://site.exemple.cm/compte/paiements/1/retour");

    [Fact]
    public async Task Creation_envoie_le_jeton_et_les_champs_attendus()
    {
        (CamerPayGateway gateway, StubHandler handler) = Gateway(HttpStatusCode.Created,
            """{"success":true,"transaction_uuid":"u-1","status":"pending","pay_url":"https://camerpay.biz/sandbox/simulate/u-1","redirect_url":"https://x","message":"Transaction créée."}""");

        GatewayInitiateResult result = await gateway.InitiateAsync(Request());

        Assert.True(result.Ok);
        Assert.Equal("u-1", result.TransactionUuid);
        Assert.Contains("/sandbox/simulate/", result.PayUrl);
        Assert.Equal("Bearer", handler.Last!.Headers.Authorization!.Scheme);
        Assert.Equal("https://camerpay.biz/api/payment/initiate", handler.Last.RequestUri!.ToString());
        Assert.Contains("\"merchant_invoice_id\":\"PRESS-2026-00012-P01\"", handler.LastBody);
        Assert.Contains("\"payment_method\":\"orange_money\"", handler.LastBody);
        Assert.Contains("\"idempotency_key\":\"PRESS-2026-00012-P01\"", handler.LastBody);
        Assert.DoesNotContain("jeton-secret-de-test", handler.LastBody);
    }

    [Fact]
    public async Task Refus_422_donne_un_message_francais_sans_le_jeton()
    {
        (CamerPayGateway gateway, _) = Gateway(HttpStatusCode.UnprocessableEntity,
            """{"message":"The given data was invalid.","errors":{"merchant_return_url":["Le champ doit être une URL https."]}}""");

        GatewayInitiateResult result = await gateway.InitiateAsync(Request());

        Assert.False(result.Ok);
        Assert.Contains("https", result.Error);
        Assert.Contains("merchant_return_url", result.Error);
        Assert.DoesNotContain("jeton-secret-de-test", result.Error);
    }

    [Fact]
    public async Task Erreur_serveur_donne_un_message_generique()
    {
        (CamerPayGateway gateway, _) = Gateway(HttpStatusCode.InternalServerError, """{"success":false,"message":"INTERNAL_ERROR"}""");
        GatewayInitiateResult result = await gateway.InitiateAsync(Request());
        Assert.False(result.Ok);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public async Task Statut_inconnu_404_est_trouve_faux_mais_joignable()
    {
        (CamerPayGateway gateway, _) = Gateway(HttpStatusCode.NotFound, """{"success":false}""");
        GatewayStatusResult result = await gateway.GetStatusAsync("inconnu");
        Assert.True(result.Reachable);
        Assert.False(result.Found);
    }

    [Fact]
    public async Task Statut_lu_a_plat_via_http()
    {
        (CamerPayGateway gateway, StubHandler handler) = Gateway(HttpStatusCode.OK,
            """{"success":true,"transaction_uuid":"u-1","status":"processing","payment_method":null,"amount":"5000.00","currency":"XAF","paid_at":null,"pay_url":"x"}""");
        GatewayStatusResult result = await gateway.GetStatusAsync("u-1");
        Assert.Equal("processing", result.Status);
        Assert.Equal(5000m, result.Amount);
        Assert.EndsWith("/payment/u-1/status", handler.Last!.RequestUri!.AbsolutePath);
    }

    // ------------------------------------------------------------------ passerelle simulée

    [Fact]
    public async Task Passerelle_simulee_complete_par_defaut_et_obeit_a_Force()
    {
        var gateway = new SimulatedPaymentGateway(new OnlinePaymentOptions { SimulationEnabled = true });
        GatewayInitiateResult started = await gateway.InitiateAsync(Request());
        Assert.True(started.Ok);
        Assert.Equal(Request().ReturnUrl, started.PayUrl);

        Assert.Equal("completed", (await gateway.GetStatusAsync(started.TransactionUuid!)).Status);
        gateway.Force(started.TransactionUuid!, "failed", "Refusé");
        GatewayStatusResult failed = await gateway.GetStatusAsync(started.TransactionUuid!);
        Assert.Equal("failed", failed.Status);
        Assert.Equal("Refusé", failed.FailureReason);
        Assert.False((await gateway.GetStatusAsync("autre")).Found);
    }

    [Fact]
    public async Task Passerelle_simulee_refuse_si_la_simulation_est_desactivee()
    {
        var gateway = new SimulatedPaymentGateway(new OnlinePaymentOptions { SimulationEnabled = false });
        Assert.False((await gateway.InitiateAsync(Request())).Ok);
    }
}

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Pressing.Core.Options;
using Pressing.Core.Payments;
using Pressing.Core.Services;

namespace Pressing.Tests.Unit;

/// <summary>Faux gestionnaire HTTP : aucune requête réelle ne part jamais vers SasPay (production ou sandbox).</summary>
public sealed class StubHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, string?, (HttpStatusCode, string)> _respond;

    public StubHandler(Func<HttpRequestMessage, string?, (HttpStatusCode, string)> respond) => _respond = respond;

    public List<(HttpMethod Method, Uri Uri, string? Body, HttpRequestMessage Request)> Calls { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (Calls) Calls.Add((request.Method, request.RequestUri!, body, request));
        (HttpStatusCode status, string text) = _respond(request, body);
        return new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
    }
}

public class SasPayTests
{
    private const string Secret = "whsec_documentation_example";
    private const string Timestamp = "1767225600";

    // Vecteur construit d'après https://docs.saspay.me/api-reference/webhooks :
    // HMAC-SHA256(secret, "{timestamp}.{corps brut}") en hexadécimal minuscule.
    private const string Body = """{"event":"transaction.success","data":{"id":"9c3f2a10-4b7e-4f1a-9d2e-9b6a7c1e4a02","reference":"TXN-20260812-000512","status":"SUCCESS","amount":"2500.00","currency":"XAF"}}""";
    private const string Expected = "87cf1dd1366ec237569d3fc9c0286c64f60908c78dce939b9cbf55fac87f24cf";

    private static readonly DateTimeOffset SentAt = DateTimeOffset.FromUnixTimeSeconds(1767225600);

    private static byte[] Raw(string text) => Encoding.UTF8.GetBytes(text);

    // ------------------------------------------------------------------ signature du webhook

    [Fact]
    public void Signature_du_vecteur_construit_d_apres_la_documentation()
    {
        Assert.Equal(Expected, SasPaySignature.Compute(Secret, Timestamp, Raw(Body)));
        // Même résultat avec l'implémentation de référence « timestamp.body ».
        string reference = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(Timestamp + "." + Body))).ToLowerInvariant();
        Assert.Equal(Expected, reference);
        Assert.True(SasPaySignature.IsValid(Secret, Timestamp, Raw(Body), Expected, SentAt));
        Assert.True(SasPaySignature.IsValid(Secret, Timestamp, Raw(Body), Expected.ToUpperInvariant(), SentAt));
    }

    [Fact]
    public void Signature_refuse_corps_modifie_secret_different_ou_horodatage_modifie()
    {
        Assert.False(SasPaySignature.IsValid(Secret, Timestamp, Raw(Body.Replace("2500.00", "1.00")), Expected, SentAt));
        Assert.False(SasPaySignature.IsValid("autre_secret", Timestamp, Raw(Body), Expected, SentAt));
        Assert.False(SasPaySignature.IsValid(Secret, "1767225601", Raw(Body), Expected, SentAt));
        // Corps « re-sérialisé » (espaces) : la signature porte sur les octets reçus.
        Assert.False(SasPaySignature.IsValid(Secret, Timestamp, Raw(Body.Replace(",\"data\"", ", \"data\"")), Expected, SentAt));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("zz")]
    [InlineData("87cf")]
    public void Signature_absente_ou_mal_formee_refusee(string? supplied) =>
        Assert.False(SasPaySignature.IsValid(Secret, Timestamp, Raw(Body), supplied, SentAt));

    [Fact]
    public void Signature_sans_secret_ou_sans_horodatage_refusee()
    {
        Assert.False(SasPaySignature.IsValid("", Timestamp, Raw(Body), Expected, SentAt));
        Assert.False(SasPaySignature.IsValid(Secret, null, Raw(Body), Expected, SentAt));
        Assert.False(SasPaySignature.IsValid(Secret, "pas-un-nombre", Raw(Body), Expected, SentAt));
    }

    [Fact]
    public void Tolerance_de_5_minutes_sur_l_horodatage()
    {
        Assert.True(SasPaySignature.IsValid(Secret, Timestamp, Raw(Body), Expected, SentAt.AddSeconds(299)));
        Assert.True(SasPaySignature.IsValid(Secret, Timestamp, Raw(Body), Expected, SentAt.AddSeconds(-299)));
        Assert.False(SasPaySignature.IsValid(Secret, Timestamp, Raw(Body), Expected, SentAt.AddSeconds(301)));
        Assert.False(SasPaySignature.IsValid(Secret, Timestamp, Raw(Body), Expected, SentAt.AddSeconds(-301)));
    }

    // ------------------------------------------------------------------ URL de base et garde-fou

    private static OnlinePaymentOptions Options(string environment, string key, string link = "") => new()
    {
        Providers = [PaymentProviders.SasPay, PaymentProviders.SasPayLink],
        SasPay = new SasPayOptions { Environment = environment, ApiKey = key, PaymentLinkUrl = link, WebhookSecret = Secret }
    };

    [Theory]
    [InlineData("sandbox", "sk_test_xxxxxxxx", "https://sandbox-api.saspay.me/api/v1")]
    [InlineData("sandbox", "sk_live_xxxxxxxx", "https://sandbox-api.saspay.me/api/v1")] // le préfixe de la clé ne décide de rien
    [InlineData("production", "sk_live_xxxxxxxx", "https://api.saspay.me/api/v1")]
    [InlineData("production", "autre_forme_de_cle", "https://api.saspay.me/api/v1")]
    [InlineData("", "sk_live_xxxxxxxx", "https://sandbox-api.saspay.me/api/v1")]
    public void L_url_de_base_est_deduite_de_l_environnement_jamais_de_la_cle(string environment, string key, string expected)
    {
        var settings = new SasPayOptions { Environment = string.IsNullOrEmpty(environment) ? "sandbox" : environment, ApiKey = key };
        Assert.Equal(expected, settings.BaseUrl);
    }

    [Fact]
    public void Garde_fou_cle_de_test_refusee_en_production()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Options("production", "sk_test_xxxxxxxx").SasPay.Validate());
        Assert.Contains("sk_test_", ex.Message);
        Assert.DoesNotContain("xxxxxxxx", ex.Message); // la clé n'apparaît jamais dans l'erreur

        // Sandbox : toute clé est acceptée ; production avec une clé live : acceptée.
        Options("sandbox", "sk_test_xxxxxxxx").SasPay.Validate();
        Options("sandbox", "sk_live_xxxxxxxx").SasPay.Validate();
        Options("production", "sk_live_xxxxxxxx").SasPay.Validate();
        Assert.Throws<InvalidOperationException>(() => Options("pre-production", "sk_live_xxxxxxxx").SasPay.Validate());
    }

    // ------------------------------------------------------------------ fournisseurs actifs

    [Fact]
    public void Fournisseurs_actifs_selon_les_identifiants()
    {
        // Rien n'est configuré : aucun fournisseur actif (jamais de simulation par défaut).
        Assert.Empty(Options("sandbox", "").ActiveProviders);
        Assert.False(Options("sandbox", "").IsEnabled);

        var both = Options("sandbox", "sk_test_xxxxxxxx", "https://link.saspay.me/xxxx");
        Assert.Equal([PaymentProviders.SasPay, PaymentProviders.SasPayLink], both.ActiveProviders);
        Assert.True(both.IsProviderActive("SasPay"));
        Assert.False(both.IsProviderActive("camerpay"));

        // PAYMENT_PROVIDER seul : comportement historique.
        var legacy = new OnlinePaymentOptions { Provider = "camerpay", ApiToken = "jeton" };
        Assert.Equal(["camerpay"], legacy.ActiveProviders);
        Assert.True(legacy.IsCamerPay);
        Assert.False(new OnlinePaymentOptions { Provider = "camerpay" }.IsEnabled);
        Assert.False(new OnlinePaymentOptions { Provider = "simulated" }.IsEnabled);
        Assert.True(new OnlinePaymentOptions { Provider = "simulated", SimulationEnabled = true }.IsEnabled);

        // Mode « fournisseurs simulés » : tout est simulé, même si des identifiants existent.
        var demo = new OnlinePaymentOptions
        {
            Providers = ["simulated", "camerpay", "saspay", "saspay-link"], SimulationEnabled = true,
            ApiToken = "jeton", SasPay = new SasPayOptions { ApiKey = "sk_live_xxxxxxxx" }
        };
        Assert.True(demo.SimulateMissing);
        Assert.Equal(["camerpay", "saspay", "saspay-link"], demo.ActiveProviders);
    }

    [Fact]
    public void Adresse_du_webhook_utilise_PRESSING_PUBLIC_WEBHOOK_URL_sinon_l_adresse_publique_de_l_api()
    {
        var options = new OnlinePaymentOptions { PublicApiUrl = "https://api.example.test/" };
        Assert.Equal("https://api.example.test/api/public/payments/saspay/webhook", options.SasPayWebhookUrl);
        options.SasPay.PublicWebhookUrl = "https://demo.ngrok-free.app";
        Assert.Equal("https://demo.ngrok-free.app/api/public/payments/saspay/webhook", options.SasPayWebhookUrl);
    }

    // ------------------------------------------------------------------ passerelle (faux HTTP)

    private const string SessionId = "c9a17e2c-4b1a-4f0e-9c3d-2a1b3c4d5e6f";
    private const string TransactionId = "9c3f2a10-4b7e-4f1a-9d2e-9b6a7c1e4a02";

    private static SasPayGateway Gateway(OnlinePaymentOptions options, StubHandler handler) =>
        new(new HttpClient(handler), options, NullLogger<SasPayGateway>.Instance);

    private static GatewayInitiateRequest Request(string? email = "awa@example.com") => new(
        5000m, "XAF", "PRESS-2026-00012-P01", null, "+2376 90000001".Replace(" ", ""), email, "Awa Koné",
        "https://api.example.test/hook", "https://site.example.test/compte/paiements/7/retour");

    private static (HttpStatusCode, string) Envelope(object data) =>
        (HttpStatusCode.OK, JsonSerializer.Serialize(new { success = true, data, code = 200 }));

    [Fact]
    public async Task Creation_de_session_sandbox_sans_idempotency_key_avec_enveloppe()
    {
        var handler = new StubHandler((_, _) => (HttpStatusCode.Created, JsonSerializer.Serialize(new
        {
            success = true,
            data = new { id = SessionId, checkout_url = "https://sandbox-checkout.saspay.me/checkout/abc", status = "PENDING" },
            code = 201
        })));
        GatewayInitiateResult result = await Gateway(Options("sandbox", "sk_live_xxxxxxxx"), handler).InitiateAsync(Request());

        Assert.True(result.Ok);
        Assert.Equal(SessionId, result.TransactionUuid);
        Assert.Equal("https://sandbox-checkout.saspay.me/checkout/abc", result.PayUrl);

        var call = Assert.Single(handler.Calls);
        Assert.Equal(HttpMethod.Post, call.Method);
        Assert.Equal("sandbox-api.saspay.me", call.Uri.Host); // jamais api.saspay.me en sandbox, quelle que soit la clé
        Assert.Equal("/api/v1/checkout-sessions/", call.Uri.AbsolutePath);
        Assert.Equal("Bearer", call.Request.Headers.Authorization!.Scheme);
        Assert.False(call.Request.Headers.Contains("Idempotency-Key")); // non pris en charge sur cette route (documentation)
        using JsonDocument body = JsonDocument.Parse(call.Body!);
        JsonElement root = body.RootElement;
        Assert.Equal("5000.00", root.GetProperty("amount").GetString());
        Assert.Equal("XAF", root.GetProperty("currency").GetString());
        Assert.Equal("CM", root.GetProperty("country").GetString());
        Assert.Equal("Awa Koné", root.GetProperty("customer_name").GetString());
        Assert.Equal("awa@example.com", root.GetProperty("customer_email").GetString());
        Assert.Equal("+237690000001", root.GetProperty("customer_phone").GetString());
        Assert.Equal("https://site.example.test/compte/paiements/7/retour", root.GetProperty("return_url").GetString());
        Assert.Equal("PRESS-2026-00012-P01", root.GetProperty("metadata").GetProperty("invoice_id").GetString());
    }

    [Fact]
    public async Task Production_utilise_api_saspay_me_via_un_faux_gestionnaire()
    {
        var handler = new StubHandler((_, _) => Envelope(new { id = SessionId, checkout_url = "https://pay.saspay.me/checkout/abc", status = "PENDING" }));
        await Gateway(Options("production", "sk_live_xxxxxxxx"), handler).InitiateAsync(Request());
        Assert.Equal("api.saspay.me", Assert.Single(handler.Calls).Uri.Host);
    }

    [Fact]
    public async Task Creation_sans_email_utilise_l_email_de_repli_ou_refuse_en_francais()
    {
        var handler = new StubHandler((_, _) => Envelope(new { id = SessionId, checkout_url = "https://pay.saspay.me/c/1" }));
        OnlinePaymentOptions options = Options("sandbox", "sk_test_xxxxxxxx");

        GatewayInitiateResult refused = await Gateway(options, handler).InitiateAsync(Request(email: null));
        Assert.False(refused.Ok);
        Assert.Contains("e-mail", refused.Error);
        Assert.Empty(handler.Calls);

        options.SasPay.FallbackEmail = "comptoir@example.test";
        GatewayInitiateResult ok = await Gateway(options, handler).InitiateAsync(Request(email: null));
        Assert.True(ok.Ok);
        using JsonDocument body = JsonDocument.Parse(handler.Calls[0].Body!);
        Assert.Equal("comptoir@example.test", body.RootElement.GetProperty("customer_email").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "clé")]
    [InlineData(HttpStatusCode.Forbidden, "SasPay")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "refusé")]
    [InlineData(HttpStatusCode.TooManyRequests, "trop de demandes")]
    [InlineData(HttpStatusCode.BadGateway, "indisponible")]
    public async Task Erreurs_en_francais_sans_jamais_reveler_la_cle(HttpStatusCode status, string expected)
    {
        const string key = "sk_live_SECRETDELACLE123";
        var handler = new StubHandler((_, _) => (status, $$"""{"message":"echo {{key}}","code":"x"}"""));
        GatewayInitiateResult result = await Gateway(Options("production", key), handler).InitiateAsync(Request());
        Assert.False(result.Ok);
        Assert.Contains(expected, result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SECRETDELACLE", result.Error);
    }

    [Fact]
    public async Task Reponse_sans_lien_de_paiement_ou_non_https_refusee()
    {
        var noUrl = new StubHandler((_, _) => Envelope(new { id = SessionId }));
        Assert.False((await Gateway(Options("sandbox", "sk_test_x"), noUrl).InitiateAsync(Request())).Ok);
        var http = new StubHandler((_, _) => Envelope(new { id = SessionId, checkout_url = "http://evil.example/pay" }));
        Assert.False((await Gateway(Options("sandbox", "sk_test_x"), http).InitiateAsync(Request())).Ok);
    }

    private static StubHandler StatusHandler(string sessionStatus, string transactionStatus, string verifyStatus = "SUCCESS", string requested = "5000.00") =>
        new((request, _) => request.RequestUri!.AbsolutePath switch
        {
            var p when p.EndsWith("/status/") => Envelope(new
            {
                id = SessionId, slug = "abc", status = sessionStatus,
                transaction_id = transactionStatus.Length == 0 ? null : TransactionId,
                transaction_status = transactionStatus, transaction_reference = "ref"
            }),
            var p when p.EndsWith("/verify/") => Envelope(new
            {
                message = "ok", id = TransactionId, reference = "TXN-1", status = verifyStatus,
                requested_amount = requested, debited_amount = "5075.00", net_amount = "5000.00",
                currency = "XAF", updated_at = "2026-11-28T10:15:00Z"
            }),
            _ => (HttpStatusCode.NotFound, "{}")
        });

    [Fact]
    public async Task Statut_paye_releve_puis_verifie_chez_saspay()
    {
        StubHandler handler = StatusHandler("PAID", "SUCCESS");
        GatewayStatusResult r = await Gateway(Options("sandbox", "sk_test_x"), handler).GetStatusAsync(SessionId);

        Assert.True(r.Reachable);
        Assert.Equal("completed", r.Status);
        Assert.Equal(5000m, r.Amount); // montant demandé, pas le montant débité avec frais
        Assert.NotNull(r.PaidAt);
        Assert.Equal(2, handler.Calls.Count);
        Assert.EndsWith($"/api/v1/checkout-sessions/{SessionId}/status/", handler.Calls[0].Uri.AbsolutePath);
        Assert.EndsWith($"/api/v1/payments/{TransactionId}/verify/", handler.Calls[1].Uri.AbsolutePath);
        Assert.All(handler.Calls, c => Assert.Equal("sandbox-api.saspay.me", c.Uri.Host));
    }

    [Theory]
    [InlineData("PENDING", "", "pending")]
    [InlineData("PENDING", "PENDING", "pending")]
    [InlineData("PENDING", "FAILED", "failed")]
    [InlineData("PENDING", "CANCELLED", "cancelled")]
    [InlineData("EXPIRED", "", "expired")]
    [InlineData("CANCELLED", "", "cancelled")]
    public async Task Statuts_de_la_session_traduits(string session, string transaction, string expected)
    {
        GatewayStatusResult r = await Gateway(Options("sandbox", "sk_test_x"), StatusHandler(session, transaction)).GetStatusAsync(SessionId);
        Assert.True(r.Reachable);
        Assert.Equal(expected, r.Status);
    }

    [Fact]
    public async Task Payee_mais_verification_non_concluante_n_est_jamais_consideree_comme_payee()
    {
        // La session dit PAID mais la vérification dit PENDING : pas d'encaissement.
        GatewayStatusResult pending = await Gateway(Options("sandbox", "sk_test_x"), StatusHandler("PAID", "SUCCESS", "PENDING")).GetStatusAsync(SessionId);
        Assert.Equal("pending", pending.Status);

        // La vérification est injoignable : on réessaiera, rien n'est encaissé.
        var broken = new StubHandler((request, _) => request.RequestUri!.AbsolutePath.EndsWith("/status/")
            ? Envelope(new { id = SessionId, status = "PAID", transaction_id = TransactionId, transaction_status = "SUCCESS" })
            : (HttpStatusCode.InternalServerError, "{}"));
        GatewayStatusResult r = await Gateway(Options("sandbox", "sk_test_x"), broken).GetStatusAsync(SessionId);
        Assert.False(r.Reachable);
    }

    [Fact]
    public async Task Session_inconnue_et_identifiant_invalide()
    {
        var notFound = new StubHandler((_, _) => (HttpStatusCode.NotFound, "{}"));
        GatewayStatusResult unknown = await Gateway(Options("sandbox", "sk_test_x"), notFound).GetStatusAsync(SessionId);
        Assert.True(unknown.Reachable);
        Assert.False(unknown.Found);

        var never = new StubHandler((_, _) => (HttpStatusCode.OK, "{}"));
        GatewayStatusResult invalid = await Gateway(Options("sandbox", "sk_test_x"), never).GetStatusAsync("../../payouts");
        Assert.False(invalid.Found);
        Assert.Empty(never.Calls); // l'identifiant n'est jamais injecté dans une URL sans contrôle
    }

    [Fact]
    public void Montant_et_libelles()
    {
        Assert.Equal(5000m, SasPayGateway.ParseAmount("5000.00"));
        Assert.Null(SasPayGateway.ParseAmount("abc"));
        Assert.Equal("SasPay", OnlinePaymentLabels.MethodLabel("saspay"));
        Assert.Equal("Lien SasPay", PaymentProviders.Label("saspay-link"));
        Assert.Equal("SasPay — Mobile Money / carte", OnlinePaymentService.ProviderChoiceLabel("saspay"));
        Assert.Equal("CamerPay — Orange Money / MTN", OnlinePaymentService.ProviderChoiceLabel("camerpay"));
    }
}

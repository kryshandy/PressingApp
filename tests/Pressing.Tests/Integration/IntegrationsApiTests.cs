using System.Net;
using Pressing.Client;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>
/// Intégrations modifiables depuis l'application : écriture dans le .env du serveur (jamais celui du dépôt pendant les
/// tests), secrets jamais renvoyés, valeurs validées, administrateur seulement, test WhatsApp.
/// </summary>
[Collection("Api")]
public class IntegrationsApiTests
{
    [Fact]
    public async Task Admin_configure_paiements_email_et_whatsapp_sans_jamais_relire_les_secrets()
    {
        using var factory = new ApiFactory();
        string env = Path.Combine(factory.Directory, ".env");
        File.WriteAllText(env, "# Mon .env\nPRESSING_JWT_KEY=ne-pas-toucher\nSMTP_HOST=ancien.example.com\n");
        PressingApiClient admin = await factory.AdminAsync();

        IntegrationsInfo before = (await admin.GetIntegrationsAsync())!;
        Assert.Equal(Path.GetFullPath(env), before.EnvFile);
        Assert.Equal("ancien.example.com", before.Settings.Single(s => s.Key == "SMTP_HOST").Value);

        IntegrationsInfo after = (await admin.UpdateIntegrationsAsync(new Dictionary<string, string>
        {
            ["PAYMENT_PROVIDERS"] = "SasPay, camerpay",
            ["SASPAY_ENVIRONMENT"] = "production",
            ["SASPAY_API_KEY"] = "sk_test_cle_de_test_123",
            ["SMTP_HOST"] = "smtp.gmail.com",
            ["SMTP_PORT"] = "587",
            ["WHATSAPP_PROVIDER"] = "greenapi",
            ["GREENAPI_API_TOKEN"] = "jeton-secret-instance"
        }))!;

        Assert.True(after.RestartRequired);
        IntegrationValueInfo key = after.Settings.Single(s => s.Key == "SASPAY_API_KEY");
        Assert.True(key.Secret && key.IsSet);
        Assert.Null(key.Value);                                        // jamais renvoyé
        Assert.Equal("saspay,camerpay", after.Settings.Single(s => s.Key == "PAYMENT_PROVIDERS").Value);

        string text = File.ReadAllText(env);
        Assert.Contains("# Mon .env", text);                           // commentaires conservés
        Assert.Contains("PRESSING_JWT_KEY=ne-pas-toucher", text);      // autres variables intactes
        Assert.Contains("SMTP_HOST=smtp.gmail.com", text);             // remplacée sur place
        Assert.Single(text.Split('\n'), l => l.StartsWith("SMTP_HOST="));
        Assert.Contains("SASPAY_API_KEY=sk_test_cle_de_test_123", text);

        // Secret laissé vide : inchangé ; effacement explicite : vidé.
        await admin.UpdateIntegrationsAsync(new Dictionary<string, string> { ["SASPAY_API_KEY"] = "" });
        Assert.Contains("SASPAY_API_KEY=sk_test_cle_de_test_123", File.ReadAllText(env));
        await admin.UpdateIntegrationsAsync([], ["GREENAPI_API_TOKEN"]);
        Assert.Contains("GREENAPI_API_TOKEN=\n", File.ReadAllText(env).Replace("\r", "") + "\n");
    }

    [Fact]
    public async Task Valeurs_invalides_cles_inconnues_et_non_admin_refuses()
    {
        using var factory = new ApiFactory();
        PressingApiClient admin = await factory.AdminAsync();

        foreach (var (key, value, expected) in new[]
                 {
                     ("PAYMENT_PROVIDERS", "orange", "inconnue"),
                     ("SASPAY_ENVIRONMENT", "test", "inconnue"),
                     ("SMTP_PORT", "99999", "Port"),
                     ("PRESSING_PUBLIC_API_URL", "pas-une-adresse", "adresse"),
                     ("PRESSING_JWT_KEY", "pirate", "Réglage inconnu"),
                     ("SMTP_HOST", "a\nINJECTION=1", "une ligne"),
                     ("SMS_PROVIDER", "twilio", "inconnue"),
                     ("SMS_API_URL", "ftp://sms", "adresse"),
                     ("SMS_SENDER", "PRESSING ECLAT", "expéditeur")
                 })
        {
            var ex = await Assert.ThrowsAsync<ApiException>(() =>
                admin.UpdateIntegrationsAsync(new Dictionary<string, string> { [key] = value }));
            Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
            Assert.Contains(expected, ex.Message);
        }

        Assert.False(File.Exists(Path.Combine(factory.Directory, ".env")) &&
                     File.ReadAllText(Path.Combine(factory.Directory, ".env")).Contains("INJECTION"));

        var manager = await Assert.ThrowsAsync<ApiException>(async () => await (await factory.ManagerAsync()).GetIntegrationsAsync());
        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
    }

    [Fact]
    public async Task Test_whatsapp_avec_le_transport_en_cours()
    {
        using var factory = new ApiFactory();
        WhatsAppTestResult result = (await (await factory.AdminAsync()).TestWhatsAppAsync("+237 699 00 00 01"))!;
        Assert.True(result.Success);
        Assert.True(result.Simulated);   // tests : transport simulé, rien ne part
    }

    [Fact]
    public async Task Test_sms_refuse_tant_que_le_sms_n_est_pas_configure()
    {
        using var factory = new ApiFactory();
        var ex = await Assert.ThrowsAsync<ApiException>(async () =>
            await (await factory.AdminAsync()).TestSmsAsync("+237 699 00 00 01"));
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Contains("SMS_PROVIDER", ex.Message);
    }
}

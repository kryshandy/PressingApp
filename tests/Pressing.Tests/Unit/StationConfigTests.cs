using Pressing.Core.Hosting;
using Pressing.Core.Options;

namespace Pressing.Tests.Unit;

/// <summary>Configuration du poste Desktop : saisie, priorité de l'adresse, poste.json.</summary>
public class StationConfigTests
{
    [Theory]
    [InlineData("192.168.1.20")]
    [InlineData("10.0.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("255.255.255.255")]
    [InlineData("localhost")]
    [InlineData("CAISSE-PC")]
    [InlineData("serveur.pressing.local")]
    public void Hotes_valides(string host) => Assert.True(StationInput.IsValidHost(host));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("999.1.1.1")]
    [InlineData("192.168.1")]
    [InlineData("192.168.1.20.5")]
    [InlineData("-serveur")]
    [InlineData("serveur-")]
    [InlineData("ser veur")]
    [InlineData("ser_veur")]
    [InlineData("a..b")]
    public void Hotes_invalides(string host) => Assert.False(StationInput.IsValidHost(host));

    [Theory]
    [InlineData("1", true)]
    [InlineData("5180", true)]
    [InlineData("65535", true)]
    [InlineData(" 5180 ", true)]
    [InlineData("0", false)]
    [InlineData("65536", false)]
    [InlineData("-1", false)]
    [InlineData("abc", false)]
    [InlineData("", false)]
    public void Ports(string text, bool valid) => Assert.Equal(valid, StationInput.TryParsePort(text, out _));

    [Fact]
    public void Validate_donne_des_messages_francais_clairs()
    {
        Assert.Null(StationInput.Validate("192.168.1.20", "5180"));
        Assert.Contains("Saisissez", StationInput.Validate("", "5180"));
        Assert.Contains("http://", StationInput.Validate("http://192.168.1.20", "5180"));
        Assert.Contains("http://", StationInput.Validate("192.168.1.20:5180", "5180"));
        Assert.Contains("0 et 255", StationInput.Validate("300.1.1.1", "5180"));
        Assert.Contains("Port invalide", StationInput.Validate("caisse-pc", "70000"));
    }

    [Fact]
    public void Priorite_env_puis_poste_json_puis_defaut()
    {
        StationConfig client = new(StationMode.Client, "192.168.1.20", 5181);

        Assert.Equal("https://api.exemple.local", ApiAddress.Resolve(" https://api.exemple.local/ ", client));
        Assert.Equal("https://api.exemple.local", ApiAddress.Resolve("https://api.exemple.local", StationConfig.ServerStation()));
        Assert.Equal("http://192.168.1.20:5181", ApiAddress.Resolve(null, client));
        Assert.Equal("http://192.168.1.20:5181", ApiAddress.Resolve("  ", client));
        Assert.Equal("http://127.0.0.1:5180", ApiAddress.Resolve(null, StationConfig.ServerStation()));
        Assert.Equal("http://127.0.0.1:5390", ApiAddress.Resolve(null, StationConfig.ServerStation(), 5390));
        Assert.Equal("http://localhost:5180", ApiAddress.Resolve(null, null));
    }

    [Fact]
    public void Poste_json_aller_retour_et_fichier_illisible()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pressing-poste-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "poste.json");
        try
        {
            Assert.Null(StationConfigStore.Load(path));

            StationConfigStore.Save(new StationConfig(StationMode.Client, "CAISSE-PC", 5200), path);
            Assert.Equal(new StationConfig(StationMode.Client, "CAISSE-PC", 5200), StationConfigStore.Load(path));

            StationConfigStore.Save(StationConfig.ServerStation(), path);
            Assert.Equal(StationMode.Server, StationConfigStore.Load(path)!.Mode);

            File.WriteAllText(path, "{ pas du json");
            Assert.Null(StationConfigStore.Load(path));

            File.WriteAllText(path, "{\"mode\":\"client\",\"host\":\"http://mauvais\",\"port\":5180}");
            Assert.Null(StationConfigStore.Load(path));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Adresse_de_rappel_CamerPay_utilise_PRESSING_PUBLIC_WEBHOOK_URL_si_definie()
    {
        OnlinePaymentOptions options = new() { PublicApiUrl = "http://localhost:5180" };
        Assert.Equal("http://localhost:5180/api/public/payments/camerpay/webhook", options.CallbackUrl);

        options.PublicWebhookUrl = "https://abcd.ngrok-free.app/";
        Assert.Equal("https://abcd.ngrok-free.app", options.WebhookBaseUrl.TrimEnd('/'));
        Assert.Equal("https://abcd.ngrok-free.app/api/public/payments/camerpay/webhook", options.CallbackUrl);
        Assert.Equal("https://abcd.ngrok-free.app/api/public/payments/saspay/webhook",
            WebhookRoutes.Combine(options.WebhookBaseUrl, WebhookRoutes.SasPay));

        options.PublicWebhookUrl = "   ";
        Assert.StartsWith("http://localhost:5180/", options.CallbackUrl);
    }
}

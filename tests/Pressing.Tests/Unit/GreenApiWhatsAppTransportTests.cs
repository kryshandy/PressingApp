using System.Net;
using System.Text;
using System.Text.Json;
using Pressing.Core.Messaging;

namespace Pressing.Tests.Unit;

/// <summary>
/// Transport GREEN-API (compte WhatsApp relié) : URL et corps attendus par GREEN-API, conversion des numéros en
/// chatId, erreurs lisibles (466 = limite du plan Developer) et jeton jamais révélé.
/// </summary>
public class GreenApiWhatsAppTransportTests
{
    private const string Token = "jeton-secret-de-test-0123456789";

    private static WhatsAppOptions Options() => new()
    {
        Provider = "greenapi",
        GreenApiUrl = "https://7107.api.greenapi.com/",
        GreenApiIdInstance = "1101000001",
        GreenApiToken = Token,
        DefaultCountryCode = "237"
    };

    [Fact]
    public async Task Envoie_le_message_au_format_GREEN_API()
    {
        var handler = new Handler(HttpStatusCode.OK, """{"idMessage":"3EB0C767D097B7C7C030"}""");
        var transport = new GreenApiWhatsAppTransport(new HttpClient(handler), Options());

        WhatsAppSendResult result = await transport.SendAsync(new WhatsAppMessage("+237 678 23 96 36", "Votre commande est prête."));

        Assert.True(result.Success);
        Assert.False(result.Simulated);
        Assert.Equal("3EB0C767D097B7C7C030", result.ProviderMessageId);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal($"https://7107.api.greenapi.com/waInstance1101000001/sendMessage/{Token}", handler.Url);
        using JsonDocument body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("237678239636@c.us", body.RootElement.GetProperty("chatId").GetString());
        Assert.Equal("Votre commande est prête.", body.RootElement.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("+237 678 23 96 36", "237678239636@c.us")]
    [InlineData("00237678239636", "237678239636@c.us")]
    [InlineData("678239636", "237678239636@c.us")]          // national camerounais : indicatif par défaut
    [InlineData("+225 07 00 11 22 33", "2250700112233@c.us")]
    [InlineData("12", null)]
    [InlineData("", null)]
    public void Numero_converti_en_chatId(string phone, string? expected) =>
        Assert.Equal(expected, GreenApiWhatsAppTransport.ToChatId(phone, "237"));

    [Theory]
    [InlineData(466, "3 contacts")]
    [InlineData(401, "Identifiants GREEN-API refusés")]
    [InlineData(403, "Identifiants GREEN-API refusés")]
    [InlineData(429, "Trop d'envois")]
    [InlineData(500, "HTTP 500")]
    public async Task Erreurs_lisibles_et_sans_jeton(int status, string expected)
    {
        var handler = new Handler((HttpStatusCode)status, """{"message":"error"}""");
        var transport = new GreenApiWhatsAppTransport(new HttpClient(handler), Options());

        WhatsAppSendResult result = await transport.SendAsync(new WhatsAppMessage("+237678239636", "Bonjour"));

        Assert.False(result.Success);
        Assert.Contains(expected, result.Error);
        Assert.DoesNotContain(Token, result.Error);
    }

    [Fact]
    public async Task Instance_deconnectee_explique_quoi_faire()
    {
        var handler = new Handler(HttpStatusCode.BadRequest, """{"message":"instance is starting or not authorized"}""");
        var transport = new GreenApiWhatsAppTransport(new HttpClient(handler), Options());

        WhatsAppSendResult result = await transport.SendAsync(new WhatsAppMessage("+237678239636", "Bonjour"));

        Assert.Contains("QR code", result.Error);
    }

    [Fact]
    public async Task Panne_reseau_ne_revele_pas_le_jeton()
    {
        var transport = new GreenApiWhatsAppTransport(new HttpClient(new Handler(throwWith: Token)), Options());

        WhatsAppSendResult result = await transport.SendAsync(new WhatsAppMessage("+237678239636", "Bonjour"));

        Assert.False(result.Success);
        Assert.DoesNotContain(Token, result.Error);
    }

    [Fact]
    public async Task Configuration_incomplete_ou_numero_invalide_n_appellent_pas_GREEN_API()
    {
        var handler = new Handler(HttpStatusCode.OK, """{"idMessage":"x"}""");
        WhatsAppOptions incomplete = Options();
        incomplete.GreenApiToken = "";

        WhatsAppSendResult a = await new GreenApiWhatsAppTransport(new HttpClient(handler), incomplete)
            .SendAsync(new WhatsAppMessage("+237678239636", "Bonjour"));
        WhatsAppSendResult b = await new GreenApiWhatsAppTransport(new HttpClient(handler), Options())
            .SendAsync(new WhatsAppMessage("12", "Bonjour"));

        Assert.Contains("incomplète", a.Error);
        Assert.Contains("indicatif", b.Error);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Message_trop_long_tronque_a_20000_caracteres()
    {
        var handler = new Handler(HttpStatusCode.OK, """{"idMessage":"x"}""");
        await new GreenApiWhatsAppTransport(new HttpClient(handler), Options())
            .SendAsync(new WhatsAppMessage("+237678239636", new string('a', 25000)));

        using JsonDocument body = JsonDocument.Parse(handler.Body!);
        Assert.Equal(GreenApiWhatsAppTransport.MaxMessageLength, body.RootElement.GetProperty("message").GetString()!.Length);
    }

    private sealed class Handler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _response;
        private readonly string? _throwWith;

        public Handler(HttpStatusCode status = HttpStatusCode.OK, string response = "{}", string? throwWith = null)
        {
            _status = status;
            _response = response;
            _throwWith = throwWith;
        }

        public int Calls { get; private set; }
        public HttpMethod? Method { get; private set; }
        public string? Url { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Method = request.Method;
            Url = request.RequestUri!.ToString();
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            if (_throwWith is not null) throw new HttpRequestException("Connexion impossible à " + request.RequestUri + " " + _throwWith);
            return new HttpResponseMessage(_status) { Content = new StringContent(_response, Encoding.UTF8, "application/json") };
        }
    }
}

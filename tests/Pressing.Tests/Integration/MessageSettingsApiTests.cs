using System.Net;
using Pressing.Client;
using Pressing.Core.Messaging;
using Pressing.Tests.Support;

namespace Pressing.Tests.Integration;

/// <summary>Messages de rappel modifiables par l'administrateur via les paramètres, avec validation des variables.</summary>
[Collection("Api")]
public class MessageSettingsApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public MessageSettingsApiTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Admin_personnalise_un_rappel_et_une_variable_inconnue_est_refusee()
    {
        PressingApiClient admin = await _factory.AdminAsync();
        string key = MessageTemplates.BodyKey("unpaid-balance");

        Assert.Equal(MessageTemplates.Find("unpaid-balance")!.DefaultBody, (await admin.GetSettingsAsync())!.Values[key]);

        var refus = await Assert.ThrowsAsync<ApiException>(() =>
            admin.UpdateSettingsAsync(new Dictionary<string, string> { [key] = "Bonjour {client}" }));
        Assert.Equal(HttpStatusCode.BadRequest, refus.StatusCode);
        Assert.Contains("{client}", refus.Message);

        string texte = "Bonjour {prenom}, il reste {solde} à régler sur {ticket}. À bientôt chez {boutique} !";
        var saved = (await admin.UpdateSettingsAsync(new Dictionary<string, string> { [key] = texte }))!;
        Assert.Equal(texte, saved.Values[key]);
    }
}

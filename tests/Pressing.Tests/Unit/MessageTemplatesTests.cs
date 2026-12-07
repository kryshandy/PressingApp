using Pressing.Core;
using Pressing.Core.Messaging;

namespace Pressing.Tests.Unit;

/// <summary>Messages de rappel personnalisables : textes d'origine, rendu des variables et validation.</summary>
public class MessageTemplatesTests
{
    [Fact]
    public void Chaque_rappel_a_un_objet_et_un_texte_par_defaut_dans_les_parametres()
    {
        foreach (MessageTemplates.Definition d in MessageTemplates.All)
        {
            Assert.Equal(d.DefaultSubject, SettingsKeys.Defaults[MessageTemplates.SubjectKey(d.Type)]);
            Assert.Equal(d.DefaultBody, SettingsKeys.Defaults[MessageTemplates.BodyKey(d.Type)]);
            Assert.Null(MessageTemplates.Validate(MessageTemplates.BodyKey(d.Type), d.DefaultBody));
            Assert.Null(MessageTemplates.Validate(MessageTemplates.SubjectKey(d.Type), d.DefaultSubject));
        }
    }

    [Fact]
    public void Rendu_remplace_les_variables_connues_sans_tenir_compte_de_la_casse()
    {
        var values = MessageTemplates.SampleValues("Pressing Test", "+237 600 00 00 00", "8h-18h");
        Assert.Equal("Bonjour Awa, ticket PE-2612-0042 chez Pressing Test.",
            MessageTemplates.Render("Bonjour {Prenom}, ticket {ticket} chez {boutique}.", values));
        Assert.Equal("Reste {inconnue}", MessageTemplates.Render("Reste {inconnue}", values));
    }

    [Theory]
    [InlineData("Messages.ready.Body", "", "vide")]
    [InlineData("Messages.ready.Body", "Bonjour {prénom}", "Variable inconnue")]
    [InlineData("Messages.ready.Body", "Bonjour {prenom", "Accolade")]
    [InlineData("Messages.ready.Subject", "ligne 1\nligne 2", "une ligne")]
    public void Validation_explique_le_probleme(string key, string value, string expected) =>
        Assert.Contains(expected, MessageTemplates.Validate(key, value));

    [Fact]
    public void Texte_trop_long_refuse() =>
        Assert.NotNull(MessageTemplates.Validate("Messages.ready.Body", new string('a', MessageTemplates.MaxBodyLength + 1)));
}

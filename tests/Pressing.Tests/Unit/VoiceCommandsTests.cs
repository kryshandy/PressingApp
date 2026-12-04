using Pressing.Core.Assistant;

namespace Pressing.Tests.Unit;

/// <summary>Commandes vocales : navigation, recherche, ticket, actions, et repli sur le dépôt dicté.</summary>
public class VoiceCommandsTests
{
    [Theory]
    [InlineData("Ouvre les commandes.", "orders")]
    [InlineData("Va dans la caisse", "cash")]
    [InlineData("Tableau de bord", "dashboard")]
    [InlineData("Nouveau dépôt", "new-order")]
    [InlineData("affiche les impayés", "unpaid")]
    [InlineData("Les dépenses", "expenses")]
    [InlineData("Ouvrir l'atelier", "workshop")]
    [InlineData("Paramètres", "settings")]
    public void Navigation(string phrase, string screen)
    {
        VoiceCommand command = VoiceCommands.Parse(phrase);
        Assert.Equal(VoiceAction.Navigate, command.Action);
        Assert.Equal(screen, command.Target);
    }

    [Theory]
    [InlineData("Cherche Kamga", "Kamga")]
    [InlineData("Recherche le client Jean-Paul Étoa.", "Jean-Paul Étoa")]
    [InlineData("trouve 699 12 34 56", "699 12 34 56")]
    public void Recherche_garde_la_graphie(string phrase, string term)
    {
        VoiceCommand command = VoiceCommands.Parse(phrase);
        Assert.Equal(VoiceAction.Search, command.Action);
        Assert.Equal(term, command.Argument);
    }

    [Theory]
    [InlineData("Ouvre le ticket 42", "42")]
    [InlineData("commande numéro 1205", "1205")]
    [InlineData("ouvre la commande PRESS 2026 00012", "00012")]
    public void Ticket(string phrase, string number)
    {
        VoiceCommand command = VoiceCommands.Parse(phrase);
        Assert.Equal(VoiceAction.OpenTicket, command.Action);
        Assert.Equal(number, command.Argument);
    }

    [Theory]
    [InlineData("Nouvelle dépense", VoiceAction.NewExpense)]
    [InlineData("Ajoute un client", VoiceAction.NewClient)]
    [InlineData("Actualise", VoiceAction.Refresh)]
    [InlineData("Déconnexion", VoiceAction.Logout)]
    [InlineData("Aide", VoiceAction.Help)]
    [InlineData("", VoiceAction.Help)]
    public void Actions(string phrase, VoiceAction action) =>
        Assert.Equal(action, VoiceCommands.Parse(phrase).Action);

    [Theory]
    [InlineData("Deux chemises et un costume pour Awa Kamga, express, retrait demain")]
    [InlineData("Nouveau dépôt de trois pantalons et deux chemises pour monsieur Etoa avec acompte de 2000")]
    public void Phrase_de_depot_transmise_a_l_assistant(string phrase)
    {
        VoiceCommand command = VoiceCommands.Parse(phrase);
        Assert.Equal(VoiceAction.OrderDraft, command.Action);
        Assert.Equal(phrase, command.Argument);
    }
}

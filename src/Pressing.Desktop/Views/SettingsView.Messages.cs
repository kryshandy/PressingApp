using Pressing.Core;
using Pressing.Core.Messaging;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

/// <summary>
/// Paramètres → Messages de rappel : objet et texte de chaque rappel (e-mail et WhatsApp), variables {prenom},
/// {ticket}… avec aperçu immédiat sur un client d'exemple et retour au texte d'origine.
/// </summary>
public sealed partial class SettingsView
{
    private readonly List<Action> _messagePreviews = [];

    private Control BuildMessagesPage()
    {
        TextLabel help = new()
        {
            Text = "Variables utilisables : " + string.Join("   ", MessageTemplates.Placeholders.Select(p => "{" + p.Key + "} " + LowerFirst(p.Value))) + ".\n\n" +
                   "Le même texte sert à l'e-mail et à WhatsApp (GREEN-API). Avec l'API WhatsApp officielle de Meta, c'est le modèle " +
                   "approuvé chez Meta qui est envoyé : gardez-le cohérent avec ce texte. Les modifications s'appliquent aux prochains rappels.",
            Wrap = true, ForeColor = Theme.TextMuted, Font = Theme.F(9.5f)
        };

        List<Control> cards = [Card("Personnaliser les rappels", "Votre ton, vos mots : les clients reconnaissent votre pressing.", help)];
        foreach (MessageTemplates.Definition definition in MessageTemplates.All)
        {
            InputBox subject = TextField(MessageTemplates.SubjectKey(definition.Type), "Objet · " + definition.Label, definition.DefaultSubject);
            InputBox body = Area(MessageTemplates.BodyKey(definition.Type), "Texte · " + definition.Label, 96);
            TextLabel preview = new() { Wrap = true, ForeColor = Theme.Text, Font = Theme.F(9.5f) };
            TextLabel error = new() { Wrap = true, ForeColor = Theme.Red, Font = Theme.F(9f), Visible = false };
            FlatButton reset = new() { Text = "Rétablir le texte d'origine", Kind = ButtonKind.Secondary, IconGlyph = Icons.Refresh };
            reset.Enabled = Session.IsAdmin;
            reset.Click += (_, _) =>
            {
                subject.Text = definition.DefaultSubject;
                body.Text = definition.DefaultBody;
            };

            void Refresh()
            {
                var sample = MessageTemplates.SampleValues(
                    GetFieldValue(SettingsKeys.ShopName) ?? "Votre pressing",
                    GetFieldValue(SettingsKeys.ShopPhone) ?? string.Empty,
                    GetFieldValue(SettingsKeys.OpeningHours) ?? string.Empty);
                preview.Text = "Aperçu : « " + MessageTemplates.Render(subject.Text, sample) + " » — " + MessageTemplates.Render(body.Text, sample);
                string? problem = MessageTemplates.Validate(MessageTemplates.SubjectKey(definition.Type), subject.Text.Trim())
                                  ?? MessageTemplates.Validate(MessageTemplates.BodyKey(definition.Type), body.Text.Trim());
                error.Text = problem ?? string.Empty;
                error.Visible = problem is not null;
                preview.RequestPageLayout();
            }

            subject.TextChanged += (_, _) => Refresh();
            body.TextChanged += (_, _) => Refresh();
            _messagePreviews.Add(Refresh);

            FormGrid grid = new(1);
            grid.AddField("Objet (e-mail)", subject);
            grid.AddField("Texte", body, 1, $"{MessageTemplates.MaxBodyLength} caractères au plus.");
            ActionBar actions = new(alignRight: false);
            actions.Add(reset);
            cards.Add(Card(definition.Label, "Envoyé : " + LowerFirst(definition.When) + ".",
                new VStack(12).Add(grid).Add(preview).Add(error).Add(actions)));
        }

        return ScrollPage(cards.ToArray());
    }

    private static string LowerFirst(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

    /// <summary>Recalcule les aperçus (après chargement des paramètres).</summary>
    private void RefreshMessagePreviews()
    {
        foreach (Action refresh in _messagePreviews) refresh();
    }
}

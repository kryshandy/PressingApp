using Pressing.Core.Hosting;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>
/// « Configuration du serveur » : proposé au démarrage du mode serveur quand aucun fichier .env n'est dans le dossier
/// d'installation. Importer le .env (clés de production) ou continuer avec la configuration par défaut (tout simulé).
/// </summary>
public sealed class ServerConfigDialog : DialogForm
{
    private readonly string _installDir;

    public ServerConfigDialog(string installDir)
        : base("Configuration du serveur", "Aucun fichier .env n'a été trouvé à côté de l'application.", 560, 460)
    {
        _installDir = installDir;
        Primary.Text = "Importer un fichier .env…";
        Primary.IconGlyph = Icons.Save;
        Secondary.Text = "Configuration par défaut";

        // Le corps empile les blocs du dernier ajouté (en haut) au premier : on ajoute donc de bas en haut.
        Body.Controls.Add(Paragraph("Les postes clients n'ont jamais besoin de .env : ils utilisent seulement l'adresse du serveur.", Theme.Amber, 9.5f));
        Body.Controls.Add(Paragraph("Configuration par défaut : paiements, WhatsApp et e-mails sont simulés (rien ne part). Vous pourrez déposer un .env plus tard à côté de l'application.", Theme.TextMuted, 10f));
        Body.Controls.Add(Paragraph("Importer un fichier .env : choisissez le fichier (par exemple sur une clé USB). Il est copié dans le dossier de l'application ; son contenu n'est jamais affiché.", Theme.TextMuted, 10f));
        Body.Controls.Add(Paragraph("Le fichier .env contient les réglages et les clés du serveur (paiements CamerPay et SasPay, WhatsApp, e-mails, mot de passe administrateur).", Theme.Text, 10f));

        Primary.Click += (_, _) => Import();
        // « Configuration par défaut » = bouton Annuler : le dialogue se ferme sans importer.
    }

    private static TextLabel Paragraph(string text, Color color, float size) =>
        new() { Wrap = true, Font = Theme.F(size), ForeColor = color, Text = text };

    private void Import()
    {
        using OpenFileDialog picker = new()
        {
            Title = "Choisir le fichier .env du serveur",
            Filter = "Fichier .env|.env;*.env|Tous les fichiers|*.*",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        EnvImportResult result = EnvImport.Import(picker.FileName, _installDir);
        if (!result.Ok)
        {
            ShowError(result.Message);
            return;
        }

        DialogResult = DialogResult.OK;
    }
}

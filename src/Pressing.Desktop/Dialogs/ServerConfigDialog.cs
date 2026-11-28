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
        Secondary.Text = "Continuer avec la configuration par défaut";

        Body.Controls.Add(new TextLabel
        {
            Wrap = true,
            Font = Theme.F(10f),
            ForeColor = Theme.Text,
            Text = "Le fichier .env contient les réglages et les clés du serveur (paiements CamerPay et SasPay, WhatsApp, e-mails, mot de passe administrateur)."
        });
        Body.Controls.Add(new TextLabel
        {
            Wrap = true,
            Font = Theme.F(10f),
            ForeColor = Theme.TextMuted,
            Text = "Importer un fichier .env : choisissez le fichier (par exemple sur une clé USB). Il est copié dans le dossier de l'application ; son contenu n'est jamais affiché."
        });
        Body.Controls.Add(new TextLabel
        {
            Wrap = true,
            Font = Theme.F(10f),
            ForeColor = Theme.TextMuted,
            Text = "Continuer avec la configuration par défaut : paiements, WhatsApp et e-mails sont simulés (rien ne part). Vous pourrez déposer un .env plus tard à côté de l'application."
        });
        Body.Controls.Add(new TextLabel
        {
            Wrap = true,
            Font = Theme.F(9.5f),
            ForeColor = Theme.Amber,
            Text = "Les postes clients n'ont jamais besoin de .env : ils utilisent seulement l'adresse du serveur."
        });

        Primary.Click += (_, _) => Import();
        // « Continuer » = bouton Annuler : le dialogue se ferme sans importer.
    }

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

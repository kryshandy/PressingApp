using Pressing.Client;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

/// <summary>
/// Paramètres → Intégrations (administrateur) : agrégateurs de paiement, e-mails, WhatsApp et tunnel, écrits dans le
/// .env du serveur. Les secrets ne sont jamais affichés (champ vide = inchangé). Effet au redémarrage du serveur.
/// </summary>
public sealed partial class SettingsView
{
    private readonly Dictionary<string, Control> _integrationInputs = new();
    private readonly Dictionary<string, IntegrationValueInfo> _integrationInfo = new();
    private readonly TextLabel _integrationState = new() { Wrap = true, ForeColor = Theme.TextMuted, Font = Theme.F(9.5f) };
    private readonly VStack _integrationGroups = new(24);
    private readonly FlatButton _saveIntegrations = new() { Text = "Enregistrer les intégrations", Kind = ButtonKind.Primary, IconGlyph = Icons.Save };
    private readonly FlatButton _restartServer = new() { Text = "Redémarrer le serveur", Kind = ButtonKind.Secondary, IconGlyph = Icons.Refresh };
    private readonly FlatButton _testWhatsApp = new() { Text = "WhatsApp de test", Kind = ButtonKind.Secondary, IconGlyph = Icons.Phone };
    private readonly FlatButton _testSms = new() { Text = "SMS de test", Kind = ButtonKind.Secondary, IconGlyph = Icons.Phone };
    private readonly FlatButton _testMail = new() { Text = "E-mail de test", Kind = ButtonKind.Secondary, IconGlyph = Icons.Mail };

    private Control BuildIntegrationsPage()
    {
        ActionBar actions = new(alignRight: false);
        actions.Add(_saveIntegrations);
        actions.Add(_restartServer);
        actions.Add(_testWhatsApp);
        actions.Add(_testSms);
        actions.Add(_testMail);
        _restartServer.Visible = ServerHost.Current is not null;
        _saveIntegrations.Click += async (_, _) => await RunAsync(SaveIntegrationsAsync);
        _restartServer.Click += async (_, _) => await RunAsync(RestartServerAsync);
        _testWhatsApp.Click += async (_, _) => await RunAsync(TestWhatsAppAsync);
        _testSms.Click += async (_, _) => await RunAsync(TestSmsAsync);
        _testMail.Click += async (_, _) => await RunAsync(TestMailAsync);

        TextLabel help = new()
        {
            Text = "Renseignez ici les comptes de votre pressing : agrégateur de paiement (CamerPay, SasPay), messagerie pour les e-mails, " +
                   "WhatsApp (GREEN-API ou API officielle de Meta). Les secrets sont enregistrés dans le fichier .env du serveur et ne " +
                   "sont plus jamais affichés : laissez un champ secret vide pour le conserver. Les changements s'appliquent au " +
                   "redémarrage du serveur.",
            Wrap = true, ForeColor = Theme.TextMuted, Font = Theme.F(9.5f)
        };

        return ScrollPage(
            Card("Intégrations", "Paiements en ligne, e-mails et WhatsApp de votre pressing.", new VStack(16).Add(help).Add(_integrationState).Add(actions)),
            _integrationGroups);
    }

    private async Task LoadIntegrationsAsync()
    {
        IntegrationsInfo? info = await Api.GetIntegrationsAsync();
        if (!Alive || info is null) return;
        _loadedTabs.Add(TabIntegrations);
        BuildIntegrationFields(info);
        ShowIntegrationState(info);
    }

    private void BuildIntegrationFields(IntegrationsInfo info)
    {
        _integrationGroups.SuspendLayout();
        foreach (Control old in _integrationGroups.Controls.Cast<Control>().ToList())
        {
            _integrationGroups.Controls.Remove(old);
            old.Dispose();
        }

        _integrationInputs.Clear();
        _integrationInfo.Clear();
        foreach (IGrouping<string, IntegrationValueInfo> group in info.Settings.GroupBy(s => s.Group))
        {
            FormGrid grid = new(2);
            foreach (IntegrationValueInfo setting in group)
            {
                _integrationInfo[setting.Key] = setting;
                Control input;
                if (setting.Options is { Count: > 0 } options && !setting.Multiple)
                {
                    SelectBox select = new();
                    List<Choice<string>> choices = options.Select(o => new Choice<string>(o, o)).ToList();
                    if (string.IsNullOrEmpty(setting.Value)) choices.Insert(0, new Choice<string>(string.Empty, "(par défaut)"));
                    select.SetChoices(choices, setting.Value ?? string.Empty);
                    input = select;
                }
                else
                {
                    InputBox box = new()
                    {
                        Text = setting.Secret ? string.Empty : setting.Value ?? string.Empty,
                        PlaceholderText = setting.Secret
                            ? (setting.IsSet ? "●●●●●●  renseigné — laisser vide pour conserver" : "non renseigné")
                            : setting.Multiple && setting.Options is not null ? string.Join(", ", setting.Options) : string.Empty
                    };
                    if (setting.Secret) box.PasswordChar = '●';
                    input = box;
                }

                _integrationInputs[setting.Key] = input;
                grid.AddField(setting.Label + (setting.Secret ? " 🔒" : string.Empty), input, 1, setting.Help);
            }

            _integrationGroups.Add(Card(group.Key, GroupSubtitle(group.Key), grid));
        }

        _integrationGroups.ResumeLayout(true);
        _integrationGroups.RequestPageLayout();
    }

    private static string GroupSubtitle(string group) => group switch
    {
        "Paiements" => "Agrégateurs Mobile Money (Orange Money, MTN MoMo) et adresse des webhooks.",
        "E-mails" => "Messagerie utilisée pour les confirmations, reçus et rappels.",
        "WhatsApp" => "Rappels et confirmations envoyés depuis le numéro du pressing.",
        "SMS" => "Secours des rappels WhatsApp : utile pour les clients sans smartphone ou hors connexion.",
        _ => "Accès Internet du serveur pour les webhooks."
    };

    private void ShowIntegrationState(IntegrationsInfo info)
    {
        int configured = info.Settings.Count(s => s.IsSet);
        _integrationState.Text = $"Fichier : {info.EnvFile} · {configured} réglage(s) renseigné(s)." +
                                 (info.RestartRequired ? "  Modifications enregistrées : redémarrez le serveur pour les appliquer." : string.Empty);
        _integrationState.ForeColor = info.RestartRequired ? Theme.Amber : Theme.TextMuted;
        _integrationState.RequestPageLayout();
    }

    private async Task SaveIntegrationsAsync()
    {
        var values = new Dictionary<string, string>();
        foreach ((string key, Control input) in _integrationInputs)
        {
            IntegrationValueInfo info = _integrationInfo[key];
            string value = input switch
            {
                SelectBox select => select.SelectedValue<string>() ?? string.Empty,
                InputBox box => box.Text.Trim(),
                _ => string.Empty
            };
            if (info.Secret ? value.Length > 0 : value != (info.Value ?? string.Empty)) values[key] = value;
        }

        if (values.Count == 0)
        {
            Host.Toast("Aucun changement à enregistrer.", MessageKind.Info);
            return;
        }

        IntegrationsInfo? updated = await Api.UpdateIntegrationsAsync(values);
        if (!Alive || updated is null) return;
        BuildIntegrationFields(updated);
        ShowIntegrationState(updated);
        Host.Toast($"{values.Count} réglage(s) enregistré(s). Redémarrez le serveur pour les appliquer.");
    }

    private async Task RestartServerAsync()
    {
        ServerHost? server = ServerHost.Current;
        if (server is null)
        {
            AppDialogs.Info(this, "Redémarrage", "Ce poste n'est pas le serveur : redémarrez Pressing Éclat sur l'ordinateur serveur.", MessageKind.Warning);
            return;
        }

        if (!AppDialogs.Confirm(this, "Redémarrer le serveur",
                "L'API, le site et le tunnel vont redémarrer (environ 20 secondes) pour appliquer les intégrations. " +
                "Les autres postes se reconnecteront automatiquement.", "Redémarrer"))
            return;

        server.StopOwned();
        ServerStartResult result = await server.StartAsync();
        if (!Alive) return;
        if (!result.Ok)
        {
            AppDialogs.Error(this, "Le serveur n'a pas redémarré : " + result.Error);
            return;
        }

        _loadedTabs.Remove(TabIntegrations);
        await LoadIntegrationsAsync();
        Host.Toast("Serveur redémarré : les intégrations sont appliquées.");
    }

    private async Task TestWhatsAppAsync()
    {
        string? to = AppDialogs.Prompt(this, "WhatsApp de test", "Numéro qui doit recevoir le message", "Envoyer",
            "Utilise la configuration en cours (redémarrez d'abord le serveur après une modification).");
        if (string.IsNullOrWhiteSpace(to)) return;
        WhatsAppTestResult? result = await Api.TestWhatsAppAsync(to);
        if (!Alive || result is null) return;
        if (result.Success)
            AppDialogs.Info(this, "WhatsApp de test", result.Simulated
                ? "Envoi simulé : WhatsApp n'est pas encore configuré (fournisseur « simulated »)."
                : $"Message envoyé via {result.Provider}.", result.Simulated ? MessageKind.Warning : MessageKind.Success);
        else
            AppDialogs.Error(this, "Échec de l'envoi WhatsApp : " + result.Error);
    }

    private async Task TestSmsAsync()
    {
        string? to = AppDialogs.Prompt(this, "SMS de test", "Numéro qui doit recevoir le SMS", "Envoyer",
            "Utilise la configuration en cours (redémarrez d'abord le serveur après une modification).");
        if (string.IsNullOrWhiteSpace(to)) return;
        WhatsAppTestResult? result = await Api.TestSmsAsync(to);
        if (!Alive || result is null) return;
        if (result.Success)
            AppDialogs.Info(this, "SMS de test", result.Simulated
                ? "Envoi simulé : aucun SMS réel n'est parti (fournisseur « simulated »)."
                : "SMS accepté par la passerelle.", result.Simulated ? MessageKind.Warning : MessageKind.Success);
        else
            AppDialogs.Error(this, "Échec de l'envoi du SMS : " + result.Error);
    }

    private async Task TestMailAsync()
    {
        string? to = AppDialogs.Prompt(this, "E-mail de test", "Adresse qui doit recevoir l'e-mail", "Envoyer",
            "Utilise la configuration en cours (redémarrez d'abord le serveur après une modification).");
        if (string.IsNullOrWhiteSpace(to)) return;
        await Api.SendTestEmailAsync(to.Trim());
        if (Alive) Host.Toast("E-mail de test mis en file d'envoi : vérifiez le journal des e-mails (onglet E-mails).");
    }
}

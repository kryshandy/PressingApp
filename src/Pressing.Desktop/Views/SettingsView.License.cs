using Pressing.Client;
using Pressing.Core.Licensing;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

/// <summary>
/// Paramètres → Licence (administrateur) : état, code d'installation à transmettre au revendeur, import de la licence
/// (fichier .lic ou presse-papiers) et postes actifs (libération d'un poste inutilisé).
/// </summary>
public sealed partial class SettingsView
{
    private readonly InfoList _licenseState = new();
    private readonly TextLabel _licenseMessage = new() { Wrap = true, Font = Theme.F(10.5f) };
    private readonly TextLabel _licenseProblem = new() { Wrap = true, ForeColor = Theme.Red, Font = Theme.F(9.5f), Visible = false };
    private readonly InputBox _installationCode = new() { ReadOnly = true, PlaceholderText = "Code d'installation" };
    private readonly GridCard _stationList = new("Aucun poste ne s'est encore connecté.");
    private readonly FlatButton _releaseStation = new() { Text = "Libérer le poste", Kind = ButtonKind.Secondary, IconGlyph = Icons.Delete, Enabled = false };

    private sealed class StationRow(LicenseStationDto s)
    {
        public LicenseStationDto Source { get; } = s;
        public string Name { get; } = s.Name;
        public string LastSeen { get; } = Fmt.DateTime(s.LastSeen.ToLocalTime());
        public string Id { get; } = s.Id[..Math.Min(8, s.Id.Length)] + "…";
    }

    private Control BuildLicensePage()
    {
        FlatButton importFile = new() { Text = "Importer un fichier .lic…", Kind = ButtonKind.Primary, IconGlyph = Icons.Key };
        FlatButton importClipboard = new() { Text = "Coller la clé", Kind = ButtonKind.Secondary, IconGlyph = Icons.Check };
        FlatButton copyCode = new() { Text = "Copier", Kind = ButtonKind.Secondary, IconGlyph = Icons.Check };
        importFile.Click += async (_, _) => await RunAsync(ImportLicenseFromFileAsync);
        importClipboard.Click += async (_, _) => await RunAsync(ImportLicenseFromClipboardAsync);
        copyCode.Click += (_, _) =>
        {
            if (_installationCode.Text.Length == 0) return;
            try
            {
                Clipboard.SetText(_installationCode.Text);
                Host.Toast("Code d'installation copié.");
            }
            catch (Exception)
            {
                AppDialogs.Error(this, "Le presse-papiers est indisponible : sélectionnez le code et copiez-le avec Ctrl+C.");
            }
        };

        ActionBar codeBar = new(alignRight: false);
        codeBar.Add(copyCode);
        ActionBar importBar = new(alignRight: false);
        importBar.Add(importFile);
        importBar.Add(importClipboard);

        TextLabel codeHelp = new()
        {
            Text = "Transmettez ce code à votre revendeur pour recevoir votre licence : elle sera liée à ce serveur. " +
                   "Il change si Windows est réinstallé (la licence est alors réémise par le support).",
            Wrap = true, ForeColor = Theme.TextMuted, Font = Theme.F(9.5f)
        };

        ThemedGrid grid = _stationList.Grid;
        grid.AddText("name", "POSTE", nameof(StationRow.Name), 45, minWidth: 160);
        grid.AddText("seen", "DERNIÈRE CONNEXION", nameof(StationRow.LastSeen), fixedWidth: 170);
        grid.AddText("id", "IDENTIFIANT", nameof(StationRow.Id), fixedWidth: 120);
        grid.SelectionChanged += (_, _) => _releaseStation.Enabled = grid.SelectedItem<StationRow>() is not null;
        _stationList.AutoHeightRows = 3;
        _stationList.MaxRows = 10;
        _releaseStation.Click += async (_, _) => await RunAsync(ReleaseStationAsync);
        ActionBar stationBar = new(alignRight: false);
        stationBar.Add(_releaseStation);

        return ScrollPage(
            Card("État de la licence", "Édition, échéance et fonctions incluses.", new VStack(16).Add(_licenseMessage).Add(_licenseState).Add(_licenseProblem)),
            Card("Code d'installation", "À communiquer pour obtenir ou renouveler la licence.", new VStack(16).Add(_installationCode).Add(codeBar).Add(codeHelp)),
            Card("Activer une licence", "Fichier .lic reçu, ou clé copiée depuis un e-mail ou WhatsApp.", importBar),
            new TitledCard("Postes actifs", new VStack(16).Add(_stationList).Add(stationBar),
                "Postes connectés ces 30 derniers jours (comptent dans le quota de la licence).", true, true));
    }

    private async Task LoadLicenseAsync()
    {
        LicenseStatusDto? status = await Api.GetLicenseAsync();
        List<LicenseStationDto>? stations = await Api.GetLicenseStationsAsync();
        if (!Alive || status is null) return;

        _loadedTabs.Add(TabLicense);
        ShowLicense(status);
        _stationList.Grid.SetRows((stations ?? []).Select(s => new StationRow(s)).ToList());
        _stationList.UpdateEmpty();
        _releaseStation.Enabled = false;
    }

    private void ShowLicense(LicenseStatusDto status)
    {
        Color tone = status.State switch
        {
            LicenseStates.Active when status.DaysLeft is <= LicenseEvaluator.RenewalWarningDays => Theme.Amber,
            LicenseStates.Active => Theme.Green,
            LicenseStates.Trial => Theme.Blue,
            LicenseStates.Grace => Theme.Amber,
            _ => Theme.Red
        };

        _licenseMessage.Text = status.Message;
        _licenseMessage.ForeColor = tone;
        _licenseState.Clear();
        _licenseState.Add("Édition", status.EditionLabel, tone, true);
        if (status.Customer is not null) _licenseState.Add("Titulaire", status.Customer);
        if (status.LicenseId is not null) _licenseState.Add("Numéro de licence", status.LicenseId);
        _licenseState.Add(status.State == LicenseStates.Trial ? "Fin de l'essai" : "Échéance",
            status.ExpiresAt is { } d ? d.ToString("d MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) : "Aucune (perpétuelle)");
        _licenseState.Add("Postes", status.MaxStations == 0
            ? $"{status.UsedStations} actif(s) · illimité"
            : $"{status.UsedStations} actif(s) sur {status.MaxStations}");
        _licenseState.Add("Fonctions incluses", status.Features.Count == 0
            ? "Caisse et gestion de base"
            : "Caisse et gestion de base, " + string.Join(", ", status.Features.Select(LicenseFeatures.Label)));
        _licenseProblem.Text = status.Problem ?? string.Empty;
        _licenseProblem.Visible = !string.IsNullOrWhiteSpace(status.Problem);
        _installationCode.Text = status.InstallationCode;
        _licenseState.RequestPageLayout();
    }

    private async Task ImportLicenseFromFileAsync()
    {
        using OpenFileDialog dialog = new()
        {
            Title = "Choisir le fichier de licence",
            Filter = "Licence Pressing Éclat (*.lic)|*.lic|Tous les fichiers (*.*)|*.*"
        };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        FileInfo file = new(dialog.FileName);
        if (file.Length > 64 * 1024)
        {
            AppDialogs.Error(this, "Ce fichier est trop volumineux pour être une licence.");
            return;
        }

        await ImportLicenseAsync(await File.ReadAllTextAsync(dialog.FileName));
    }

    private async Task ImportLicenseFromClipboardAsync()
    {
        string text;
        try
        {
            text = Clipboard.GetText();
        }
        catch (Exception)
        {
            AppDialogs.Error(this, "Le presse-papiers est indisponible.");
            return;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            AppDialogs.Error(this, "Le presse-papiers est vide : copiez d'abord la clé de licence reçue.");
            return;
        }

        await ImportLicenseAsync(text);
    }

    private async Task ImportLicenseAsync(string text)
    {
        LicenseStatusDto? status = await Api.ImportLicenseAsync(text);
        if (!Alive || status is null) return;
        ShowLicense(status);
        LicenseBanner.Notify(status);
        AppDialogs.Info(this, "Licence activée", status.Message, MessageKind.Success);
    }

    private async Task ReleaseStationAsync()
    {
        StationRow? row = _stationList.Grid.SelectedItem<StationRow>();
        if (row is null) return;
        if (!AppDialogs.Confirm(this, "Libérer le poste",
                $"Libérer « {row.Name} » ? Ce poste devra se reconnecter et reprendra une place dans le quota.", "Libérer"))
            return;

        await Api.ReleaseLicenseStationAsync(row.Source.Id);
        _loadedTabs.Remove(TabLicense);
        await LoadLicenseAsync();
        Host.Toast("Poste libéré.");
    }
}

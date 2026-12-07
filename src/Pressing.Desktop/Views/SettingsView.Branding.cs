using Pressing.Core;
using Pressing.Core.Branding;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Views;

/// <summary>
/// Paramètres → Boutique → Identité visuelle : logo et couleurs de l'enseigne (marque blanche). Le logo est envoyé
/// immédiatement ; les couleurs avec « Enregistrer ». Le Desktop, le site client et les reçus les reprennent.
/// </summary>
public sealed partial class SettingsView
{
    private readonly PictureBox _logoPreview = new() { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White };
    private readonly Panel _primarySwatch = new();
    private readonly Panel _secondarySwatch = new();
    private InputBox? _primaryColor;
    private InputBox? _secondaryColor;

    private Control BuildBrandCard()
    {
        _primaryColor = TextField(SettingsKeys.BrandPrimaryColor, "Couleur principale", BrandPalette.DefaultPrimary);
        _secondaryColor = TextField(SettingsKeys.BrandSecondaryColor, "Couleur sombre", BrandPalette.DefaultSecondary);
        _primaryColor.TextChanged += (_, _) => UpdateSwatches();
        _secondaryColor.TextChanged += (_, _) => UpdateSwatches();

        FlatButton pickPrimary = new() { Text = "Choisir…", Kind = ButtonKind.Secondary, IconGlyph = Icons.Edit };
        FlatButton pickSecondary = new() { Text = "Choisir…", Kind = ButtonKind.Secondary, IconGlyph = Icons.Edit };
        pickPrimary.Click += (_, _) => PickColor(_primaryColor);
        pickSecondary.Click += (_, _) => PickColor(_secondaryColor);
        pickPrimary.Enabled = pickSecondary.Enabled = Session.IsAdmin;

        FlatButton uploadLogo = new() { Text = "Choisir un logo…", Kind = ButtonKind.Secondary, IconGlyph = Icons.Add };
        FlatButton removeLogo = new() { Text = "Retirer le logo", Kind = ButtonKind.Secondary, IconGlyph = Icons.Delete };
        uploadLogo.Enabled = removeLogo.Enabled = Session.IsAdmin;
        uploadLogo.Click += async (_, _) => await RunAsync(UploadLogoAsync);
        removeLogo.Click += async (_, _) => await RunAsync(RemoveLogoAsync);

        _logoPreview.Size = new Size(Theme.S(96), Theme.S(96));
        _primarySwatch.Size = _secondarySwatch.Size = new Size(Theme.S(40), Theme.S(40));
        _logoPreview.Image = BrandIdentity.Logo;

        FormGrid colors = new(2);
        colors.AddField("Couleur principale (#RRGGBB)", Row(_primaryColor, _primarySwatch, pickPrimary), 1,
            "Boutons, accents, site client et reçus.");
        colors.AddField("Couleur sombre (#RRGGBB)", Row(_secondaryColor, _secondarySwatch, pickSecondary), 1,
            "En-tête et pied de page du site client.");

        ActionBar logoActions = new(alignRight: false);
        logoActions.Add(uploadLogo);
        logoActions.Add(removeLogo);
        TextLabel help = new()
        {
            Text = "Logo PNG ou JPEG, carré de préférence (512 × 512 pixels), 1 Mo au plus. Il apparaît à la connexion, dans le menu, " +
                   "sur le site client et sur les reçus. Le nom et le slogan viennent de la carte « Identité de la boutique ».",
            Wrap = true, ForeColor = Theme.TextMuted, Font = Theme.F(9.5f)
        };

        UpdateSwatches();
        return Card("Identité visuelle", "Votre logo et vos couleurs : chaque pressing garde son image de marque.",
            new VStack(16).Add(Row(_logoPreview, new VStack(12).Add(help).Add(logoActions))).Add(colors));
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        FlowLayoutPanel row = new()
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Dock = DockStyle.Top,
            Margin = Padding.Empty, BackColor = Color.Transparent
        };
        foreach (Control c in controls)
        {
            c.Margin = new Padding(0, 0, Theme.S(12), 0);
            row.Controls.Add(c);
        }

        return row;
    }

    private void UpdateSwatches()
    {
        _primarySwatch.BackColor = ColorOf(_primaryColor?.Text, BrandPalette.DefaultPrimary);
        _secondarySwatch.BackColor = ColorOf(_secondaryColor?.Text, BrandPalette.DefaultSecondary);
    }

    private static Color ColorOf(string? text, string fallback) =>
        ColorTranslator.FromHtml(BrandPalette.Normalize(text) ?? fallback);

    private void PickColor(InputBox? box)
    {
        if (box is null) return;
        using ColorDialog dialog = new() { FullOpen = true, Color = ColorOf(box.Text, BrandPalette.DefaultPrimary) };
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
            box.Text = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
    }

    private async Task UploadLogoAsync()
    {
        using OpenFileDialog dialog = new() { Title = "Choisir le logo", Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg" };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        if (new FileInfo(dialog.FileName).Length > BrandingStore.MaxLogoBytes)
        {
            AppDialogs.Error(this, "Le logo dépasse 1 Mo : réduisez l'image (512 × 512 pixels suffisent).");
            return;
        }

        await Api.UploadBrandingLogoAsync(await File.ReadAllBytesAsync(dialog.FileName));
        await ApplyBrandNowAsync();
        Host.Toast("Logo enregistré.");
    }

    private async Task RemoveLogoAsync()
    {
        if (!AppDialogs.Confirm(this, "Retirer le logo", "Revenir au monogramme par défaut ?", "Retirer")) return;
        await Api.DeleteBrandingLogoAsync();
        await ApplyBrandNowAsync();
        Host.Toast("Logo retiré.");
    }

    /// <summary>Recharge l'identité et redessine toute la fenêtre (couleurs et logo appliqués sans redémarrer).</summary>
    private async Task ApplyBrandNowAsync()
    {
        await BrandIdentity.LoadAsync(Api);
        if (!Alive) return;
        _logoPreview.Image = BrandIdentity.Logo;
        if (FindForm() is { } form)
        {
            form.Text = BrandIdentity.Name;
            form.Invalidate(true);
        }
    }
}

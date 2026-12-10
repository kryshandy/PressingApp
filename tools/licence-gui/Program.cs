using System.Diagnostics;
using System.Text;

namespace Pressing.Licence.Gui;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

/// <summary>
/// Interface de l'outil éditeur tools/licence : chaque action lance pressing-licence.exe avec les bons arguments.
/// Mise en page fluide (TableLayoutPanel / FlowLayoutPanel avec retour à la ligne) : s'adapte à la taille de la fenêtre.
/// </summary>
internal sealed class MainForm : Form
{
    private static readonly string DossierEditeur =
        Environment.GetEnvironmentVariable("PRESSING_LICENCE_EDITEUR_DIR") is { Length: > 0 } d
            ? d
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PressingEclat-Editeur");

    // Émettre
    private readonly TextBox _client = new() { Dock = DockStyle.Fill, PlaceholderText = "Nom du pressing client" };
    private readonly ComboBox _edition = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _postes = new() { Width = 80, Minimum = 0, Maximum = 999, Value = 1 };
    private readonly DateTimePicker _expire = new() { Width = 140, Format = DateTimePickerFormat.Short, Value = DateTime.Today.AddYears(1) };
    private readonly CheckBox _perpetuelle = new() { Text = "Perpétuelle (sans échéance)", AutoSize = true };
    private readonly TextBox _installation = new() { Dock = DockStyle.Fill, PlaceholderText = "XXXX-XXXX-XXXX-XXXX (affiché chez le client : Paramètres → Licence)" };
    private readonly CheckBox _nonLiee = new() { Text = "Non liée à un poste (démonstration)", AutoSize = true };
    private readonly CheckBox _essai = new() { Text = "Licence d'essai officielle (30 jours, édition Entreprise)", AutoSize = true };
    private readonly TextBox _sortie = new() { Dock = DockStyle.Fill, PlaceholderText = "Vide = dossier « licences » de l'éditeur" };

    // Gérer
    private readonly TextBox _numero = new() { Dock = DockStyle.Fill, PlaceholderText = "PE-AAAAMMJJ-XXXX" };
    private readonly DateTimePicker _renewDate = new() { Width = 140, Format = DateTimePickerFormat.Short, Value = DateTime.Today.AddYears(1) };
    private readonly TextBox _motif = new() { Dock = DockStyle.Fill, PlaceholderText = "Motif de la révocation" };

    private readonly TextBox _log = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
        Dock = DockStyle.Fill, Font = new Font("Consolas", 9.5f), BackColor = Color.White
    };
    private readonly Label _statut = new() { Dock = DockStyle.Bottom, Height = 24, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };
    private readonly List<Button> _actions = [];
    private string _derniereLicence = string.Empty;

    public MainForm()
    {
        Text = "Pressing Éclat – Éditeur de licences";
        Font = new Font("Segoe UI", 10f);
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(640, 520);
        Size = new Size(980, 760);
        StartPosition = FormStartPosition.CenterScreen;

        _edition.Items.AddRange(["essentiel", "pro", "entreprise"]);
        _edition.SelectedIndex = 1;
        _perpetuelle.CheckedChanged += (_, _) => _expire.Enabled = !_perpetuelle.Checked;
        _nonLiee.CheckedChanged += (_, _) => _installation.Enabled = !_nonLiee.Checked;
        _essai.CheckedChanged += (_, _) =>
        {
            bool e = !_essai.Checked;
            _edition.Enabled = _postes.Enabled = _perpetuelle.Enabled = e;
            _expire.Enabled = e && !_perpetuelle.Checked;
        };

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(PageEmettre());
        tabs.TabPages.Add(PageGerer());
        tabs.TabPages.Add(PageAvance());

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.None };
        split.Panel1.Controls.Add(tabs);
        var sortieBar = Barre(
            Btn("Copier la dernière licence", CopierLicence),
            Btn("Ouvrir le dossier des licences", () => OuvrirDossier(Path.Combine(DossierEditeur, "licences"))),
            Btn("Effacer", () => _log.Clear()));
        var resultat = new GroupBox { Text = "Résultat", Dock = DockStyle.Fill, Padding = new Padding(8) };
        resultat.Controls.Add(_log);
        resultat.Controls.Add(sortieBar);
        sortieBar.Dock = DockStyle.Bottom;
        split.Panel2.Controls.Add(resultat);

        Controls.Add(split);
        Controls.Add(_statut);
        Load += (_, _) => { split.SplitterDistance = (int)(split.Height * 0.62); };
        Shown += async (_, _) => await InitialiserAsync();
    }

    // ---------- Pages ----------

    private TabPage PageEmettre()
    {
        var t = Grille();
        Ligne(t, "Client *", _client);
        Ligne(t, "Édition", _edition);
        Ligne(t, "Postes", Flux(_postes, Lbl("0 = illimité")));
        Ligne(t, "Expire le", Flux(_expire, _perpetuelle));
        Ligne(t, "Code d'installation", _installation);
        Ligne(t, "", Flux(_nonLiee, _essai));
        Ligne(t, "Fichier .lic", Flux2(_sortie, Btn("Parcourir…", ChoisirSortie)));
        var emettre = Btn("Émettre la licence", Emettre, principal: true);
        Ligne(t, "", Flux(emettre));
        return Page("1. Émettre une licence", t);
    }

    private TabPage PageGerer()
    {
        var t = Grille();
        Ligne(t, "Licence n°", _numero);
        Ligne(t, "Nouvelle échéance", Flux(_renewDate, Btn("Renouveler", Renouveler)));
        Ligne(t, "Motif", Flux2(_motif, Btn("Révoquer", Revoquer)));
        Ligne(t, "", Barre(
            Btn("Vérifier un fichier .lic…", Verifier),
            Btn("Liste des licences", () => _ = Lancer("liste")),
            Btn("Statistiques", () => _ = Lancer("stats")),
            Btn("Tableau de bord (navigateur)", () => _ = Lancer("tableau"))));
        return Page("2. Gérer", t);
    }

    private TabPage PageAvance()
    {
        var t = Grille();
        var info = Lbl("La clé de signature est créée UNE SEULE FOIS par l'éditeur. Elle sert à signer toutes les licences : " +
                       "on ne la recrée jamais. Pour créer une licence client, utilisez l'onglet « Émettre ».");
        info.MaximumSize = new Size(900, 0);
        Ligne(t, "", info);
        Ligne(t, "", Barre(
            Btn("Code d'installation de ce poste", () => _ = Lancer("code")),
            Btn("Créer la clé de signature…", CreerCle),
            Btn("Ouvrir le dossier éditeur", () => OuvrirDossier(DossierEditeur))));
        return Page("3. Avancé", t);
    }

    // ---------- Actions ----------

    private async Task InitialiserAsync()
    {
        bool cle = File.Exists(Path.Combine(DossierEditeur, "licence-privee.pem"));
        _statut.Text = cle
            ? "✔ Clé de signature présente : prêt à émettre des licences."
            : "⚠ Aucune clé de signature : onglet « Avancé » → « Créer la clé de signature » (une seule fois).";
        _statut.ForeColor = cle ? Color.DarkGreen : Color.DarkOrange;
        if (string.IsNullOrWhiteSpace(_installation.Text))
        {
            (int code, string sortie) = await Executer(["code"], journal: false);
            string c = sortie.Trim();
            if (code == 0 && c.Length is > 0 and < 40) _installation.PlaceholderText = $"XXXX-XXXX-XXXX-XXXX (ce poste : {c})";
        }
    }

    private void ChoisirSortie()
    {
        using var d = new SaveFileDialog { Filter = "Licence (*.lic)|*.lic", DefaultExt = "lic", FileName = NomFichier() };
        if (d.ShowDialog(this) == DialogResult.OK) _sortie.Text = d.FileName;
    }

    private string NomFichier()
    {
        string n = string.Concat((_client.Text.Trim().Length > 0 ? _client.Text.Trim() : "licence").Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        return $"{n}-{DateTime.Today:yyyyMMdd}.lic";
    }

    private async void Emettre()
    {
        if (string.IsNullOrWhiteSpace(_client.Text)) { Erreur("Le nom du client est obligatoire."); _client.Focus(); return; }
        string code = _installation.Text.Trim().ToUpperInvariant();
        if (!_nonLiee.Checked && code.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(code, @"^[A-Z0-9]{4}(-[A-Z0-9]{4}){3}$"))
        { Erreur("Code d'installation invalide : format attendu XXXX-XXXX-XXXX-XXXX."); _installation.Focus(); return; }
        if (!_nonLiee.Checked && code.Length == 0 &&
            MessageBox.Show(this, "Aucun code d'installation : la licence ne sera liée à aucun poste.\nContinuer ?", "Licence non liée",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        var a = new List<string> { "emettre" };
        if (_essai.Checked) a.Add("--essai");
        a.AddRange(["--client", _client.Text.Trim()]);
        if (!_essai.Checked)
        {
            a.AddRange(["--edition", (string)_edition.SelectedItem!, "--postes", _postes.Value.ToString()]);
            if (_perpetuelle.Checked) a.Add("--perpetuelle"); else a.AddRange(["--expire", _expire.Value.ToString("yyyy-MM-dd")]);
        }
        if (_nonLiee.Checked || code.Length == 0) { if (!_essai.Checked) a.Add("--non-liee"); }
        else a.AddRange(["--installation", code]);
        if (!string.IsNullOrWhiteSpace(_sortie.Text)) a.AddRange(["--sortie", _sortie.Text.Trim()]);

        (int rc, string sortie) = await Lancer([.. a]);
        if (rc == 0)
        {
            int i = sortie.IndexOf("PRESSING-ECLAT-LICENCE", StringComparison.Ordinal);
            _derniereLicence = i >= 0 ? sortie[i..].Trim() : string.Empty;
            _statut.Text = "✔ Licence émise. « Copier la dernière licence » pour l'envoyer au client, ou envoyez le fichier .lic.";
            _statut.ForeColor = Color.DarkGreen;
        }
    }

    private void Verifier()
    {
        using var d = new OpenFileDialog { Filter = "Licence (*.lic)|*.lic|Tous|*.*" };
        if (d.ShowDialog(this) == DialogResult.OK) _ = Lancer("verifier", d.FileName);
    }

    private void CreerCle()
    {
        if (File.Exists(Path.Combine(DossierEditeur, "licence-privee.pem")))
        {
            MessageBox.Show(this, "La clé de signature existe déjà : il n'y a rien à faire.\n\nPour créer une licence client, utilisez l'onglet « 1. Émettre une licence ».",
                "Clé déjà présente", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this, "La clé de signature se crée UNE SEULE FOIS : toutes les licences vendues en dépendent.\n\nLa créer maintenant ?",
                "Créer la clé de signature", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            _ = Lancer("cle");
    }

    private void Renouveler()
    {
        if (string.IsNullOrWhiteSpace(_numero.Text)) { Erreur("Indiquez le numéro de licence."); return; }
        _ = Lancer("renouveler", _numero.Text.Trim(), "--expire", _renewDate.Value.ToString("yyyy-MM-dd"));
    }

    private void Revoquer()
    {
        if (string.IsNullOrWhiteSpace(_numero.Text) || string.IsNullOrWhiteSpace(_motif.Text)) { Erreur("Numéro et motif sont obligatoires."); return; }
        if (MessageBox.Show(this, $"Révoquer définitivement la licence {_numero.Text.Trim()} ?", "Confirmation",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _ = Lancer("revoquer", _numero.Text.Trim(), "--motif", _motif.Text.Trim());
    }

    private void CopierLicence()
    {
        if (_derniereLicence.Length == 0) { Erreur("Aucune licence émise dans cette session."); return; }
        Clipboard.SetText(_derniereLicence);
        _statut.Text = "✔ Licence copiée dans le presse-papiers."; _statut.ForeColor = Color.DarkGreen;
    }

    private void OuvrirDossier(string dossier)
    {
        Directory.CreateDirectory(dossier);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dossier}\"") { UseShellExecute = true });
    }

    private void Erreur(string m)
    {
        _statut.Text = "✖ " + m; _statut.ForeColor = Color.Firebrick;
        Log("Erreur : " + m);
    }

    private void Log(string s) => _log.AppendText(s.Replace("\r\n", "\n").Replace("\n", Environment.NewLine) + Environment.NewLine);

    // ---------- Exécution de l'outil console ----------

    private async Task<(int Code, string Sortie)> Lancer(params string[] args)
    {
        foreach (var b in _actions) b.Enabled = false;
        UseWaitCursor = true;
        try { return await Executer(args, journal: true); }
        finally { UseWaitCursor = false; foreach (var b in _actions) b.Enabled = true; }
    }

    private async Task<(int, string)> Executer(string[] args, bool journal)
    {
        string? exe = TrouverOutil(out string? dll, out string? proj);
        var psi = new ProcessStartInfo
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        if (exe != null || dll != null)
        {
            // Fichiers .lic sans chemin explicite : dans le dossier « licences » de l'éditeur, jamais dans le dossier courant.
            string licences = Path.Combine(DossierEditeur, "licences");
            Directory.CreateDirectory(licences);
            psi.WorkingDirectory = licences;
        }
        if (exe != null) psi.FileName = exe;
        else if (dll != null) { psi.FileName = "dotnet"; psi.ArgumentList.Add(dll); }
        else if (proj != null) { psi.FileName = "dotnet"; foreach (string s in new[] { "run", "--project", proj, "-c", "Release", "--" }) psi.ArgumentList.Add(s); }
        else { if (journal) Erreur("pressing-licence.exe introuvable : placez-le à côté de cette application."); return (-1, string.Empty); }
        foreach (string a in args) psi.ArgumentList.Add(a);

        if (journal) Log($"> {args[0]} …");
        try
        {
            using var p = Process.Start(psi)!;
            Task<string> o = p.StandardOutput.ReadToEndAsync(), e = p.StandardError.ReadToEndAsync();
            await p.WaitForExitAsync();
            string so = await o, se = await e;
            if (journal)
            {
                if (so.Length > 0) Log(so.TrimEnd());
                if (se.Length > 0) Log(se.TrimEnd());
                if (p.ExitCode != 0) Erreur(se.Trim().Split('\n')[0].Replace("Erreur : ", "").Trim() is { Length: > 0 } m ? m : $"échec (code {p.ExitCode}).");
                Log(string.Empty);
            }
            return (p.ExitCode, so);
        }
        catch (Exception ex) { if (journal) Erreur(ex.Message); return (-1, string.Empty); }
    }

    /// <summary>pressing-licence.exe à côté de l'interface (version livrée), sinon tools/licence du dépôt.</summary>
    private static string? TrouverOutil(out string? dll, out string? proj)
    {
        dll = proj = null;
        string voisin = Path.Combine(AppContext.BaseDirectory, "pressing-licence.exe");
        if (File.Exists(voisin)) return voisin;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            string p = Path.Combine(d.FullName, "tools", "licence", "Pressing.Licence.csproj");
            if (!File.Exists(p)) continue;
            proj = p;
            foreach (string cfg in new[] { "Release", "Debug" })
            {
                string b = Path.Combine(Path.GetDirectoryName(p)!, "bin", cfg, "net10.0");
                if (File.Exists(Path.Combine(b, "pressing-licence.exe"))) return Path.Combine(b, "pressing-licence.exe");
                if (File.Exists(Path.Combine(b, "pressing-licence.dll"))) { dll = Path.Combine(b, "pressing-licence.dll"); return null; }
            }
            return null;
        }
        return null;
    }

    // ---------- Mise en page fluide ----------

    private static TabPage Page(string titre, Control contenu)
    {
        var page = new TabPage(titre) { AutoScroll = true, Padding = new Padding(12) };
        page.Controls.Add(contenu);
        return page;
    }

    private static TableLayoutPanel Grille()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return t;
    }

    private static void Ligne(TableLayoutPanel t, string libelle, Control c)
    {
        int r = t.RowCount++;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new Label { Text = libelle, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 12, 3) }, 0, r);
        c.Margin = new Padding(3, 4, 3, 4);
        if (c is not FlowLayoutPanel && c is not TableLayoutPanel && c.Dock != DockStyle.Fill) c.Anchor = AnchorStyles.Left;
        t.Controls.Add(c, 1, r);
    }

    private static Label Lbl(string t) => new() { Text = t, AutoSize = true, Margin = new Padding(6, 6, 3, 3) };

    /// <summary>Contrôles côte à côte, renvoyés à la ligne si la fenêtre est étroite.</summary>
    private static FlowLayoutPanel Flux(params Control[] c)
    {
        var f = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        f.Controls.AddRange(c);
        return f;
    }

    private static FlowLayoutPanel Barre(params Control[] c)
    {
        var f = Flux(c);
        f.Padding = new Padding(0, 4, 0, 0);
        return f;
    }

    /// <summary>Un champ qui s'étire + un bouton à droite.</summary>
    private static TableLayoutPanel Flux2(Control champ, Control bouton)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        champ.Dock = DockStyle.Fill;
        t.Controls.Add(champ, 0, 0);
        t.Controls.Add(bouton, 1, 0);
        return t;
    }

    private Button Btn(string t, Action a, bool principal = false)
    {
        var b = new Button { Text = t, AutoSize = true, MinimumSize = new Size(100, 32), Padding = new Padding(8, 2, 8, 2) };
        if (principal)
        {
            b.Font = new Font(Font.FontFamily, 10.5f, FontStyle.Bold);
            b.BackColor = Color.FromArgb(201, 162, 39); b.ForeColor = Color.Black; b.FlatStyle = FlatStyle.Flat;
            b.MinimumSize = new Size(200, 38);
            AcceptButton = b;
        }
        b.Click += (_, _) => a();
        _actions.Add(b);
        return b;
    }
}

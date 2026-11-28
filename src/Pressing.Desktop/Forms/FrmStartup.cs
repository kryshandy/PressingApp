using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Forms;

/// <summary>Fenêtre de démarrage du mode serveur : affiche l'avancement pendant que le Desktop lance l'API, le site et ngrok.</summary>
public sealed class FrmStartup : Form
{
    private readonly ServerHost _host;
    private readonly TextLabel _step;

    public FrmStartup(ServerHost host)
    {
        _host = host;
        AutoScaleMode = AutoScaleMode.None;
        Text = "Pressing Éclat";
        Font = Theme.Body;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(Theme.S(480), Theme.S(200));

        TextLabel title = new() { Text = "Démarrage du serveur", Font = Theme.Semi(16f), ForeColor = Theme.TitleText };
        _step = new TextLabel { Text = "Préparation…", Font = Theme.F(10f), ForeColor = Theme.TextMuted, Wrap = true };
        TextLabel hint = new() { Text = "L'API et le site de ce poste se lancent en arrière-plan. Cela peut prendre quelques secondes.", Font = Theme.F(9.5f), ForeColor = Theme.TextFaint, Wrap = true };
        int x = Theme.PageGutter;
        int w = ClientSize.Width - 2 * x;
        title.SetBounds(x, Theme.S(36), w, Theme.S(32));
        _step.SetBounds(x, Theme.S(84), w, Theme.S(28));
        hint.SetBounds(x, Theme.S(124), w, Theme.S(48));
        Controls.Add(title);
        Controls.Add(_step);
        Controls.Add(hint);

        Shown += async (_, _) =>
        {
            Progress<string> progress = new(text => _step.Text = text);
            try
            {
                Result = await _host.StartAsync(progress);
            }
            catch (Exception ex)
            {
                Result = new ServerStartResult(false, "Le démarrage du serveur a échoué : " + ex.Message, Array.Empty<string>());
            }

            Close();
        };
    }

    public ServerStartResult? Result { get; private set; }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.DarkTitleBar(this);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Fermeture manuelle avant la fin : on attend le démarrage plutôt que de laisser des processus à moitié lancés.
        if (Result is null && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            return;
        }

        base.OnFormClosing(e);
    }
}

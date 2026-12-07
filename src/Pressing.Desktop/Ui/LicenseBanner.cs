using Pressing.Core.Licensing;

namespace Pressing.Desktop.Ui;

/// <summary>
/// Bandeau de licence sous l'en-tête : fin d'essai (≤ 14 jours), échéance proche (≤ 30 jours), grâce ou mode restreint.
/// Invisible le reste du temps : l'écran de travail reste calme.
/// </summary>
public sealed class LicenseBanner : Control
{
    private static readonly List<WeakReference<LicenseBanner>> Instances = [];
    private readonly Label _text = new() { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.F(10f) };
    private readonly FlatButton _action = new() { Kind = ButtonKind.Secondary, Text = "Gérer la licence", IconGlyph = Icons.Key, Dock = DockStyle.Right };

    public LicenseBanner(bool canManage, Action manage)
    {
        Height = Theme.S(48);
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        Padding = new Padding(Theme.S(32), Theme.S(6), Theme.S(32), Theme.S(6));
        Visible = false;
        _action.Visible = canManage;
        _action.Click += (_, _) => manage();
        Controls.Add(_text);
        Controls.Add(_action);
        lock (Instances) Instances.Add(new WeakReference<LicenseBanner>(this));
    }

    /// <summary>Met à jour tous les bandeaux ouverts (après un import de licence par exemple).</summary>
    public static void Notify(LicenseStatusDto status)
    {
        lock (Instances)
        {
            Instances.RemoveAll(w => !w.TryGetTarget(out LicenseBanner? b) || b.IsDisposed);
            foreach (WeakReference<LicenseBanner> w in Instances)
            {
                if (w.TryGetTarget(out LicenseBanner? banner)) banner.Show(status);
            }
        }
    }

    public static bool ShouldShow(LicenseStatusDto status) => status.State switch
    {
        LicenseStates.Trial => status.DaysLeft is <= 14,
        LicenseStates.Active => status.DaysLeft is <= LicenseEvaluator.RenewalWarningDays,
        _ => true
    };

    public void Show(LicenseStatusDto status)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => Show(status));
            return;
        }

        Color tone = status.State is LicenseStates.Restricted ? Theme.Red
            : status.State is LicenseStates.Grace ? Theme.Amber
            : status.State is LicenseStates.Trial ? Theme.Blue
            : Theme.Amber;
        BackColor = Theme.Mix(Theme.Background, tone, 0.18f);
        _text.BackColor = BackColor;
        _text.ForeColor = Theme.Text;
        _text.Text = "●  " + status.Message;
        Visible = ShouldShow(status);
        Parent?.PerformLayout();
    }
}

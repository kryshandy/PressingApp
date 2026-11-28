using System.Drawing.Printing;
using Pressing.Client;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Payments;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop.Dialogs;

/// <summary>QR code centré sur fond blanc (les applications le lisent mal sur fond sombre).</summary>
internal sealed class PaymentQrHolder : Control
{
    private Image? _image;

    public PaymentQrHolder()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Height = Theme.S(280);
    }

    /// <summary>Contenu encodé dans le QR code affiché (adresse de paiement) : sert aussi aux tests.</summary>
    public string? Content { get; private set; }

    public Image? Image => _image;

    public void SetContent(string? value)
    {
        Content = value;
        _image?.Dispose();
        _image = null;
        if (!string.IsNullOrWhiteSpace(value))
        {
            using MemoryStream stream = new(PaymentQr.Png(value, 10));
            using Image raw = Image.FromStream(stream);
            _image = new Bitmap(raw);
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.BackOf(this));
        if (_image is null)
        {
            return;
        }

        int side = Theme.S(264);
        Rectangle target = new((Width - side) / 2, (Height - side) / 2, side, side);
        e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        e.Graphics.FillRectangle(Brushes.White, target);
        e.Graphics.DrawImage(_image, Rectangle.Inflate(target, -Theme.S(8), -Theme.S(8)));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _image?.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>
/// Paiement du solde par QR code au comptoir : choix du fournisseur (CamerPay ou SasPay), création du paiement pour le
/// solde exact, QR code de l'adresse de paiement, sondage du statut toutes les 3 secondes jusqu'à « Paiement reçu »
/// (l'encaissement n'est créé qu'une seule fois, côté API). Annuler arrête le sondage.
/// </summary>
public sealed class OnlinePaymentQrDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly OrderDto _order;
    private readonly SelectBox _provider = new();
    private readonly FieldBox _providerField;
    private readonly PaymentQrHolder _qr = new() { Visible = false };
    private readonly TextLabel _status = new() { Font = Theme.Semi(12f), ForeColor = Theme.Amber, Wrap = true, Visible = false };
    private readonly TextLabel _detail = new() { Font = Theme.F(9.5f), ForeColor = Theme.TextMuted, Wrap = true, Visible = false };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 3000 };
    private bool _polling;

    public OnlinePaymentQrDialog(PressingApiClient api, OrderDto order, IReadOnlyList<PaymentProviderDto> providers)
        : base("Paiement par QR code", $"{order.TicketNumber} · {order.ClientName}", 560, 760)
    {
        _api = api;
        _order = order;
        Primary.Text = "Afficher le QR code";
        Primary.IconGlyph = Icons.Check;

        List<Choice<string>> choices = providers.Where(p => !p.ManualConfirmation)
            .Select(p => new Choice<string>(p.Id, p.Label)).ToList();
        _provider.SetChoices(choices, choices.FirstOrDefault()?.Value);
        _providerField = new FieldBox("Fournisseur de paiement", _provider);
        Primary.Enabled = choices.Count > 0;

        // Blocs empilés de bas en haut : le dernier ajouté s'affiche en premier.
        Body.Controls.Add(_detail);
        Body.Controls.Add(_status);
        Body.Controls.Add(Summary.Strip(
            ("Solde à payer", Fmt.Money(order.Balance), Theme.Amber),
            ("Ticket", order.TicketNumber, null)));
        Body.Controls.Add(_qr);
        Body.Controls.Add(_providerField);

        Primary.Click += async (_, _) => await PrimaryAsync();
        _timer.Tick += async (_, _) => await PollOnceAsync();
        Secondary.Click += (_, _) => _timer.Stop();
        FormClosed += (_, _) => _timer.Stop();
    }

    /// <summary>Paiement en ligne suivi par ce dialogue (null avant la création).</summary>
    public OnlinePaymentDto? Payment { get; private set; }

    /// <summary>Adresse encodée dans le QR code affiché.</summary>
    public string? QrContent => _qr.Content;

    public bool Paid => Payment?.Status == OnlinePaymentStatus.Completed;

    public string StatusText => _status.Text;

    private async Task PrimaryAsync()
    {
        if (Payment is not null)
        {
            _timer.Stop();
            DialogResult = DialogResult.OK;
            return;
        }

        await StartAsync();
    }

    /// <summary>Crée le paiement pour le solde exact et affiche le QR code ; démarre le sondage.</summary>
    public async Task StartAsync(string? provider = null)
    {
        ShowError(null);
        string? chosen = provider ?? _provider.SelectedValue<string>();
        bool ok = await UiRun.RunAsync(this, async () =>
        {
            StartOnlinePaymentResponse? started = await _api.StartStaffOnlinePaymentAsync(_order.Id, chosen);
            if (started is null || string.IsNullOrWhiteSpace(started.PayUrl))
            {
                throw new InvalidOperationException("Le service de paiement n'a pas fourni d'adresse.");
            }

            Payment = (await _api.GetOrderOnlinePaymentsAsync(_order.Id))?.FirstOrDefault(p => p.Id == started.Id);
            _qr.SetContent(started.PayUrl);
        }, "Paiement par QR code impossible");
        if (!ok || Payment is null)
        {
            return;
        }

        _providerField.Visible = false;
        _qr.Visible = true;
        Primary.Text = "Fermer";
        Primary.Enabled = true;
        ApplyStatus(Payment);
        _timer.Start();
        FitToContent();
    }

    /// <summary>Relit le statut (route de relecture existante) : une seule relecture à la fois.</summary>
    public async Task PollOnceAsync()
    {
        if (_polling || Payment is null || IsDisposed)
        {
            return;
        }

        _polling = true;
        try
        {
            OnlinePaymentDto? updated = await _api.CheckOnlinePaymentAsync(Payment.Id);
            if (updated is not null && !IsDisposed)
            {
                Payment = updated;
                ApplyStatus(updated);
            }
        }
        catch (ApiException)
        {
            // Réseau ou service indisponible : on réessaie au prochain tour.
        }
        finally
        {
            _polling = false;
        }
    }

    private void ApplyStatus(OnlinePaymentDto payment)
    {
        _status.Visible = true;
        _detail.Visible = true;
        switch (payment.Status)
        {
            case OnlinePaymentStatus.Completed:
                _timer.Stop();
                _status.ForeColor = Theme.Green;
                _status.Text = "Paiement reçu";
                _detail.Text = $"{Fmt.Money(payment.Amount)} encaissés sur {payment.TicketNumber}. Vous pouvez fermer cette fenêtre.";
                _qr.Visible = false;
                Primary.Text = "Fermer";
                Secondary.Visible = false;
                break;
            case OnlinePaymentStatus.Failed or OnlinePaymentStatus.Cancelled or OnlinePaymentStatus.AmountMismatch:
                _status.ForeColor = Theme.Red;
                _status.Text = payment.StatusLabel;
                _detail.Text = string.IsNullOrWhiteSpace(payment.FailureReason) ? "Le paiement n'a pas abouti." : payment.FailureReason!;
                break;
            default:
                _status.ForeColor = Theme.Amber;
                _status.Text = "En attente du paiement du client…";
                _detail.Text = "Le client scanne le QR code avec son téléphone. Cette fenêtre vérifie le paiement toutes les 3 secondes.";
                break;
        }

        FitToContent();
    }
}

/// <summary>
/// QR code du lien de paiement SasPay fixe (SASPAY_PAYMENT_LINK_URL) : à poser au comptoir ou à montrer au client. Le client
/// saisit lui-même le montant : la fenêtre affiche le montant exact et le ticket à indiquer. Le lien ne prévient pas
/// l'application : le personnel confirme ensuite le paiement reçu.
/// </summary>
public sealed class SasPayLinkQrDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly string _linkUrl;
    private readonly OrderDto? _order;
    private readonly PaymentQrHolder _qr = new();
    private readonly FlatButton? _confirm;
    private readonly bool _register;

    public SasPayLinkQrDialog(PressingApiClient api, string linkUrl, OrderDto? order, bool canConfirm = false, bool registerPayment = true)
        : base("QR du lien de paiement SasPay", order is null ? "À imprimer et poser au comptoir" : $"{order.TicketNumber} · {order.ClientName}", 560, 760)
    {
        _api = api;
        _linkUrl = linkUrl;
        _order = order;
        _register = registerPayment;
        Primary.Text = "Fermer";
        Primary.IconGlyph = Icons.Check;
        Secondary.Visible = false;

        Body.Controls.Add(new TextLabel
        {
            Text = order is null
                ? "Le client saisit le montant de son ticket et indique le numéro du ticket sur la page SasPay. Le paiement est ensuite confirmé par le personnel depuis le détail de la commande."
                : "Le client saisit exactement ce montant et indique le ticket sur la page SasPay. Le lien ne prévient pas l'application : confirmez le paiement reçu depuis le détail de la commande.",
            Font = Theme.F(9.5f),
            ForeColor = Theme.TextMuted,
            Wrap = true
        });
        if (order is not null)
        {
            Body.Controls.Add(Summary.Strip(
                ("Montant exact à saisir", Fmt.Money(order.Balance), Theme.Amber),
                ("Ticket à indiquer", order.TicketNumber, null)));
        }

        _qr.SetContent(linkUrl);
        Body.Controls.Add(_qr);

        FlatButton print = AddExtraButton("Imprimer", ButtonKind.Secondary, Icons.Print);
        print.Click += (_, _) => PrintQr();
        if (order is not null && canConfirm)
        {
            _confirm = AddExtraButton("Confirmer le paiement reçu", ButtonKind.Secondary, Icons.Check);
            _confirm.Click += async (_, _) => await ConfirmAsync();
        }
    }

    public string? QrContent => _qr.Content;

    /// <summary>Paiement par lien créé pour la commande (permet la confirmation manuelle ensuite).</summary>
    public OnlinePaymentDto? Payment { get; private set; }

    /// <summary>Enregistre le paiement « lien SasPay » de la commande (en attente de confirmation par le personnel).</summary>
    public async Task InitAsync()
    {
        if (_order is null || Payment is not null)
        {
            return;
        }

        await UiRun.RunAsync(this, async () =>
        {
            StartOnlinePaymentResponse? started = await _api.StartStaffOnlinePaymentAsync(_order.Id, PaymentProviders.SasPayLink);
            Payment = (await _api.GetOrderOnlinePaymentsAsync(_order.Id))?.FirstOrDefault(p => p.Id == started?.Id);
        }, "Lien de paiement indisponible");
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_register)
        {
            _ = InitAsync();
        }
    }

    private async Task ConfirmAsync()
    {
        await InitAsync();
        if (Payment is null)
        {
            return;
        }

        using ConfirmSasPayDialog dialog = new(_api, Payment);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            DialogResult = DialogResult.OK;
        }
    }

    private void PrintQr()
    {
        try
        {
            using PrintDocument document = new();
            document.DocumentName = "QR du lien SasPay";
            document.PrintPage += (_, e) =>
            {
                Graphics g = e.Graphics!;
                using Font title = new("Segoe UI", 20f, FontStyle.Bold);
                using Font text = new("Segoe UI", 12f);
                Rectangle page = e.MarginBounds;
                g.DrawString("Payer par SasPay", title, Brushes.Black, page.Left, page.Top);
                using MemoryStream stream = new(PaymentQr.Png(_linkUrl, 10));
                using Image image = Image.FromStream(stream);
                int side = Math.Min(page.Width, 420);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.DrawImage(image, page.Left, page.Top + 60, side, side);
                g.DrawString("Scannez le QR code, saisissez le montant de votre ticket\net indiquez le numéro du ticket.", text,
                    Brushes.Black, page.Left, page.Top + 80 + side);
                e.HasMorePages = false;
            };
            using PrintDialog picker = new() { Document = document };
            if (picker.ShowDialog(this) == DialogResult.OK)
            {
                document.Print();
            }
        }
        catch (Exception ex) when (ex is InvalidPrinterException or System.ComponentModel.Win32Exception)
        {
            ShowError("Impression impossible : vérifiez l'imprimante.");
        }
    }
}

/// <summary>Confirmation par le personnel d'un paiement reçu par lien SasPay : référence SasPay obligatoire, une seule fois.</summary>
public sealed class ConfirmSasPayDialog : DialogForm
{
    private readonly PressingApiClient _api;
    private readonly OnlinePaymentDto _payment;
    private readonly InputBox _reference = new() { PlaceholderText = "Référence de la transaction SasPay" };

    public ConfirmSasPayDialog(PressingApiClient api, OnlinePaymentDto payment)
        : base("Confirmer le paiement reçu", $"{payment.TicketNumber} · {payment.ClientName}", 540, 420)
    {
        _api = api;
        _payment = payment;
        Primary.Text = "Confirmer";
        Primary.IconGlyph = Icons.Check;

        Body.Controls.Add(new TextLabel
        {
            Text = "Vérifiez dans votre tableau de bord SasPay que le paiement est bien arrivé, puis recopiez sa référence. Le paiement n'est enregistré qu'une seule fois.",
            Font = Theme.F(9.5f),
            ForeColor = Theme.TextMuted,
            Wrap = true
        });
        Body.Controls.Add(new FieldBox("Référence SasPay", _reference));
        Body.Controls.Add(Summary.Strip(
            ("Montant attendu", Fmt.Money(payment.Amount), Theme.Amber),
            ("Facture", payment.InvoiceId, null)));

        Primary.Click += async (_, _) => await SubmitAsync();
        Shown += (_, _) => _reference.Focus();
    }

    public OnlinePaymentDto? Result { get; private set; }

    public async Task SubmitAsync()
    {
        string reference = _reference.Text.Trim();
        if (reference.Length < 3)
        {
            ShowError("Saisissez la référence SasPay du paiement.");
            _reference.Focus();
            return;
        }

        ShowError(null);
        bool ok = await UiRun.RunAsync(this, async () => Result = await _api.ConfirmOnlinePaymentAsync(_payment.Id, reference),
            "Confirmation impossible");
        if (ok)
        {
            DialogResult = DialogResult.OK;
        }
    }

    public void SetReference(string value) => _reference.Text = value;
}

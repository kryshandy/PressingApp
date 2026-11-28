using QRCoder;

namespace Pressing.Core.Payments;

/// <summary>Génération des QR codes de paiement (PNG) : reçu PDF, site, dialogues du Desktop.</summary>
public static class PaymentQr
{
    public static byte[] Png(string value, int pixelsPerModule = 8)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Contenu du QR code vide.", nameof(value));
        using var generator = new QRCodeGenerator();
        using QRCodeData data = generator.CreateQrCode(value, QRCodeGenerator.ECCLevel.Q);
        using var code = new PngByteQRCode(data);
        return code.GetGraphic(pixelsPerModule);
    }

    public static string DataUri(string value, int pixelsPerModule = 6) =>
        "data:image/png;base64," + Convert.ToBase64String(Png(value, pixelsPerModule));
}

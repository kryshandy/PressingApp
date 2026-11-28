using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Pressing.Core.Payments;

/// <summary>
/// Signature des webhooks SasPay (https://docs.saspay.me/api-reference/webhooks) : en-tête <c>X-Webhook-Signature</c> =
/// HMAC-SHA256 hexadécimal minuscule de « {timestamp}.{corps brut} » avec le secret de signature, en-tête
/// <c>X-Webhook-Timestamp</c> en secondes Unix, tolérance de 5 minutes, comparaison à temps constant.
/// Le corps est signé tel que reçu (octets bruts), jamais re-sérialisé.
/// </summary>
public static class SasPaySignature
{
    public const string SignatureHeader = "X-Webhook-Signature";
    public const string TimestampHeader = "X-Webhook-Timestamp";
    public const string EventHeader = "X-Webhook-Event";

    public static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(300);

    public static string Compute(string secret, string timestamp, ReadOnlySpan<byte> rawBody)
    {
        byte[] prefix = Encoding.UTF8.GetBytes(timestamp + ".");
        byte[] signed = new byte[prefix.Length + rawBody.Length];
        prefix.CopyTo(signed, 0);
        rawBody.CopyTo(signed.AsSpan(prefix.Length));
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signed)).ToLowerInvariant();
    }

    public static bool IsValid(
        string secret, string? timestamp, ReadOnlySpan<byte> rawBody, string? supplied, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(supplied) || string.IsNullOrWhiteSpace(timestamp))
            return false;

        if (!long.TryParse(timestamp.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long seconds)) return false;
        DateTimeOffset sent;
        try
        {
            sent = DateTimeOffset.FromUnixTimeSeconds(seconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        if ((now - sent).Duration() > Tolerance) return false;

        byte[] suppliedBytes;
        try
        {
            suppliedBytes = Convert.FromHexString(supplied.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        byte[] expected = Convert.FromHexString(Compute(secret, timestamp.Trim(), rawBody));
        return suppliedBytes.Length == expected.Length && CryptographicOperations.FixedTimeEquals(suppliedBytes, expected);
    }
}

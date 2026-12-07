using System.Security.Cryptography;
using System.Text;

namespace Pressing.Core.Payments;

/// <summary>Signature des webhooks CamerPay : HMAC-SHA256 hexadécimal minuscule de « uuid|invoice_id|status|amount ».</summary>
public static class CamerPaySignature
{
    public static string Compute(string secret, string uuid, string invoiceId, string status, string amount)
    {
        byte[] hash = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes($"{uuid}|{invoiceId}|{status}|{amount}"));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>Comparaison à temps constant ; une signature mal formée est simplement refusée.</summary>
    public static bool IsValid(string secret, string uuid, string invoiceId, string status, string amount, string? supplied)
    {
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(supplied)) return false;

        byte[] suppliedBytes;
        try
        {
            suppliedBytes = Convert.FromHexString(supplied.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        byte[] expected = Convert.FromHexString(Compute(secret, uuid, invoiceId, status, amount));
        return suppliedBytes.Length == expected.Length && CryptographicOperations.FixedTimeEquals(suppliedBytes, expected);
    }
}

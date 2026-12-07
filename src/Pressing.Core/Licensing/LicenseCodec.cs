using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pressing.Core.Licensing;

/// <summary>
/// Format texte d'une licence : « PRESSING-ECLAT-LICENCE-1 » puis « charge.signature » (base64url).
/// La charge est le JSON de <see cref="LicensePayload"/> ; la signature est ECDSA P-256 / SHA-256 (format IEEE P1363)
/// calculée sur les octets exacts de la charge. Seule la clé publique est livrée dans l'application.
/// </summary>
public static class LicenseCodec
{
    public const string Header = "PRESSING-ECLAT-LICENCE-1";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>Signe une licence (outil éditeur et tests uniquement : demande la clé privée).</summary>
    public static string Sign(LicensePayload payload, string privateKeyPem)
    {
        ArgumentNullException.ThrowIfNull(payload);
        Validate(payload);
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
        using ECDsa key = ECDsa.Create();
        key.ImportFromPem(privateKeyPem);
        byte[] signature = key.SignData(body, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return Header + "\n" + Base64Url(body) + "." + Base64Url(signature) + "\n";
    }

    /// <summary>
    /// Lit et vérifie une licence collée ou chargée d'un fichier (espaces, retours à la ligne et en-tête tolérés).
    /// Lève <see cref="LicenseFormatException"/> avec un message lisible si elle est illisible ou falsifiée.
    /// </summary>
    public static LicensePayload Verify(string? text, string publicKeyPem)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new LicenseFormatException("Licence vide : collez la clé reçue ou choisissez le fichier .lic.");

        string compact = text.Replace(Header, string.Empty, StringComparison.OrdinalIgnoreCase);
        compact = new string(compact.Where(c => !char.IsWhiteSpace(c)).ToArray());
        string[] parts = compact.Split('.');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
            throw new LicenseFormatException("Licence illisible : le texte doit contenir la clé complète, sans coupure.");

        byte[] body;
        byte[] signature;
        try
        {
            body = FromBase64Url(parts[0]);
            signature = FromBase64Url(parts[1]);
        }
        catch (FormatException)
        {
            throw new LicenseFormatException("Licence illisible : caractères invalides (la clé a peut-être été tronquée).");
        }

        using (ECDsa key = ECDsa.Create())
        {
            key.ImportFromPem(publicKeyPem);
            if (!key.VerifyData(body, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                throw new LicenseFormatException("Licence refusée : signature invalide (licence modifiée ou non émise par l'éditeur).");
        }

        LicensePayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<LicensePayload>(body, Json);
        }
        catch (JsonException)
        {
            throw new LicenseFormatException("Licence illisible : contenu inattendu.");
        }

        if (payload is null) throw new LicenseFormatException("Licence illisible : contenu vide.");
        Validate(payload);
        return payload;
    }

    private static void Validate(LicensePayload payload)
    {
        if (string.IsNullOrWhiteSpace(payload.Id) || string.IsNullOrWhiteSpace(payload.Customer))
            throw new LicenseFormatException("Licence incomplète : numéro ou client manquant.");
        if (!LicenseEditions.IsKnown(payload.Edition))
            throw new LicenseFormatException("Licence d'une édition inconnue de cette version : mettez à jour l'application.");
        if (payload.Stations < 0)
            throw new LicenseFormatException("Licence incohérente : nombre de postes négatif.");
        if (payload.Modules is null || payload.Modules.Any(m => !LicenseFeatures.All.Contains(m)))
            throw new LicenseFormatException("Licence avec un module inconnu de cette version : mettez à jour l'application.");
        if (payload.ExpiresAt is { } expires && expires < payload.IssuedAt)
            throw new LicenseFormatException("Licence incohérente : échéance antérieure à l'émission.");
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string text)
    {
        string s = text.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        return Convert.FromBase64String(s);
    }
}

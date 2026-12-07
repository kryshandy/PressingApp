namespace Pressing.Core.Licensing;

/// <summary>Clé publique de l'éditeur (la clé privée correspondante ne quitte jamais le poste de l'éditeur).</summary>
public static class LicenseKeys
{
    public const string PublicKeyPem = """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEiigZPTfRIPnZHKt11kr7/1gYhmjn
        7LeKqo/0xOuxYOZz5wpD8YnhNkMtqRWmIz5COv+NpgBFIwVd3pDWM/PI1w==
        -----END PUBLIC KEY-----
        """;
}

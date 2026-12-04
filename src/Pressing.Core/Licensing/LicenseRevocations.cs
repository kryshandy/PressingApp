using System.Reflection;

namespace Pressing.Core.Licensing;

/// <summary>
/// Licences révoquées par l'éditeur (fraude, impayé, remboursement, clé divulguée), compilées dans l'application à
/// partir de revocations.txt. Une révocation prend effet chez le client à l'installation d'une mise à jour.
/// </summary>
public static class LicenseRevocations
{
    private static readonly Lazy<HashSet<string>> Ids = new(Load);

    public static bool IsRevoked(string? licenseId) =>
        licenseId is not null && Ids.Value.Contains(licenseId.Trim());

    public static IReadOnlyCollection<string> All => Ids.Value;

    private static HashSet<string> Load()
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Pressing.Core.Licensing.revocations.txt");
        if (stream is null) return ids;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            string id = line.Trim();
            if (id.Length > 0 && !id.StartsWith('#')) ids.Add(id);
        }

        return ids;
    }
}

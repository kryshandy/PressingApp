using System.Security.Cryptography;
using System.Text;

namespace Pressing.Core.Licensing;

/// <summary>
/// Code d'installation du serveur (XXXX-XXXX-XXXX-XXXX) : empreinte de l'identifiant Windows de la machine
/// (MachineGuid) et de son nom. Il ne révèle rien de la machine ; la licence y est liée pour empêcher sa copie.
/// </summary>
public static class InstallationCode
{
    /// <summary>Alphabet sans caractères ambigus (ni 0/O, ni 1/I) : le code se dicte au téléphone.</summary>
    private const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    private static readonly Lazy<string> Current = new(() =>
        FromSeed($"pressing-eclat|{ReadMachineId()}|{Environment.MachineName.ToUpperInvariant()}"));

    /// <summary>Code de la machine courante (calculé une fois).</summary>
    public static string Compute() => Current.Value;

    /// <summary>Code dérivé d'une graine : 80 bits de SHA-256, 16 caractères groupés par 4.</summary>
    public static string FromSeed(string seed)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        var chars = new StringBuilder(19);
        int buffer = 0, bits = 0, written = 0, index = 0;
        while (written < 16)
        {
            if (bits < 5)
            {
                buffer = (buffer << 8) | hash[index++];
                bits += 8;
            }

            bits -= 5;
            if (written > 0 && written % 4 == 0) chars.Append('-');
            chars.Append(Alphabet[(buffer >> bits) & 31]);
            written++;
        }

        return chars.ToString();
    }

    /// <summary>« 7kq2 m9xd-4tpa r3vw » → « 7KQ2-M9XD-4TPA-R3VW » ; null si le code n'a pas 16 caractères valides.</summary>
    public static string? Normalize(string? code)
    {
        string raw = new((code ?? string.Empty).ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (raw.Length != 16 || raw.Any(c => !Alphabet.Contains(c))) return null;
        return string.Join('-', raw.Chunk(4).Select(c => new string(c)));
    }

    public static bool Matches(string? licensed, string actual) =>
        string.Equals(Normalize(licensed), Normalize(actual), StringComparison.Ordinal);

    private static string ReadMachineId()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                if (key?.GetValue("MachineGuid") is string guid && guid.Length > 0) return guid;
            }
            else if (File.Exists("/etc/machine-id"))
            {
                return File.ReadAllText("/etc/machine-id").Trim();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Repli : le nom de la machine seul.
        }

        return "sans-identifiant";
    }
}

using System.Globalization;

namespace Pressing.Core.Branding;

/// <summary>
/// Palette d'une enseigne calculée à partir de sa couleur principale : variantes survol / pressé, couleur de texte
/// posée dessus (noir ou blanc selon le contraste WCAG) et teinte foncée lisible sur fond clair (site web).
/// Pur calcul (aucune dépendance graphique) : partagé par le Desktop, le site et les reçus.
/// </summary>
public sealed record BrandPalette(string Primary, string Hover, string Pressed, string OnPrimary, string PrimaryText, string Secondary)
{
    public const string DefaultPrimary = "#C8A15A";
    public const string DefaultSecondary = "#0E1A2B";

    public static BrandPalette From(string? primary, string? secondary)
    {
        (int r, int g, int b) = ParseOrDefault(primary, DefaultPrimary);
        string main = ToHex(r, g, b);
        string hover = ToHex(Mix(r, 255, 0.18), Mix(g, 255, 0.18), Mix(b, 255, 0.18));
        string pressed = ToHex(Mix(r, 0, 0.12), Mix(g, 0, 0.12), Mix(b, 0, 0.12));
        // Texte sur la couleur : celui des deux (presque noir / blanc) qui contraste le plus.
        double lum = Luminance(r, g, b);
        string on = Contrast(lum, Luminance(27, 20, 7)) >= Contrast(lum, 1.0) ? "#1B1407" : "#FFFFFF";
        // Teinte lisible sur fond ivoire (contraste ≥ 4,5:1) : on assombrit jusqu'à l'atteindre.
        double ivory = Luminance(247, 243, 236);
        double k = 0;
        (int tr, int tg, int tb) = (r, g, b);
        while (Contrast(Luminance(tr, tg, tb), ivory) < 4.5 && k < 0.95)
        {
            k += 0.05;
            (tr, tg, tb) = (Mix(r, 0, k), Mix(g, 0, k), Mix(b, 0, k));
        }

        (int sr, int sg, int sb) = ParseOrDefault(secondary, DefaultSecondary);
        return new BrandPalette(main, hover, pressed, on, ToHex(tr, tg, tb), ToHex(sr, sg, sb));
    }

    /// <summary>« #A1B2C3 » (ou « A1B2C3 », « #abc ») → valeur normalisée « #A1B2C3 » ; null si invalide.</summary>
    public static string? Normalize(string? value)
    {
        string v = (value ?? string.Empty).Trim().TrimStart('#');
        if (v.Length == 3) v = string.Concat(v.Select(c => new string(c, 2)));
        return v.Length == 6 && int.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)
            ? "#" + v.ToUpperInvariant()
            : null;
    }

    public static (int R, int G, int B) Rgb(string hex)
    {
        string v = Normalize(hex) ?? DefaultPrimary;
        return (Convert.ToInt32(v[1..3], 16), Convert.ToInt32(v[3..5], 16), Convert.ToInt32(v[5..7], 16));
    }

    private static (int, int, int) ParseOrDefault(string? value, string fallback) => Rgb(Normalize(value) ?? fallback);

    private static int Mix(int from, int to, double amount) => (int)Math.Round(from + (to - from) * amount);

    private static string ToHex(int r, int g, int b) => $"#{r:X2}{g:X2}{b:X2}";

    private static double Luminance(int r, int g, int b)
    {
        static double Channel(int c)
        {
            double s = c / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(r) + 0.7152 * Channel(g) + 0.0722 * Channel(b);
    }

    private static double Contrast(double a, double b) => (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
}

/// <summary>Logo de l'enseigne : PNG ou JPEG, 1 Mo au plus, stocké dans le dossier des données du serveur.</summary>
public sealed class BrandingStore
{
    public const int MaxLogoBytes = 1024 * 1024;
    private readonly string _directory;

    public BrandingStore(string directory) => _directory = directory;

    public (byte[] Bytes, string ContentType, string Version)? GetLogo()
    {
        foreach ((string file, string type) in new[] { ("logo.png", "image/png"), ("logo.jpg", "image/jpeg") })
        {
            string path = Path.Combine(_directory, file);
            if (File.Exists(path))
            {
                return (File.ReadAllBytes(path), type, File.GetLastWriteTimeUtc(path).Ticks.ToString("x", CultureInfo.InvariantCulture));
            }
        }

        return null;
    }

    public string? LogoVersion => GetLogo()?.Version;

    /// <summary>Enregistre le logo après contrôle de sa signature (PNG ou JPEG) ; remplace l'ancien.</summary>
    public string SaveLogo(byte[] bytes)
    {
        if (bytes.Length == 0) throw new ArgumentException("Le fichier du logo est vide.");
        if (bytes.Length > MaxLogoBytes) throw new ArgumentException("Le logo dépasse 1 Mo : réduisez l'image (512 × 512 pixels suffisent).");
        bool png = bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
        bool jpeg = bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
        if (!png && !jpeg) throw new ArgumentException("Le logo doit être une image PNG ou JPEG.");

        Directory.CreateDirectory(_directory);
        DeleteLogo();
        string path = Path.Combine(_directory, png ? "logo.png" : "logo.jpg");
        File.WriteAllBytes(path, bytes);
        return GetLogo()!.Value.Version;
    }

    public bool DeleteLogo()
    {
        bool deleted = false;
        foreach (string file in new[] { "logo.png", "logo.jpg" })
        {
            string path = Path.Combine(_directory, file);
            if (File.Exists(path))
            {
                File.Delete(path);
                deleted = true;
            }
        }

        return deleted;
    }
}

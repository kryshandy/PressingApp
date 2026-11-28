using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pressing.Core.Hosting;

/// <summary>Rôle d'un poste Desktop : il héberge lui-même l'API et le site, ou il se connecte à un serveur.</summary>
public enum StationMode
{
    Server,
    Client
}

/// <summary>Configuration du poste (fichier poste.json) : mode, hôte du serveur et port de l'API.</summary>
public sealed record StationConfig(StationMode Mode, string Host, int Port)
{
    public const int DefaultPort = 5180;

    public static StationConfig ServerStation(int port = DefaultPort) => new(StationMode.Server, "127.0.0.1", port);
}

/// <summary>Validation de la saisie « adresse du serveur » : IP v4, nom d'hôte et port.</summary>
public static partial class StationInput
{
    [GeneratedRegex(@"^\d{1,3}(\.\d{1,3}){3}$")]
    private static partial Regex Ipv4Shape();

    [GeneratedRegex(@"^\d+(\.\d+)*$")]
    private static partial Regex NumericOnly();

    [GeneratedRegex(@"^[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?$")]
    private static partial Regex HostLabel();

    public static bool IsValidIpv4(string value)
    {
        if (!Ipv4Shape().IsMatch(value))
        {
            return false;
        }

        return value.Split('.').All(part => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n is >= 0 and <= 255);
    }

    /// <summary>Nom d'hôte (labels de 1 à 63 caractères alphanumériques ou « - », 253 au plus) ou adresse IP v4.</summary>
    public static bool IsValidHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host) || host != host.Trim() || host.Length > 253)
        {
            return false;
        }

        if (NumericOnly().IsMatch(host))
        {
            return IsValidIpv4(host); // « 999.1.1.1 » n'est ni une IP ni un nom
        }

        return host.TrimEnd('.').Split('.').All(label => HostLabel().IsMatch(label));
    }

    public static bool TryParsePort(string? text, out int port)
    {
        port = 0;
        return int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is >= 1 and <= 65535;
    }

    /// <summary>Renvoie un message d'erreur en français, ou null si la saisie est valide.</summary>
    public static string? Validate(string? host, string? portText)
    {
        string h = host?.Trim() ?? string.Empty;
        if (h.Length == 0)
        {
            return "Saisissez l'adresse IP ou le nom de l'ordinateur serveur.";
        }

        if (h.Contains("://", StringComparison.Ordinal) || h.Contains('/') || h.Contains(':') || h.Contains(' '))
        {
            return "Saisissez seulement l'adresse (ex. 192.168.1.20 ou CAISSE-PC), sans « http:// », sans port ni espace.";
        }

        if (!IsValidHost(h))
        {
            return NumericOnly().IsMatch(h)
                ? "Adresse IP invalide : chaque nombre doit être compris entre 0 et 255."
                : "Nom d'ordinateur invalide : lettres, chiffres et tirets seulement.";
        }

        if (!TryParsePort(portText, out _))
        {
            return "Port invalide : saisissez un nombre entre 1 et 65535 (5180 par défaut).";
        }

        return null;
    }
}

/// <summary>Lecture et écriture de poste.json (%LOCALAPPDATA%\PressingEclat).</summary>
public static class StationConfigStore
{
    private sealed record Dto(string? Mode, string? Host, int Port);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PressingEclat", "poste.json");

    /// <summary>Configuration enregistrée, ou null si le fichier est absent ou illisible (premier lancement).</summary>
    public static StationConfig? Load(string? path = null)
    {
        try
        {
            path ??= DefaultPath;
            if (!File.Exists(path))
            {
                return null;
            }

            Dto? dto = JsonSerializer.Deserialize<Dto>(File.ReadAllText(path), JsonOptions);
            if (dto is null)
            {
                return null;
            }

            if (string.Equals(dto.Mode, "serveur", StringComparison.OrdinalIgnoreCase))
            {
                return StationConfig.ServerStation(dto.Port is >= 1 and <= 65535 ? dto.Port : StationConfig.DefaultPort);
            }

            if (string.Equals(dto.Mode, "client", StringComparison.OrdinalIgnoreCase)
                && StationInput.Validate(dto.Host, dto.Port.ToString(CultureInfo.InvariantCulture)) is null)
            {
                return new StationConfig(StationMode.Client, dto.Host!.Trim(), dto.Port);
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    public static void Save(StationConfig config, string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Dto dto = new(config.Mode == StationMode.Server ? "serveur" : "client", config.Host, config.Port);
        File.WriteAllText(path, JsonSerializer.Serialize(dto, JsonOptions));
    }
}

/// <summary>Ports du mode serveur (variables de test PRESSING_SERVER_API_PORT / PRESSING_SERVER_WEB_PORT).</summary>
public static class ServerPorts
{
    public static int Api => FromEnv("PRESSING_SERVER_API_PORT", 5180);

    public static int Web => FromEnv("PRESSING_SERVER_WEB_PORT", 5181);

    private static int FromEnv(string name, int fallback) =>
        StationInput.TryParsePort(Environment.GetEnvironmentVariable(name), out int port) ? port : fallback;
}

/// <summary>Adresse de l'API utilisée par le Desktop. Ordre : PRESSING_PUBLIC_API_URL (.env), puis poste.json, puis défaut.</summary>
public static class ApiAddress
{
    public const string Default = "http://localhost:5180";

    public static string Resolve(string? envUrl, StationConfig? config, int serverApiPort = StationConfig.DefaultPort)
    {
        if (!string.IsNullOrWhiteSpace(envUrl))
        {
            return envUrl.Trim().TrimEnd('/');
        }

        return config switch
        {
            { Mode: StationMode.Server } => $"http://127.0.0.1:{serverApiPort}",
            { Mode: StationMode.Client } => $"http://{config.Host}:{config.Port}",
            _ => Default
        };
    }
}

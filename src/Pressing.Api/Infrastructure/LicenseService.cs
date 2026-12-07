using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Entities;
using Pressing.Core.Licensing;
using Pressing.Core.Options;

namespace Pressing.Api.Infrastructure;

/// <summary>Où trouver la licence et la clé publique (surchargeables par les tests, jamais par une variable « désactiver »).</summary>
public sealed class LicenseOptions
{
    /// <summary>Fichier de licence (PRESSING_LICENSE_FILE, sinon « licence.lic » à côté de la base).</summary>
    public string LicenseFilePath { get; set; } = string.Empty;

    /// <summary>Licence déposée par le setup (clé d'activation saisie à l'installation) : {dossier d'installation}\licence.lic.</summary>
    public string? InstalledLicenseFilePath { get; set; }

    /// <summary>Licence importée depuis l'application si elle existe, sinon celle du setup.</summary>
    public string EffectiveLicenseFilePath =>
        File.Exists(LicenseFilePath) || InstalledLicenseFilePath is null || !File.Exists(InstalledLicenseFilePath)
            ? LicenseFilePath
            : InstalledLicenseFilePath;

    /// <summary>Dossier du témoin de début d'essai, conservé hors de la base (PRESSING_LICENSE_MARKER_DIR, sinon %ProgramData%\PressingEclat).</summary>
    public string MarkerDirectory { get; set; } = string.Empty;

    public string PublicKeyPem { get; set; } = LicenseKeys.PublicKeyPem;

    public string InstallationCode { get; set; } = Pressing.Core.Licensing.InstallationCode.Compute();
}

/// <summary>
/// État de licence du serveur : lecture et vérification du fichier, date de début d'essai (base + témoin hors base),
/// quota de postes. L'état est mis en cache une minute et recalculé après chaque import ou changement de poste.
/// </summary>
public sealed class LicenseService
{
    internal const string TrialStartKey = "License.TrialStartedAt";
    internal const string StationsKey = "License.Stations";
    private const int StationActivityDays = 30;
    private const int MaxRememberedStations = 200;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly LicenseOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<LicenseService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private LicenseStatusDto? _cached;
    private DateTimeOffset _cachedAt;

    public LicenseService(IServiceScopeFactory scopes, LicenseOptions options, TimeProvider time, ILogger<LicenseService> logger)
    {
        _scopes = scopes;
        _options = options;
        _time = time;
        _logger = logger;
    }

    public string InstallationCodeValue => _options.InstallationCode;

    public async Task<LicenseStatusDto> GetStatusAsync(CancellationToken ct = default)
    {
        DateTimeOffset now = _time.GetUtcNow();
        if (_cached is { } cached && now - _cachedAt < CacheDuration) return cached;

        await _gate.WaitAsync(ct);
        try
        {
            if (_cached is { } again && now - _cachedAt < CacheDuration) return again;
            _cached = await ComputeAsync(now, ct);
            _cachedAt = now;
            return _cached;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Invalidate() => _cached = null;

    /// <summary>Lève <see cref="LicenseRequiredException"/> (HTTP 402) si le module n'est pas couvert.</summary>
    public async Task RequireFeatureAsync(string feature, CancellationToken ct = default)
    {
        LicenseStatusDto status = await GetStatusAsync(ct);
        if (status.Has(feature)) return;
        throw new LicenseRequiredException(status.State == LicenseStates.Restricted
            ? $"{LicenseFeatures.Label(feature)} indisponible : {status.Message}"
            : $"{LicenseFeatures.Label(feature)} : fonction incluse à partir de l'édition {LicenseEditions.MinimumFor(feature)}. " +
              "Contactez votre revendeur pour faire évoluer votre licence.");
    }

    /// <summary>Lève <see cref="LicenseRequiredException"/> en mode restreint (nouveaux dépôts, nouveaux clients).</summary>
    public async Task RequireOperationalAsync(CancellationToken ct = default)
    {
        LicenseStatusDto status = await GetStatusAsync(ct);
        if (!status.CanCreate) throw new LicenseRequiredException(status.Message);
    }

    /// <summary>Vérifie puis enregistre une licence. Une licence d'une autre installation est refusée sans rien écraser.</summary>
    public async Task<LicenseStatusDto> ImportAsync(string text, CancellationToken ct = default)
    {
        LicensePayload license = LicenseCodec.Verify(text, _options.PublicKeyPem);
        if (license.Installation is not null && !InstallationCode.Matches(license.Installation, _options.InstallationCode))
        {
            throw new LicenseFormatException(
                $"Cette licence a été émise pour une autre installation ({license.Installation}). " +
                $"Code de ce serveur : {_options.InstallationCode}. Transmettez ce code à votre revendeur.");
        }

        string path = _options.LicenseFilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        await File.WriteAllTextAsync(temp, text.Trim() + Environment.NewLine, ct);
        File.Move(temp, path, overwrite: true);
        Invalidate();
        _logger.LogInformation("Licence {Id} ({Edition}) importée pour {Customer}.", license.Id, license.Edition, license.Customer);
        return await GetStatusAsync(ct);
    }

    /// <summary>
    /// Enregistre l'activité d'un poste à la connexion. Un poste déjà connu passe toujours ; un nouveau poste est refusé
    /// si le quota de postes actifs (30 derniers jours) est atteint.
    /// </summary>
    public async Task RegisterStationAsync(string? stationId, string? stationName, CancellationToken ct = default)
    {
        string? id = NormalizeStationId(stationId);
        if (id is null) return;

        LicenseStatusDto status = await GetStatusAsync(ct);
        await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();
        List<LicenseStationDto> stations = await ReadStationsAsync(db, ct);
        DateTime now = _time.GetUtcNow().UtcDateTime;
        string name = string.IsNullOrWhiteSpace(stationName) ? "Poste" : stationName.Trim()[..Math.Min(stationName.Trim().Length, 60)];

        int index = stations.FindIndex(s => s.Id == id);
        if (index < 0)
        {
            int active = stations.Count(s => (now - s.LastSeen).TotalDays <= StationActivityDays);
            if (status.MaxStations > 0 && active >= status.MaxStations)
            {
                throw new LicenseRequiredException(
                    $"Nombre de postes atteint ({active}/{status.MaxStations}, édition {status.EditionLabel}). " +
                    "Un administrateur peut libérer un poste inutilisé (Paramètres → Licence) ou faire évoluer la licence.");
            }

            stations.Add(new LicenseStationDto(id, name, now));
        }
        else if ((now - stations[index].LastSeen).TotalMinutes < 10 && stations[index].Name == name)
        {
            return; // activité récente : inutile d'écrire
        }
        else
        {
            stations[index] = new LicenseStationDto(id, name, now);
        }

        await WriteStationsAsync(db, stations, ct);
        Invalidate();
    }

    public async Task<IReadOnlyList<LicenseStationDto>> GetStationsAsync(CancellationToken ct = default)
    {
        await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();
        return (await ReadStationsAsync(db, ct)).OrderByDescending(s => s.LastSeen).ToList();
    }

    public async Task<bool> ReleaseStationAsync(string stationId, CancellationToken ct = default)
    {
        await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();
        List<LicenseStationDto> stations = await ReadStationsAsync(db, ct);
        int removed = stations.RemoveAll(s => s.Id == stationId);
        if (removed == 0) return false;
        await WriteStationsAsync(db, stations, ct);
        Invalidate();
        return true;
    }

    private async Task<LicenseStatusDto> ComputeAsync(DateTimeOffset now, CancellationToken ct)
    {
        await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PressingDbContext>();

        DateOnly trialStart = await EnsureTrialStartAsync(db, now, ct);
        List<LicenseStationDto> stations = await ReadStationsAsync(db, ct);
        int used = stations.Count(s => (now.UtcDateTime - s.LastSeen).TotalDays <= StationActivityDays);

        LicensePayload? license = null;
        string? problem = null;
        string licensePath = _options.EffectiveLicenseFilePath;
        if (File.Exists(licensePath))
        {
            try
            {
                license = LicenseCodec.Verify(await File.ReadAllTextAsync(licensePath, ct), _options.PublicKeyPem);
            }
            catch (LicenseFormatException ex)
            {
                problem = ex.Message;
                _logger.LogWarning("Licence ignorée : {Reason}", ex.Message);
            }
        }

        return LicenseEvaluator.Evaluate(license, problem, trialStart, DateOnly.FromDateTime(now.UtcDateTime),
            _options.InstallationCode, used);
    }

    /// <summary>Début d'essai = la plus ancienne des deux traces (base et témoin hors base) ; créées au premier passage.</summary>
    private async Task<DateOnly> EnsureTrialStartAsync(PressingDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        DateOnly today = DateOnly.FromDateTime(now.UtcDateTime);
        AppSetting? setting = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == TrialStartKey, ct);
        DateOnly? fromDb = ParseDate(setting?.Value);
        string marker = Path.Combine(_options.MarkerDirectory, ".essai");
        DateOnly? fromMarker = null;
        try
        {
            if (File.Exists(marker)) fromMarker = ParseDate(await File.ReadAllTextAsync(marker, ct));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Témoin illisible : la base suffit.
        }

        DateOnly start = new[] { fromDb, fromMarker, today }.Where(d => d.HasValue).Min()!.Value;
        string value = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (fromDb != start)
        {
            if (setting is null) db.AppSettings.Add(new AppSetting { Key = TrialStartKey, Value = value, UpdatedAt = DateTime.Now });
            else setting.Value = value;
            await db.SaveChangesAsync(ct);
        }

        if (fromMarker != start)
        {
            try
            {
                Directory.CreateDirectory(_options.MarkerDirectory);
                await File.WriteAllTextAsync(marker, value, ct);
                File.SetAttributes(marker, File.GetAttributes(marker) | FileAttributes.Hidden);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogDebug("Témoin d'essai non écrit : {Reason}", ex.Message);
            }
        }

        return start;
    }

    private static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly d) ? d : null;

    private static async Task<List<LicenseStationDto>> ReadStationsAsync(PressingDbContext db, CancellationToken ct)
    {
        string? json = await db.AppSettings.AsNoTracking().Where(s => s.Key == StationsKey).Select(s => s.Value).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<LicenseStationDto>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static async Task WriteStationsAsync(PressingDbContext db, List<LicenseStationDto> stations, CancellationToken ct)
    {
        // Les plus anciens sont oubliés au-delà de la limite (la valeur d'un paramètre est bornée).
        string json = JsonSerializer.Serialize(stations.OrderByDescending(s => s.LastSeen).Take(MaxRememberedStations).ToList());
        while (json.Length > 3900 && stations.Count > 1)
        {
            stations = stations.OrderByDescending(s => s.LastSeen).Take(stations.Count - 1).ToList();
            json = JsonSerializer.Serialize(stations);
        }

        AppSetting? setting = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == StationsKey, ct);
        if (setting is null) db.AppSettings.Add(new AppSetting { Key = StationsKey, Value = json, UpdatedAt = DateTime.Now });
        else
        {
            setting.Value = json;
            setting.UpdatedAt = DateTime.Now;
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Identifiant de poste : 8 à 64 caractères [A-Za-z0-9-] (un GUID généré par le Desktop).</summary>
    internal static string? NormalizeStationId(string? raw)
    {
        string id = (raw ?? string.Empty).Trim();
        return id.Length is >= 8 and <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ? id.ToLowerInvariant() : null;
    }
}

public static class LicenseServiceCollectionExtensions
{
    public static IServiceCollection AddLicensing(this IServiceCollection services, PressingDatabaseOptions database)
    {
        string dataDirectory = Path.GetDirectoryName(Path.GetFullPath(database.Path)) ?? AppContext.BaseDirectory;
        bool explicitFile = Environment.GetEnvironmentVariable("PRESSING_LICENSE_FILE") is { Length: > 0 };
        DirectoryInfo apiDirectory = new(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        string? installed = !explicitFile && apiDirectory.Name.Equals("api", StringComparison.OrdinalIgnoreCase) && apiDirectory.Parent is not null
            ? Path.Combine(apiDirectory.Parent.FullName, "licence.lic")
            : null;
        services.AddSingleton(new LicenseOptions
        {
            LicenseFilePath = Environment.GetEnvironmentVariable("PRESSING_LICENSE_FILE") is { Length: > 0 } file
                ? Path.GetFullPath(file)
                : Path.Combine(dataDirectory, "licence.lic"),
            InstalledLicenseFilePath = installed,
            MarkerDirectory = Environment.GetEnvironmentVariable("PRESSING_LICENSE_MARKER_DIR") is { Length: > 0 } marker
                ? marker
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PressingEclat")
        });
        services.AddSingleton<LicenseService>();
        return services;
    }

    /// <summary>Filtre d'endpoint : module requis par la licence (HTTP 402 sinon).</summary>
    public static TBuilder RequireLicenseFeature<TBuilder>(this TBuilder builder, string feature) where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            await context.HttpContext.RequestServices.GetRequiredService<LicenseService>()
                .RequireFeatureAsync(feature, context.HttpContext.RequestAborted);
            return await next(context);
        });

    /// <summary>Filtre d'endpoint : refusé en mode restreint (HTTP 402).</summary>
    public static TBuilder RequireLicenseOperational<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            await context.HttpContext.RequestServices.GetRequiredService<LicenseService>()
                .RequireOperationalAsync(context.HttpContext.RequestAborted);
            return await next(context);
        });
}

/// <summary>En-têtes envoyés par le Desktop à la connexion (quota de postes).</summary>
public static class LicenseHeaders
{
    public const string Station = "X-Pressing-Station";
    public const string StationName = "X-Pressing-Station-Name";
}

/// <summary>WhatsApp soumis à la licence : sans le module, l'envoi échoue proprement (le rappel reste visible, non envoyé).</summary>
public sealed class LicensedWhatsAppTransport(Pressing.Core.Messaging.IWhatsAppTransport inner, LicenseService license)
    : Pressing.Core.Messaging.IWhatsAppTransport
{
    public string Provider => inner.Provider;

    public async Task<Pressing.Core.Messaging.WhatsAppSendResult> SendAsync(
        Pressing.Core.Messaging.WhatsAppMessage message, CancellationToken ct = default)
    {
        LicenseStatusDto status = await license.GetStatusAsync(ct);
        if (!status.Has(LicenseFeatures.WhatsApp))
        {
            return new(false, false, null,
                $"WhatsApp non inclus dans la licence ({status.EditionLabel}) : fonction disponible à partir de l'édition Pro.");
        }

        return await inner.SendAsync(message, ct);
    }
}

public static class LicensedWhatsAppRegistration
{
    /// <summary>Enveloppe le transport WhatsApp enregistré (Meta, GREEN-API ou simulé) dans le contrôle de licence.</summary>
    public static IServiceCollection DecorateWhatsAppWithLicense(this IServiceCollection services)
    {
        ServiceDescriptor? descriptor = services.LastOrDefault(d => d.ServiceType == typeof(Pressing.Core.Messaging.IWhatsAppTransport));
        if (descriptor is null) return services;
        services.Remove(descriptor);
        services.Add(new ServiceDescriptor(typeof(Pressing.Core.Messaging.IWhatsAppTransport), sp =>
            new LicensedWhatsAppTransport(
                (Pressing.Core.Messaging.IWhatsAppTransport)(descriptor.ImplementationInstance
                    ?? descriptor.ImplementationFactory?.Invoke(sp)
                    ?? ActivatorUtilities.CreateInstance(sp, descriptor.ImplementationType!)),
                sp.GetRequiredService<LicenseService>()),
            descriptor.Lifetime));
        return services;
    }
}

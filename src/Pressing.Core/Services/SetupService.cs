using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

/// <summary>
/// Assistant de première installation : dit s'il faut le proposer, enregistre les réglages saisis (mêmes règles que
/// l'écran Paramètres), ajuste au besoin tous les tarifs d'un pourcentage, puis marque la mise en service terminée.
/// </summary>
public sealed class SetupService
{
    /// <summary>Mot de passe initial du compte administrateur (à changer à la mise en service).</summary>
    public const string InitialAdminPassword = "Admin@2026!";

    public const decimal MinAdjustment = -50m;
    public const decimal MaxAdjustment = 200m;

    private readonly PressingDbContext _db;
    private readonly SettingsService _settings;
    private readonly AuditService _audit;

    public SetupService(PressingDbContext db, SettingsService settings, AuditService audit)
    {
        _db = db;
        _settings = settings;
        _audit = audit;
    }

    public async Task<SetupStatusDto> StatusAsync(CancellationToken ct = default)
    {
        bool completed = await _settings.GetBoolAsync(SettingsKeys.SetupCompleted, false, ct);
        // Une base qui a déjà enregistré des dépôts réels (hors démonstration) est en service : on ne réimpose rien.
        bool activity = await _db.AuditLogs.AnyAsync(a => a.Action == "create" && a.EntityType == nameof(Order), ct);
        List<string> hashes = await _db.StaffUsers.AsNoTracking()
            .Where(s => s.Role == UserRole.Admin && s.IsActive)
            .Select(s => s.PasswordHash)
            .ToListAsync(ct);
        bool defaultPassword = hashes.Any(h => PasswordHasher.Verify(InitialAdminPassword, h));
        int categories = await _db.Categories.CountAsync(ct);
        return new SetupStatusDto(completed, activity, !completed && !activity, defaultPassword, categories);
    }

    public async Task<CompleteSetupResponse> CompleteAsync(CompleteSetupRequest request, CurrentUser user, CancellationToken ct = default)
    {
        if (request.PriceAdjustmentPercent < MinAdjustment || request.PriceAdjustmentPercent > MaxAdjustment)
            throw new ArgumentException($"Ajustement des tarifs : entre {MinAdjustment:0} % et +{MaxAdjustment:0} %.");

        // L'état de l'assistant lui-même n'est jamais écrit par le formulaire.
        Dictionary<string, string> values = (request.Settings ?? new Dictionary<string, string>())
            .Where(p => !p.Key.StartsWith("Setup.", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(p => p.Key, p => p.Value);
        if (values.TryGetValue(SettingsKeys.ShopName, out string? name) && string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Le nom commercial de la boutique est obligatoire.");

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        if (values.Count > 0) await _settings.UpdateAsync(new UpdateSettingsRequest(values), user, ct);
        int updated = request.PriceAdjustmentPercent == 0 ? 0 : await AdjustPricesAsync(request.PriceAdjustmentPercent, ct);
        await _settings.UpdateAsync(new UpdateSettingsRequest(new() { [SettingsKeys.SetupCompleted] = "true" }), user, ct);
        await transaction.CommitAsync(ct);

        await _audit.LogAsync(user, "setup-complete", "Settings", null,
            $"Mise en service terminée ({values.Count} réglage(s), tarifs {request.PriceAdjustmentPercent:+0.##;-0.##;0} %, {updated} prix recalculés)", ct: ct);
        return new CompleteSetupResponse(await StatusAsync(ct), updated);
    }

    /// <summary>« Plus tard » : l'assistant n'est plus proposé (il reste disponible dans les Paramètres).</summary>
    public async Task<SetupStatusDto> SkipAsync(CurrentUser user, CancellationToken ct = default)
    {
        await _settings.UpdateAsync(new UpdateSettingsRequest(new() { [SettingsKeys.SetupCompleted] = "true" }), user, ct);
        await _audit.LogAsync(user, "setup-skip", "Settings", null, "Assistant de première installation ignoré", ct: ct);
        return await StatusAsync(ct);
    }

    /// <summary>Prix arrondi à la dizaine la plus proche, jamais négatif.</summary>
    public static decimal Adjust(decimal price, decimal percent) =>
        Math.Max(0, Math.Round(price * (1 + percent / 100m) / 10m, 0, MidpointRounding.AwayFromZero) * 10m);

    private async Task<int> AdjustPricesAsync(decimal percent, CancellationToken ct)
    {
        List<CategoryPrice> prices = await _db.CategoryPrices.ToListAsync(ct);
        foreach (CategoryPrice price in prices)
        {
            price.Price = Adjust(price.Price, percent);
            price.ExpressSupplement = Adjust(price.ExpressSupplement, percent);
        }

        await _db.SaveChangesAsync(ct);
        return prices.Count;
    }
}

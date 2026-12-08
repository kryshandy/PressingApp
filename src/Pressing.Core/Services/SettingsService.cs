using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Pressing.Core.Data;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using Pressing.Core.Options;
using Pressing.Core.Security;

namespace Pressing.Core.Services;

public class SettingsService
{
    private readonly PressingDbContext _db;
    private readonly PressingDatabaseOptions _databaseOptions;
    private readonly EmailOptions _emailOptions;
    private readonly AuditService _audit;

    public SettingsService(
        PressingDbContext db,
        PressingDatabaseOptions databaseOptions,
        EmailOptions emailOptions,
        AuditService audit)
    {
        _db = db;
        _databaseOptions = databaseOptions;
        _emailOptions = emailOptions;
        _audit = audit;
    }

    public async Task<Dictionary<string, string>> GetAllAsync(CancellationToken ct = default)
    {
        var stored = await _db.AppSettings.AsNoTracking()
            .ToDictionaryAsync(s => s.Key, s => s.Value, ct);

        var result = new Dictionary<string, string>(SettingsKeys.Defaults);
        foreach ((string key, string value) in stored)
        {
            result[key] = value;
        }

        return result;
    }

    public async Task<string> GetAsync(string key, string fallback = "", CancellationToken ct = default)
    {
        AppSetting? setting = await _db.AppSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == key, ct);
        return setting?.Value ?? (SettingsKeys.Defaults.TryGetValue(key, out string? value) ? value : fallback);
    }

    public async Task<decimal> GetDecimalAsync(string key, decimal fallback, CancellationToken ct = default)
    {
        string value = await GetAsync(key, fallback.ToString(CultureInfo.InvariantCulture), ct);
        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal parsed)
            ? parsed
            : fallback;
    }

    public async Task<int> GetIntAsync(string key, int fallback, CancellationToken ct = default)
    {
        string value = await GetAsync(key, fallback.ToString(CultureInfo.InvariantCulture), ct);
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            ? parsed
            : fallback;
    }

    public async Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken ct = default)
    {
        string value = await GetAsync(key, fallback.ToString(), ct);
        return bool.TryParse(value, out bool parsed) ? parsed : fallback;
    }

    public async Task<ShopInfo> GetShopInfoAsync(CancellationToken ct = default)
    {
        Dictionary<string, string> values = await GetAllAsync(ct);
        return new ShopInfo(
            values[SettingsKeys.ShopName],
            values[SettingsKeys.ShopLegalName],
            values[SettingsKeys.ShopAddress],
            values[SettingsKeys.ShopCity],
            values[SettingsKeys.ShopPhone],
            values[SettingsKeys.ShopWhatsApp],
            values[SettingsKeys.ShopEmail],
            values[SettingsKeys.ShopSlogan],
            values[SettingsKeys.Currency],
            values[SettingsKeys.ReceiptFooter],
            values[SettingsKeys.OpeningHours]);
    }

    public async Task<SettingsDto> GetDtoAsync(CancellationToken ct = default)
    {
        Dictionary<string, string> values = await GetAllAsync(ct);
        return new SettingsDto(values, GetEmailConfigStatus(values));
    }

    public EmailConfigStatusDto GetEmailConfigStatus(Dictionary<string, string>? settings = null)
    {
        string provider = _emailOptions.EffectiveProvider;
        string from = string.IsNullOrWhiteSpace(_emailOptions.FromEmail)
            ? "non configuré"
            : _emailOptions.FromEmail;
        string? warning = provider == "simulated"
            ? "Aucun fournisseur e-mail n'est configuré. Les messages sont enregistrés en mode simulé."
            : null;

        return new EmailConfigStatusDto(
            _emailOptions.HasResend,
            _emailOptions.HasSmtp,
            provider,
            from,
            _emailOptions.FromName,
            warning);
    }

    public async Task<SettingsDto> UpdateAsync(
        UpdateSettingsRequest request,
        CurrentUser user,
        CancellationToken ct = default)
    {
        var existing = await _db.AppSettings.ToDictionaryAsync(s => s.Key, s => s, ct);
        var allowed = new HashSet<string>(SettingsKeys.Defaults.Keys, StringComparer.OrdinalIgnoreCase);
        bool requireBefore = await GetBoolAsync(SettingsKeys.RequireManagerTwoFactor, true, ct);

        foreach ((string key, string rawValue) in request.Values)
        {
            if (!allowed.Contains(key))
            {
                continue;
            }

            string value = (rawValue ?? string.Empty).Trim();
            ValidateSetting(key, value);
            if (key is SettingsKeys.BrandPrimaryColor or SettingsKeys.BrandSecondaryColor)
            {
                value = Branding.BrandPalette.Normalize(value)!;
            }

            if (existing.TryGetValue(key, out AppSetting? setting))
            {
                setting.Value = value;
                setting.UpdatedAt = DateTime.Now;
            }
            else
            {
                _db.AppSettings.Add(new AppSetting { Key = key, Value = value, UpdatedAt = DateTime.Now });
            }
        }

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(user, "update", "Settings", null, "Mise à jour des paramètres", ct: ct);
        bool requireAfter = await GetBoolAsync(SettingsKeys.RequireManagerTwoFactor, true, ct);
        if (requireAfter != requireBefore)
        {
            await _audit.LogAsync(user, requireAfter ? "2fa-require" : "2fa-unrequire", "Settings", SettingsKeys.RequireManagerTwoFactor,
                requireAfter
                    ? "Double authentification exigée des managers"
                    : "Double authentification des managers désactivée : connexion par mot de passe seul", ct: ct);
        }

        return await GetDtoAsync(ct);
    }

    public Task<BackupResultDto> CreateBackupAsync(CurrentUser user, CancellationToken ct = default) =>
        CreateBackupAsync(user, kind: null, at: null, ct);

    /// <summary>
    /// Sauvegarde vérifiée de la base PostgreSQL (format binaire pg_dump). <paramref name="kind"/> (ex. « auto »)
    /// s'insère dans le nom du fichier (<c>pressing-auto-AAAAMMJJ-HHmmss.dump</c>) pour distinguer les sauvegardes
    /// planifiées des manuelles ; <paramref name="at"/> fixe l'horodatage du nom (heure locale, défaut : maintenant).
    /// </summary>
    public async Task<BackupResultDto> CreateBackupAsync(
        CurrentUser user, string? kind, DateTime? at, CancellationToken ct = default)
    {
        Directory.CreateDirectory(_databaseOptions.BackupPath);
        DateTime stamp = at ?? DateTime.Now;
        string fileName = string.IsNullOrWhiteSpace(kind)
            ? $"pressing-{stamp:yyyyMMdd-HHmmss}.dump"
            : $"pressing-{kind}-{stamp:yyyyMMdd-HHmmss}.dump";
        string target = Path.Combine(_databaseOptions.BackupPath, fileName);

        string connectionString = _db.Database.GetConnectionString() ?? _databaseOptions.ConnectionString;
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Aucune connexion PostgreSQL configurée : sauvegarde impossible.");
        }

        var arguments = new List<string> { "--format=custom", "--compress=9", "--no-owner", "--no-privileges" };
        arguments.AddRange(PostgresTools.ConnectionArguments(connectionString));
        arguments.Add("--file=" + target);

        PostgresTools.ToolResult dump = await PostgresTools.RunAsync(
            "pg_dump", arguments, PostgresTools.Password(connectionString), ct);
        if (!dump.Succeeded)
        {
            TryDelete(target);
            throw new InvalidOperationException(
                "La sauvegarde PostgreSQL a échoué : " + FirstLine(dump.StandardError));
        }

        bool integrityOk = await CheckIntegrityAsync(target, connectionString, ct);
        if (!integrityOk)
        {
            TryDelete(target);
            throw new InvalidOperationException("La sauvegarde PostgreSQL n'a pas pu être relue (fichier corrompu).");
        }

        long size = new FileInfo(target).Length;
        await _audit.LogAsync(
            user, "backup", "Database", fileName, $"Sauvegarde vérifiée ({size} octets)", ct: ct);

        return new BackupResultDto(fileName, target, size, DateTime.Now, integrityOk);
    }

    public Task<IReadOnlyList<BackupResultDto>> GetBackupsAsync(CancellationToken ct = default)
    {
        if (!Directory.Exists(_databaseOptions.BackupPath))
        {
            return Task.FromResult<IReadOnlyList<BackupResultDto>>(Array.Empty<BackupResultDto>());
        }

        var files = new DirectoryInfo(_databaseOptions.BackupPath)
            .GetFiles("pressing-*.dump")
            .OrderByDescending(f => f.CreationTime)
            .Select(f => new BackupResultDto(f.Name, f.FullName, f.Length, f.CreationTime, true))
            .ToList();

        return Task.FromResult<IReadOnlyList<BackupResultDto>>(files);
    }

    /// <summary>Relit la table des matières du fichier avec pg_restore : preuve que l'archive est complète.</summary>
    private static async Task<bool> CheckIntegrityAsync(
        string path, string connectionString, CancellationToken ct)
    {
        try
        {
            PostgresTools.ToolResult result = await PostgresTools.RunAsync(
                "pg_restore", ["--list", path], PostgresTools.Password(connectionString), ct);
            return result.Succeeded && result.StandardOutput.Contains(";", StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string FirstLine(string text)
    {
        string trimmed = (text ?? string.Empty).Trim();
        int newline = trimmed.IndexOfAny(['\r', '\n']);
        return newline < 0 ? trimmed : trimmed[..newline];
    }

    private static void ValidateSetting(string key, string value)
    {
        if (key is SettingsKeys.BrandPrimaryColor or SettingsKeys.BrandSecondaryColor && Branding.BrandPalette.Normalize(value) is null)
        {
            throw new InvalidOperationException("Couleur invalide : utilisez le format #RRGGBB (ex. #C8A15A).");
        }

        if (Messaging.MessageTemplates.IsTemplateKey(key) && Messaging.MessageTemplates.Validate(key, value) is { } templateError)
        {
            throw new InvalidOperationException(templateError);
        }

        if (key == SettingsKeys.TicketPrinterName
            && (value.Length > 120 || value.Any(char.IsControl)))
        {
            throw new InvalidOperationException("Le nom de l'imprimante de tickets est invalide (120 caractères au plus, sans caractère de contrôle).");
        }

        if (key == SettingsKeys.WorkshopDailyCapacity
            && (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int capacity) || capacity is < 1 or > 10_000))
        {
            throw new InvalidOperationException("La capacité journalière de l'atelier doit être un nombre entier d'articles entre 1 et 10 000.");
        }

        if (key == SettingsKeys.InvoiceVatRate && value.Length > 0   // vide = 0 (non assujetti)
            && (!decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal vat)
                || vat > 50 || decimal.Round(vat, 2) != vat))
        {
            throw new InvalidOperationException("Le taux de TVA doit être un pourcentage entre 0 et 50, avec deux décimales au plus (ex. 19.25).");
        }

        if (key == SettingsKeys.DailyReportHour
            && (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int hour) || hour > 23))
        {
            throw new InvalidOperationException("L'heure d'envoi du rapport du soir doit être comprise entre 0 et 23.");
        }

        if (key == SettingsKeys.DailyReportRecipients && value.Length > 0)
        {
            string[] emails = value.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (emails.Length > 5 || emails.Any(e => !System.Net.Mail.MailAddress.TryCreate(e, out _)))
                throw new InvalidOperationException("Destinataires du rapport du soir : 1 à 5 adresses e-mail valides, séparées par des virgules.");
        }

        if (key == SettingsKeys.UnclaimedDisposalDays
            && (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int disposal) || disposal is < 30 or > 730))
        {
            throw new InvalidOperationException("Le délai avant sortie d'un article non réclamé doit être compris entre 30 et 730 jours.");
        }

        if (key == SettingsKeys.UnclaimedNoticeDays
            && (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int notice) || notice is < 1 or > 90))
        {
            throw new InvalidOperationException("Le délai entre le dernier avis et la sortie doit être compris entre 1 et 90 jours.");
        }

        if (key == SettingsKeys.InvoicePrefix
            && (value.Length is < 1 or > 10 || !value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')))
        {
            throw new InvalidOperationException("Le préfixe des factures : 1 à 10 lettres, chiffres ou tirets (ex. F ou FACT).");
        }

        if (key is SettingsKeys.InvoiceTaxId or SettingsKeys.InvoiceTradeRegister
            && (value.Length > 60 || value.Any(char.IsControl)))
        {
            throw new InvalidOperationException("Identifiant fiscal et RCCM : 60 caractères au plus, sur une ligne.");
        }

        if (key == SettingsKeys.InvoiceLegalMentions && value.Length > 1000)
        {
            throw new InvalidOperationException("Les mentions légales des factures sont limitées à 1 000 caractères.");
        }

        if (key == SettingsKeys.DeliverySlotCapacity
            && (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int slotCapacity) || slotCapacity > 500))
        {
            throw new InvalidOperationException("La capacité d'un créneau de livraison doit être un nombre entier entre 0 (sans limite) et 500.");
        }

        if (key == SettingsKeys.DeliveryBookingDays
            && (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int bookingDays) || bookingDays is < 1 or > 90))
        {
            throw new InvalidOperationException("Le délai de réservation des collectes et livraisons doit être compris entre 1 et 90 jours.");
        }

        if (key is SettingsKeys.DefaultProcessingDays or SettingsKeys.ExpressProcessingDays
            or SettingsKeys.MaxDiscountPercent or SettingsKeys.LoyaltyPointsPerAmount)
        {
            if (!int.TryParse(value, out int number) || number < 0 || number > 100_000_000)
            {
                throw new InvalidOperationException($"La valeur de « {key} » doit être un nombre entier positif.");
            }
        }

        if (key is SettingsKeys.LoyaltyPointValue or SettingsKeys.DefaultProcessingDays)
        {
            if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal number) || number < 0)
            {
                throw new InvalidOperationException($"La valeur de « {key} » doit être un nombre positif.");
            }
        }

        if (key is SettingsKeys.AllowPickupWithBalance or SettingsKeys.LoyaltyEnabled
            or SettingsKeys.EmailNotifications or SettingsKeys.EmailOrderConfirmation
            or SettingsKeys.EmailOrderReady or SettingsKeys.EmailReceipt
            or SettingsKeys.ReceiptShowQr or SettingsKeys.ReceiptShowBarcode
            or SettingsKeys.TicketPrinterOpenDrawer or SettingsKeys.RequireManagerTwoFactor)
        {
            if (!bool.TryParse(value, out _))
            {
                throw new InvalidOperationException($"La valeur de « {key} » doit être true ou false.");
            }
        }
    }
}

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Pressing.Client;

namespace Pressing.Tests.Support;

/// <summary>
/// Hôte de test de l'API : base PostgreSQL jetable (seed démo activé), clé JWT locale, e-mails simulés.
/// Program.cs lit plusieurs valeurs via <c>Environment.GetEnvironmentVariable</c> avant la construction de l'hôte ;
/// les variables sont donc positionnées dans le constructeur (et restaurées à la libération).
/// Comme les variables d'environnement sont globales au processus, toutes les classes d'intégration
/// appartiennent à la collection <see cref="ApiCollection"/> et s'exécutent donc l'une après l'autre.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private static readonly string[] ManagedVariables =
    [
        "PRESSING_DB_CONNECTION", "PRESSING_DATA_DIR", "PRESSING_DB_HOST", "PRESSING_DB_PORT", "PRESSING_DB_NAME",
        "PRESSING_DB_USER", "PRESSING_DB_PASSWORD", "PRESSING_BACKUP_PATH", "PRESSING_JWT_KEY", "PRESSING_SEED_DEMO",
        "PRESSING_ADMIN_USERNAME", "PRESSING_ADMIN_PASSWORD",
        "EMAIL_PROVIDER", "EMAIL_BACKGROUND_ENABLED",
        "RESEND_API_KEY", "SMTP_HOST", "SMTP_USER", "SMTP_APP_PASSWORD",
        "REMINDERS_ENABLED", "WHATSAPP_PROVIDER", "SMS_PROVIDER", "DAILY_REPORT_SCHEDULER_ENABLED", "BACKUP_SCHEDULE_ENABLED",
        "PAYMENT_PROVIDER", "PAYMENT_SIMULATION_ENABLED", "CAMERPAY_API_TOKEN", "CAMERPAY_WEBHOOK_SECRET",
        "CAMERPAY_BASE_URL", "ONLINE_PAYMENT_RECONCILE_ENABLED", "PRESSING_PHOTOS_PATH",
        "PAYMENT_PROVIDERS", "SASPAY_ENVIRONMENT", "SASPAY_API_KEY", "SASPAY_WEBHOOK_SECRET", "SASPAY_COUNTRY",
        "SASPAY_CURRENCY", "SASPAY_PAYMENT_LINK_URL", "SASPAY_FALLBACK_EMAIL", "PRESSING_PUBLIC_WEBHOOK_URL",
        "PRESSING_LICENSE_FILE", "PRESSING_LICENSE_MARKER_DIR", "PRESSING_ENV_FILE"
    ];

    private readonly Dictionary<string, string?> _previous = new();
    private readonly Dictionary<string, string> _tokens = new();
    private readonly object _tokenLock = new();

    public ApiFactory()
    {
        Directory = Path.Combine(Path.GetTempPath(), "pressing-api-tests-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
        (DatabaseName, ConnectionString) = PostgresTestDatabase.Create("pressing_api");

        foreach (string name in ManagedVariables)
        {
            _previous[name] = Environment.GetEnvironmentVariable(name);
        }

        // Positionnées AVANT EnvFile.Load() (qui ne remplace jamais une variable déjà définie) :
        // le fichier .env du dépôt ne peut donc ni rediriger la base ni activer un vrai fournisseur d'e-mails.
        Environment.SetEnvironmentVariable("PRESSING_DB_CONNECTION", ConnectionString);
        Environment.SetEnvironmentVariable("PRESSING_DATA_DIR", Directory);
        // Licence : fichier et témoin d'essai propres au test (jamais ceux de la machine) ; base neuve = essai complet.
        Environment.SetEnvironmentVariable("PRESSING_LICENSE_FILE", Path.Combine(Directory, "licence.lic"));
        Environment.SetEnvironmentVariable("PRESSING_LICENSE_MARKER_DIR", Path.Combine(Directory, "licence-temoin"));
        // .env propre au test : l'écran Intégrations n'écrit jamais dans le vrai .env du dépôt.
        Environment.SetEnvironmentVariable("PRESSING_ENV_FILE", Path.Combine(Directory, ".env"));
        Environment.SetEnvironmentVariable("PRESSING_BACKUP_PATH", Path.Combine(Directory, "Backups"));
        Environment.SetEnvironmentVariable("PRESSING_JWT_KEY", "tests-only-jwt-key-0123456789-abcdefghijklmnopqrstuvwxyz");
        Environment.SetEnvironmentVariable("PRESSING_SEED_DEMO", "true");
        Environment.SetEnvironmentVariable("PRESSING_ADMIN_USERNAME", "admin");
        Environment.SetEnvironmentVariable("PRESSING_ADMIN_PASSWORD", AdminPassword);
        Environment.SetEnvironmentVariable("EMAIL_PROVIDER", "simulated");
        Environment.SetEnvironmentVariable("EMAIL_BACKGROUND_ENABLED", "false");
        Environment.SetEnvironmentVariable("RESEND_API_KEY", null);
        Environment.SetEnvironmentVariable("SMTP_HOST", null);
        Environment.SetEnvironmentVariable("SMTP_USER", null);
        Environment.SetEnvironmentVariable("SMTP_APP_PASSWORD", null);
        // Les rappels sont testés directement (ReminderServiceTests) : pas de tâche de fond pendant les tests d'API.
        Environment.SetEnvironmentVariable("REMINDERS_ENABLED", "false");
        Environment.SetEnvironmentVariable("WHATSAPP_PROVIDER", "simulated");
        Environment.SetEnvironmentVariable("SMS_PROVIDER", "none");   // jamais la passerelle SMS réelle du .env
        Environment.SetEnvironmentVariable("DAILY_REPORT_SCHEDULER_ENABLED", "false");   // envois testés explicitement
        // Les sauvegardes planifiées sont testées directement (ScheduledBackupTests) : pas de tâche de fond ici.
        Environment.SetEnvironmentVariable("BACKUP_SCHEDULE_ENABLED", "false");
        Environment.SetEnvironmentVariable("PRESSING_PHOTOS_PATH", PhotosPath);
        // Paiement en ligne : passerelle simulée, jamais le vrai CamerPay (un .env du dépôt ne peut rien y changer).
        Environment.SetEnvironmentVariable("PAYMENT_PROVIDER", "simulated");
        Environment.SetEnvironmentVariable("PAYMENT_SIMULATION_ENABLED", "true");
        Environment.SetEnvironmentVariable("CAMERPAY_API_TOKEN", "jeton-de-test-inutilise");
        Environment.SetEnvironmentVariable("CAMERPAY_WEBHOOK_SECRET", WebhookSecret);
        Environment.SetEnvironmentVariable("CAMERPAY_BASE_URL", "http://127.0.0.1:9/api");
        Environment.SetEnvironmentVariable("ONLINE_PAYMENT_RECONCILE_ENABLED", "false");
        // SasPay : aucun identifiant réel (un .env du dépôt ne peut rien y changer) ; secret de webhook de test seulement.
        Environment.SetEnvironmentVariable("PAYMENT_PROVIDERS", null);
        Environment.SetEnvironmentVariable("SASPAY_ENVIRONMENT", "sandbox");
        Environment.SetEnvironmentVariable("SASPAY_API_KEY", null);
        Environment.SetEnvironmentVariable("SASPAY_WEBHOOK_SECRET", SasPayWebhookSecret);
        Environment.SetEnvironmentVariable("SASPAY_COUNTRY", "CM");
        Environment.SetEnvironmentVariable("SASPAY_CURRENCY", "XAF");
        Environment.SetEnvironmentVariable("SASPAY_PAYMENT_LINK_URL", null);
        Environment.SetEnvironmentVariable("SASPAY_FALLBACK_EMAIL", null);
        Environment.SetEnvironmentVariable("PRESSING_PUBLIC_WEBHOOK_URL", null);
    }

    /// <summary>Secret de signature des webhooks SasPay utilisé par les tests (valeur d'exemple, jamais un vrai secret).</summary>
    public const string SasPayWebhookSecret = "whsec_documentation_example";

    /// <summary>Secret de l'exemple officiel de la documentation CamerPay (vecteur de test de la signature).</summary>
    public const string WebhookSecret = "test_secret_key_123";

    public const string AdminPassword = "Admin@2026!";
    public const string ManagerPassword = "Manager@2026!";
    public const string CashierPassword = "Caisse@2026!";
    public const string ClientPassword = "Client@2026!";

    public string Directory { get; }
    public string DatabaseName { get; }
    public string ConnectionString { get; }
    public string PhotosPath => Path.Combine(Directory, "Photos");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureLogging(logging => logging.ClearProviders());
    }

    /// <summary>Nouveau client typé (HttpClient en mémoire), sans jeton.</summary>
    public PressingApiClient NewApiClient() => new(CreateClient());

    /// <summary>Client typé authentifié en personnel (jeton mis en cache pour ne pas saturer la limitation de débit).</summary>
    public async Task<PressingApiClient> StaffAsync(string username, string password)
    {
        var api = NewApiClient();
        string? cached;
        lock (_tokenLock) _tokens.TryGetValue("staff:" + username, out cached);
        if (cached is not null)
        {
            api.Token = cached;
            return api;
        }

        var auth = await api.LoginStaffAsync(username, password);
        lock (_tokenLock) _tokens["staff:" + username] = auth!.Token;
        return api;
    }

    public Task<PressingApiClient> CashierAsync() => StaffAsync("caisse", CashierPassword);
    public Task<PressingApiClient> ManagerAsync() => StaffAsync("manager", ManagerPassword);
    public Task<PressingApiClient> AdminAsync() => StaffAsync("admin", AdminPassword);

    /// <summary>Client typé authentifié en tant que client du portail (identifiant = téléphone ou e-mail).</summary>
    public async Task<PressingApiClient> PortalClientAsync(string identifier, string password = ClientPassword)
    {
        var api = NewApiClient();
        string? cached;
        lock (_tokenLock) _tokens.TryGetValue("client:" + identifier, out cached);
        if (cached is not null)
        {
            api.Token = cached;
            return api;
        }

        var auth = await api.LoginClientAsync(identifier, password);
        lock (_tokenLock) _tokens["client:" + identifier] = auth!.Token;
        return api;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;

        try { PostgresTestDatabase.Drop(DatabaseName); }
        catch (Npgsql.NpgsqlException) { }
        try { System.IO.Directory.Delete(Directory, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        foreach ((string name, string? value) in _previous)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
    }
}

[CollectionDefinition("Api")]
public sealed class ApiCollection;

using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Pressing.Api.Endpoints;
using Pressing.Api.Infrastructure;
using Pressing.Core;
using Pressing.Core.Data;
using Pressing.Core.Email;
using Pressing.Core.Messaging;
using Pressing.Core.Options;
using Pressing.Core.Reports;
using Pressing.Core.Security;
using Pressing.Core.Services;

EnvFile.Load();

var builder = WebApplication.CreateBuilder(args);
// Exécution comme service Windows (scripts/install-service.ps1) ; sans effet en console.
builder.Host.UseWindowsService();

// PRESSING_API_URL (ex. http://0.0.0.0:5180) : adresse d'écoute. L'option --urls de la ligne de commande
// et les variables ASPNETCORE_URLS / DOTNET_URLS restent prioritaires.
string? configuredApiUrl = Environment.GetEnvironmentVariable("PRESSING_API_URL");
bool urlsFromCommandLine = args.Any(a => a.StartsWith("--urls", StringComparison.OrdinalIgnoreCase));
bool urlsFromEnvironment =
    !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")) ||
    !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOTNET_URLS"));
if (!string.IsNullOrWhiteSpace(configuredApiUrl) && !urlsFromCommandLine && !urlsFromEnvironment)
{
    builder.WebHost.UseUrls(configuredApiUrl.Trim());
}

PressingDatabaseOptions databaseOptions = PressingDatabase.ResolveOptions(builder.Environment.ContentRootPath);
Directory.CreateDirectory(databaseOptions.DataDirectory);
Directory.CreateDirectory(databaseOptions.BackupPath);

EmailOptions emailOptions = BuildEmailOptions(builder.Configuration);
TokenOptions tokenOptions = new()
{
    Key = JwtKeyProvider.GetOrCreate(databaseOptions.DataDirectory),
    Issuer = "pressing-eclat",
    Audience = "pressing-app",
    StaffHours = 12,
    ClientDays = 7
};

builder.Services.AddSingleton(databaseOptions);
builder.Services.AddSingleton(emailOptions);

builder.Services.AddSingleton(tokenOptions);
builder.Services.AddSingleton<TokenService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUser>(sp =>
{
    IHttpContextAccessor accessor = sp.GetRequiredService<IHttpContextAccessor>();
    return CurrentUserFactory.FromPrincipal(accessor.HttpContext?.User);
});

builder.Services.AddDbContext<PressingDbContext>(options =>
    options.UseNpgsql(databaseOptions.ConnectionString, npgsql =>
    {
        npgsql.MigrationsAssembly(typeof(PressingDbContext).Assembly.GetName().Name);
        npgsql.CommandTimeout(60);
    }));

builder.Services.AddScoped<DatabaseInitializer>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<ClientService>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<PromotionService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<ReceiptService>();
builder.Services.AddWorkshopServices();
builder.Services.AddPrintingServices();
builder.Services.AddScoped<EmailTemplateService>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<ComplaintService>();
builder.Services.AddScoped<StaffAuthService>();
builder.Services.AddScoped<CustomerAuthService>();
builder.Services.AddScoped<StaffService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<CashClosingService>();
builder.Services.AddScoped<ExpenseService>();
builder.Services.AddScoped<CorporateAccountService>();
builder.Services.AddScoped<PrepaidService>();
builder.Services.AddScoped<DeliveryService>();
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<ProductivityService>();
builder.Services.AddScoped<InvoiceService>();
builder.Services.AddScoped<SetupService>();
builder.Services.AddScoped<UnclaimedService>();
builder.Services.AddScoped<DailyReportService>();
// Rapport de fin de journée : la tâche ne fait rien tant qu'il n'est pas activé dans les Paramètres.
if (!string.Equals(Environment.GetEnvironmentVariable("DAILY_REPORT_SCHEDULER_ENABLED"), "false", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddHostedService<DailyReportBackgroundService>();
}
builder.Services.AddScoped<ClientImportService>();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddReminders(builder.Configuration);
builder.Services.AddAssistant();
builder.Services.AddStaffSecurity(databaseOptions.DataDirectory);
builder.Services.AddOnlinePayments(builder.Environment);
builder.Services.AddItemPhotos(databaseOptions.DataDirectory);
// Licence : essai 30 jours, éditions, quota de postes (docs/produit/PRODUIT-ET-LICENCE.md).
builder.Services.AddLicensing(databaseOptions);
// Identité visuelle (logo de l'enseigne) : dans le dossier de données, conservée avec les sauvegardes.
builder.Services.AddSingleton(new Pressing.Core.Branding.BrandingStore(Path.Combine(databaseOptions.DataDirectory, "Branding")));
builder.Services.DecorateWhatsAppWithLicense();

if (emailOptions.EffectiveProvider == "resend")
{
    builder.Services.AddHttpClient<IEmailTransport, ResendEmailTransport>();
}
else if (emailOptions.EffectiveProvider == "smtp")
{
    builder.Services.AddSingleton<IEmailTransport, SmtpEmailTransport>();
}
else
{
    builder.Services.AddSingleton<IEmailTransport, SimulatedEmailTransport>();
}

if (emailOptions.BackgroundEnabled)
{
    builder.Services.AddHostedService<EmailBackgroundService>();
}
// Sauvegardes automatiques quotidiennes (BACKUP_SCHEDULE_ENABLED, BACKUP_HOUR, BACKUP_RETENTION_DAYS, BACKUP_COPY_PATH).
builder.Services.AddScheduledBackups();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = TokenRevalidation.ValidateAsync
        };
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = tokenOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = tokenOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(tokenOptions.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("StaffOnly", policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim("token_type", "staff"));
    options.AddPolicy("AdminOnly", policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim("token_type", "staff")
        .RequireRole("Admin"));
    options.AddPolicy("ManagerOrAdmin", policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim("token_type", "staff")
        .RequireRole("Admin", "Manager"));
    options.AddPolicy("ClientOnly", policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim("token_type", "client"));
});

int authPermitLimit = int.TryParse(Environment.GetEnvironmentVariable("PRESSING_AUTH_RATE_LIMIT"), out int configuredAuthPermitLimit)
    && configuredAuthPermitLimit > 0
    ? configuredAuthPermitLimit
    : 12;

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authPermitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.AddPolicy("webhook", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 120,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.AddPolicy("tracking", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

// IP réelle derrière le site web / un reverse proxy : boucle locale (par défaut) + PRESSING_TRUSTED_PROXIES
// (adresses IP séparées par des virgules). Les autres sources ne peuvent pas imposer leur X-Forwarded-For.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Un seul hop accepté : un client ne peut pas fabriquer une chaîne de proxys pour changer son IP aux yeux
    // de la limitation de débit. X-Real-IP n'est pas lu par l'application.
    options.ForwardLimit = 1;
    // Le site web n'envoie que X-Forwarded-For ; ne pas imposer autant d'entrées X-Forwarded-Proto.
    options.RequireHeaderSymmetry = false;
    foreach (string raw in (Environment.GetEnvironmentVariable("PRESSING_TRUSTED_PROXIES") ?? string.Empty)
                 .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        if (IPAddress.TryParse(raw, out IPAddress? proxy))
        {
            options.KnownProxies.Add(proxy);
        }
    }
});

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

var app = builder.Build();

// Doit rester avant UseRateLimiter : la limitation de débit est partitionnée par l'IP déjà corrigée.
app.UseForwardedHeaders();
app.UseMiddleware<ApiExceptionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapOpenApi();
app.MapGet("/", () => Results.Ok(new
{
    name = "Pressing Éclat API",
    version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "3.0.0",
    documentation = "/openapi/v1.json",
    health = "/api/health"
}));

app.MapPublicEndpoints();
app.MapMessagingEndpoints();
app.MapRemindersEndpoints();
app.MapAuthEndpoints();
app.MapStaffSecurityEndpoints();
app.MapFeedbackEndpoints();
app.MapComplaintEndpoints();
app.MapClientEndpoints();
app.MapCatalogEndpoints();
app.MapOrderEndpoints();
app.MapPortalEndpoints();
app.MapDashboardEndpoints();
app.MapAdminEndpoints();
app.MapServerInfoEndpoints();
app.MapAssistantEndpoints();
app.MapCashClosingEndpoints();
app.MapWorkshopEndpoints();
app.MapWorkshopLoadEndpoints();
app.MapPrintingEndpoints();
app.MapOnlinePaymentEndpoints();
app.MapPhotoEndpoints();
app.MapLicenseEndpoints();
app.MapExpenseEndpoints();
app.MapCorporateAccountEndpoints();
app.MapPrepaidEndpoints();
app.MapDeliveryEndpoints();
app.MapStockEndpoints();
app.MapProductivityEndpoints();
app.MapSetupEndpoints();
app.MapUnclaimedEndpoints();
app.MapDailyReportEndpoints();
app.MapIntegrationEndpoints();
app.MapBrandingEndpoints();

await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
{
    var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
    await initializer.InitializeAsync();
}

app.Run();

static EmailOptions BuildEmailOptions(IConfiguration configuration)
{
    static string Read(IConfiguration configuration, string key, string env, string fallback = "")
    {
        string? fromEnv = Environment.GetEnvironmentVariable(env);
        if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv;
        string? fromConfig = configuration[key];
        return string.IsNullOrWhiteSpace(fromConfig) ? fallback : fromConfig;
    }

    static bool ReadBool(IConfiguration configuration, string key, string env, bool fallback)
    {
        string value = Read(configuration, key, env, fallback.ToString());
        return bool.TryParse(value, out bool parsed) ? parsed : fallback;
    }

    return new EmailOptions
    {
        Provider = Read(configuration, "Email:Provider", "EMAIL_PROVIDER", "auto"),
        ResendApiKey = Read(configuration, "Email:ResendApiKey", "RESEND_API_KEY"),
        ResendFromEmail = Read(configuration, "Email:ResendFromEmail", "RESEND_FROM_EMAIL", "onboarding@resend.dev"),
        ResendFromName = Read(configuration, "Email:ResendFromName", "RESEND_FROM_NAME", "Pressing Éclat"),
        SmtpHost = Read(configuration, "Email:SmtpHost", "SMTP_HOST"),
        SmtpPort = int.TryParse(Read(configuration, "Email:SmtpPort", "SMTP_PORT", "587"), out int port) ? port : 587,
        SmtpUseSsl = ReadBool(configuration, "Email:SmtpUseSsl", "SMTP_USE_SSL", true),
        SmtpUser = Read(configuration, "Email:SmtpUser", "SMTP_USER"),
        SmtpAppPassword = Read(configuration, "Email:SmtpAppPassword", "SMTP_APP_PASSWORD"),
        ReplyTo = Read(configuration, "Email:ReplyTo", "EMAIL_REPLY_TO"),
        AppBaseUrl = Read(configuration, "App:WebUrl", "PRESSING_WEB_URL", "http://localhost:5181").TrimEnd('/'),
        BackgroundEnabled = ReadBool(configuration, "Email:BackgroundEnabled", "EMAIL_BACKGROUND_ENABLED", true)
    };
}

public partial class Program;


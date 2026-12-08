using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Dtos;
using Pressing.Core.Entities;
using static Microsoft.Playwright.Assertions;

namespace Pressing.E2E;

/// <summary>
/// Paiement réel dans la SANDBOX CamerPay (aucun argent réel). Ne s'exécute QUE si CAMERPAY_API_TOKEN (jeton SANDBOX) et CAMERPAY_SANDBOX_CONFIRMED=true sont définis dans
/// l'environnement du processus de test (jamais en CI, jamais lu dans un fichier) ; sinon le test est ignoré.
/// Variables facultatives : CAMERPAY_BASE_URL, CAMERPAY_WEBHOOK_SECRET, SANDBOX_WEB_URL et SANDBOX_API_URL
/// (adresses publiques https d'un tunnel pour recevoir le vrai webhook).
/// </summary>
public sealed class SandboxFactAttribute : FactAttribute
{
    public SandboxFactAttribute()
    {
        if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            Skip = "Test sandbox CamerPay ignoré en intégration continue.";
        else if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CAMERPAY_API_TOKEN")))
            Skip = "Test sandbox CamerPay ignoré : CAMERPAY_API_TOKEN n'est pas défini.";
        else if (!string.Equals(Environment.GetEnvironmentVariable("CAMERPAY_SANDBOX_CONFIRMED"), "true", StringComparison.OrdinalIgnoreCase))
            Skip = "Test sandbox CamerPay ignoré : définir CAMERPAY_SANDBOX_CONFIRMED=true pour confirmer que le jeton est un jeton SANDBOX.";
        else if (E2EEnvironment.SkipReason is { } reason)
            Skip = reason;
    }
}

/// <summary>API (5341) et site (5342) jetables configurés avec CamerPay (sandbox), sur une base temporaire.</summary>
public sealed class SandboxSite : IAsyncLifetime
{
    public const int ApiPort = 5341;
    public const int WebPort = 5342;
    public string ApiUrl => $"http://127.0.0.1:{ApiPort}";
    public string WebUrl => $"http://127.0.0.1:{WebPort}";

    private readonly List<Process> _processes = [];
    private readonly StringBuilder _logs = new();
    private string? _workDir;
    private string? _database;
    private IPlaywright? _playwright;

    public IBrowser Browser { get; private set; } = null!;

    /// <summary>Mot de passe administrateur (aléatoire quand l'API est exposée par un tunnel : SANDBOX_ADMIN_PASSWORD).</summary>
    public string AdminPassword { get; } = Environment.GetEnvironmentVariable("SANDBOX_ADMIN_PASSWORD") is { Length: > 0 } p ? p : "Admin@2026!";

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CAMERPAY_API_TOKEN")) ||
            !string.Equals(Environment.GetEnvironmentVariable("CAMERPAY_SANDBOX_CONFIRMED"), "true", StringComparison.OrdinalIgnoreCase) ||
            E2EEnvironment.SkipReason is not null ||
            string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            return;

        _workDir = Path.Combine(Path.GetTempPath(), "pressing-sandbox-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workDir);
        (string databaseName, string databaseConnection) = PostgresSandbox.Create("pressing_sandbox");
        _database = databaseName;
        string? publicWeb = Environment.GetEnvironmentVariable("SANDBOX_WEB_URL");
        string? publicApi = Environment.GetEnvironmentVariable("SANDBOX_API_URL");
        var env = new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Production",
            ["DOTNET_ENVIRONMENT"] = "Production",
            ["PRESSING_DB_CONNECTION"] = databaseConnection,
            ["PRESSING_DATA_DIR"] = _workDir,
            ["PRESSING_LICENSE_MARKER_DIR"] = Path.Combine(_workDir, "licence-temoin"),
            ["PRESSING_BACKUP_PATH"] = Path.Combine(_workDir, "Backups"),
            ["PRESSING_JWT_KEY"] = "sandbox-jwt-key-0123456789-abcdefghijklmnopqrstuvwxyz-ABCDEF",
            ["PRESSING_SEED_DEMO"] = Environment.GetEnvironmentVariable("SANDBOX_SEED_DEMO") ?? "true",
            ["PRESSING_ADMIN_USERNAME"] = "admin",
            ["PRESSING_ADMIN_PASSWORD"] = AdminPassword,
            ["EMAIL_PROVIDER"] = "simulated",
            ["EMAIL_BACKGROUND_ENABLED"] = "false",
            ["REMINDERS_ENABLED"] = "false",
            ["BACKUP_SCHEDULE_ENABLED"] = "false",
            ["WHATSAPP_PROVIDER"] = "simulated",
            ["PAYMENT_PROVIDER"] = "camerpay",
            ["CAMERPAY_API_TOKEN"] = Environment.GetEnvironmentVariable("CAMERPAY_API_TOKEN")!,
            ["CAMERPAY_WEBHOOK_SECRET"] = Environment.GetEnvironmentVariable("CAMERPAY_WEBHOOK_SECRET") ?? "",
            ["CAMERPAY_CURRENCY"] = "XAF",
            // Base jetable : les numéros de ticket se répètent d'un essai à l'autre, pas les identifiants de facture.
            ["CAMERPAY_INVOICE_PREFIX"] = "SBX" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant() + "-",
            // Relecture déclenchée explicitement par le test : résultat déterministe.
            ["ONLINE_PAYMENT_RECONCILE_ENABLED"] = "false",
            ["PRESSING_API_URL"] = ApiUrl,
            ["PRESSING_WEB_URL"] = publicWeb ?? WebUrl,
            ["PRESSING_PUBLIC_API_URL"] = publicApi ?? ApiUrl,
        };
        if (Environment.GetEnvironmentVariable("CAMERPAY_BASE_URL") is { Length: > 0 } baseUrl) env["CAMERPAY_BASE_URL"] = baseUrl;

        try
        {
            Start("Pressing.Api", ApiUrl, env, ApiPort);
            await WaitAsync(ApiUrl + "/api/health");
            Start("Pressing.Web", WebUrl, new Dictionary<string, string>(env) { ["PRESSING_PUBLIC_API_URL"] = ApiUrl }, WebPort);
            await WaitAsync(WebUrl + "/");
            _playwright = await Playwright.CreateAsync();
            Browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        }
        catch
        {
            string logs;
            lock (_logs) logs = _logs.ToString();
            await DisposeAsync();
            throw new InvalidOperationException("Démarrage de l'environnement sandbox impossible.\n" + logs);
        }
    }

    public Task DisposeAsync()
    {
        try { Browser?.CloseAsync().GetAwaiter().GetResult(); } catch { /* arrêt au mieux */ }
        _playwright?.Dispose();
        foreach (var p in _processes)
        {
            try { if (!p.HasExited) p.Kill(entireProcessTree: true); p.WaitForExit(5000); } catch { /* déjà arrêté */ }
            p.Dispose();
        }

        if (_database is not null)
        {
            try { PostgresSandbox.Drop(_database); } catch (Npgsql.NpgsqlException) { }
            _database = null;
        }

        if (_workDir is not null)
        {
            for (var i = 0; i < 5; i++)
            {
                try { Directory.Delete(_workDir, true); break; }
                catch { Thread.Sleep(300); }
            }
        }

        return Task.CompletedTask;
    }

    private void Start(string project, string url, Dictionary<string, string> env, int port)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = E2EEnvironment.ProjectDir(project),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add(E2EEnvironment.DllPath(project));
        psi.ArgumentList.Add("--urls");
        psi.ArgumentList.Add(url);
        foreach (var (k, v) in env) psi.Environment[k] = v;
        psi.Environment.Remove("ASPNETCORE_URLS");

        var process = new Process { StartInfo = psi };
        // Les journaux ne contiennent jamais le jeton (l'API ne le journalise pas) ; on les garde pour le diagnostic.
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (_logs) _logs.AppendLine($"[{project}:{port}] {e.Data}"); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (_logs) _logs.AppendLine($"[{project}!] {e.Data}"); };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _processes.Add(process);
    }

    private static async Task WaitAsync(string url)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (DateTime.UtcNow < deadline)
        {
            try { using var r = await http.GetAsync(url); if ((int)r.StatusCode < 500) return; } catch { /* pas encore prêt */ }
            await Task.Delay(500);
        }

        throw new TimeoutException($"{url} n'a pas répondu en 90 s.");
    }

    public string Logs { get { lock (_logs) return _logs.ToString(); } }
}

public sealed class CamerPaySandboxTests(SandboxSite site, Xunit.Abstractions.ITestOutputHelper output) : IClassFixture<SandboxSite>
{
    private const string TestPhone = "+237 690 00 00 01";
    private const string Password = "Sandbox@2026!";

    private static readonly SemaphoreSlim ClientLock = new(1, 1);
    private static ClientDto? _sharedClient;

    private async Task<(PressingApiClient Staff, PressingApiClient Portal, ClientDto Client)> SetupClientAsync()
    {
        var staff = new PressingApiClient(site.ApiUrl);
        await staff.LoginStaffAsync("admin", site.AdminPassword);
        // Un seul client de test (le numéro de téléphone est unique), partagé par les scénarios.
        await ClientLock.WaitAsync();
        try
        {
            _sharedClient ??= (await staff.CreateClientAsync(new CreateClientRequest(
                "Sandra", "Sandbox", "690000001", "690000001", "sandra.sandbox@example.com", null, null, Password, false)))!;
        }
        finally
        {
            ClientLock.Release();
        }

        var portal = new PressingApiClient(site.ApiUrl);
        await portal.LoginClientAsync("690000001", Password);
        return (staff, portal, _sharedClient);
    }

    private static async Task<OrderDto> CreateOrderAsync(PressingApiClient staff, ClientDto client, decimal unitPrice)
    {
        var categories = (await staff.GetCatalogAsync())!;
        var category = categories.First(c => c.Prices.Any(p => p.IsActive));
        var price = category.Prices.First(p => p.IsActive);
        return (await staff.CreateOrderAsync(new CreateOrderRequest(
            client.Id,
            [new CreateOrderItemRequest(category.Id, price.ServiceType, 1, unitPrice, false, null, "Test sandbox", null)],
            false, null, DeliveryType.StorePickup, null, 0, 0, null, 0, null, 0, PaymentMethod.Cash, null)))!;
    }

    /// <summary>Dossier d'échange (SANDBOX_HANDOFF_DIR) où le test dépose l'adresse à ouvrir dans un navigateur ordinaire.</summary>
    private static string? HandoffDir => Environment.GetEnvironmentVariable("SANDBOX_HANDOFF_DIR");

    private bool _clickedAutomatically = true;

    private async Task<OnlinePaymentDto> WaitForAsync(PressingApiClient portal, int id, Func<OnlinePaymentDto, bool> done)
    {
        OnlinePaymentDto? last = null;
        int attempts = _clickedAutomatically ? 15 : 160;
        for (int i = 0; i < attempts; i++)
        {
            last = await portal.GetPortalPaymentAsync(id, refresh: true);
            if (last is not null && done(last)) return last;
            await Task.Delay(1500);
        }

        throw new Xunit.Sdk.XunitException($"Statut final non atteint (dernier : {last?.Status}).\n{site.Logs}");
    }

    /// <summary>Garde-fou : un jeton de PRODUCTION donnerait une vraie page de paiement ; on s'arrête aussitôt.</summary>
    private static void AssertSandbox(string payUrl)
    {
        if (!payUrl.Contains("/sandbox/simulate/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Adresse de paiement hors sandbox : le jeton CamerPay n'est pas un jeton sandbox. Test interrompu, rien n'a été payé.");
    }

    /// <summary>
    /// Ouvre la page de simulation et clique le scénario. L'hébergeur de CamerPay (LWS) affiche une « vérification
    /// navigateur » aux navigateurs automatisés : elle n'est jamais contournée. Dans ce cas, avec SANDBOX_HANDOFF_DIR,
    /// l'adresse est déposée dans un fichier pour qu'une personne (ou un navigateur ordinaire) clique ; sans ce dossier,
    /// le scénario s'arrête là (moitié « création du paiement » vérifiée seulement) et le dit dans la sortie du test.
    /// </summary>
    private async Task<bool> ClickSimulationAsync(string payUrl, string kind)
    {
        await using var context = await site.Browser.NewContextAsync(new BrowserNewContextOptions { Locale = "fr-FR" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(payUrl);
        if ((await page.Locator("body").InnerTextAsync()).Contains("Vérification navigateur", StringComparison.OrdinalIgnoreCase))
        {
            _clickedAutomatically = false;
            if (HandoffDir is { Length: > 0 } dir)
            {
                Directory.CreateDirectory(dir);
                await File.WriteAllTextAsync(Path.Combine(dir, $"payurl-{kind}.txt"), payUrl);
                output.WriteLine($"Vérification navigateur de l'hébergeur : en attente d'un clic manuel ({kind}) sur {payUrl}");
                return true;
            }

            output.WriteLine("Vérification navigateur de l'hébergeur : clic automatique impossible, scénario arrêté après la création du paiement.");
            return false;
        }

        var button = page.GetByText(kind == "success" ? new Regex("Simuler le succ", RegexOptions.IgnoreCase) : new Regex("Simuler l.{0,2}[ée]chec", RegexOptions.IgnoreCase)).First;
        try
        {
            await button.ClickAsync(new() { Timeout = 20000 });
        }
        catch (TimeoutException)
        {
            string text = await page.Locator("body").InnerTextAsync();
            throw new Xunit.Sdk.XunitException($"Bouton de simulation introuvable sur {new Uri(page.Url).GetLeftPart(UriPartial.Path)}.\nTexte de la page :\n{text}");
        }

        await page.WaitForLoadStateAsync(LoadState.NetworkIdle, new() { Timeout = 20000 });
        return true;
    }

    [SandboxFact]
    public async Task Succes_simule_encaisse_le_solde_une_seule_fois_apres_relectures_repetees()
    {
        var (staff, portal, client) = await SetupClientAsync();
        OrderDto order = await CreateOrderAsync(staff, client, 1500);
        Assert.Equal(1500m, order.Balance);

        var started = (await portal.StartPortalPaymentAsync(order.Id, "orange_money", TestPhone))!;
        AssertSandbox(started.PayUrl);
        Assert.StartsWith("https://", started.PayUrl);
        output.WriteLine("Adresse de paiement : " + new Uri(started.PayUrl).GetLeftPart(UriPartial.Authority) + "/" + started.PayUrl.Split('/')[3] + "/…");
        var pending = (await portal.GetPortalPaymentAsync(started.Id, refresh: false))!;
        Assert.Contains(pending.Status, new[] { OnlinePaymentStatus.Pending, OnlinePaymentStatus.Processing });

        if (!await ClickSimulationAsync(started.PayUrl, "success")) return;

        // Relecture par GET /status (aucun webhook public requis).
        var paid = await WaitForAsync(portal, started.Id, p => p.Status == OnlinePaymentStatus.Completed);
        Assert.NotNull(paid.TransactionUuid);

        // Avec un tunnel https public (SANDBOX_API_URL), CamerPay doit aussi avoir livré le vrai webhook signé.
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SANDBOX_API_URL")))
        {
            for (int i = 0; i < 20 && !site.Logs.Contains("Webhook CamerPay accepté pour la facture", StringComparison.Ordinal); i++)
                await Task.Delay(1000);
            Assert.Contains("Webhook CamerPay accepté pour la facture", site.Logs);
            output.WriteLine("Vrai webhook CamerPay reçu, signature HMAC valide.");
        }

        // Relectures répétées (retour client, bouton du Desktop) : toujours un seul encaissement.
        await staff.CheckOnlinePaymentAsync(started.Id);
        await staff.CheckOnlinePaymentAsync(started.Id);
        await portal.GetPortalPaymentAsync(started.Id);

        var after = (await staff.GetOrderAsync(order.Id))!;
        Assert.Equal(0m, after.Balance);
        var payments = after.Payments.Where(p => p.Method == PaymentMethod.MobileMoney).ToList();
        var single = Assert.Single(payments);
        Assert.Equal(paid.TransactionUuid, single.Reference);
        Assert.Equal(1500m, single.Amount);

        // Page de retour du site pour ce paiement.
        await using var context = await site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = site.WebUrl, Locale = "fr-FR" });
        var page = await context.NewPageAsync();
        await page.GotoAsync("/compte/connexion");
        await page.GetByLabel("Téléphone ou e-mail").FillAsync("690000001");
        await page.Locator("#Password").FillAsync(Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Se connecter" }).ClickAsync();
        await page.WaitForURLAsync("**/compte", new() { WaitUntil = WaitUntilState.Commit });
        await page.GotoAsync($"/compte/paiements/{started.Id}/retour", new() { WaitUntil = WaitUntilState.DOMContentLoaded });
        await Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("Paiement reçu");
    }

    [SandboxFact]
    public async Task Echec_simule_ne_encaisse_rien_et_garde_la_raison()
    {
        var (staff, portal, client) = await SetupClientAsync();
        OrderDto order = await CreateOrderAsync(staff, client, 1200);

        var started = (await portal.StartPortalPaymentAsync(order.Id, "orange_money", TestPhone))!;
        AssertSandbox(started.PayUrl);
        if (!await ClickSimulationAsync(started.PayUrl, "failure")) return;

        var failed = await WaitForAsync(portal, started.Id,
            p => p.Status is OnlinePaymentStatus.Failed or OnlinePaymentStatus.Cancelled);
        Assert.False(string.IsNullOrWhiteSpace(failed.FailureReason));

        await staff.CheckOnlinePaymentAsync(started.Id);
        var after = (await staff.GetOrderAsync(order.Id))!;
        Assert.Equal(1200m, after.Balance);
        Assert.DoesNotContain(after.Payments, p => p.Method == PaymentMethod.MobileMoney);
    }
}

using Pressing.Client;
using Pressing.Core;
using Pressing.Core.Hosting;
using Pressing.Desktop.Dialogs;
using Pressing.Desktop.Forms;
using Pressing.Desktop.Services;
using Pressing.Desktop.Ui;

namespace Pressing.Desktop;

static class Program
{
    public const string DefaultApiUrl = "http://localhost:5180";

    private static bool _fatalShown;

    /// <summary>Point d'entrée : connexion → fenêtre principale ; retour à la connexion si la session expire.</summary>
    [STAThread]
    static int Main(string[] args)
    {
        // Setup : code d'installation et vérification de la clé d'activation, sans fenêtre.
        if (SetupActivation.TryRun(args) is int setupResult)
        {
            return setupResult;
        }

        EnvFile.Load(AppContext.BaseDirectory);
        EnvFile.Load();

        // Contrôle visuel (auto-test) : rendu à 96 dpi pour vérifier la mise en page à 100 % (ou à 150 % avec
        // PRESSING_UI_SCALE=1.5) quel que soit le réglage d'affichage de Windows.
        if (Environment.GetEnvironmentVariable("PRESSING_DPI_UNAWARE") == "1")
        {
            Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        }

        ApplicationConfiguration.Initialize();
        // Le mode d'exceptions doit être fixé AVANT le mode sombre : SetColorMode crée déjà une fenêtre
        // et SetUnhandledExceptionMode lève alors InvalidOperationException (l'application ne démarrait plus).
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.SetColorMode(SystemColorMode.Dark);
        Application.ThreadException += (_, e) => ShowUnhandled(e.Exception, recoverable: true);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ShowUnhandled(e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()), recoverable: false);
        Theme.InitializeDpi();

        // Autotest : jamais de dialogue de configuration du poste ni de lancement de serveur (adresse = .env ou défaut).
        if (args.Any(a => string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            string? screens = args.SkipWhile(a => !string.Equals(a, "--screens", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
            return SelfTest.Run(ResolveApiUrl(), screens);
        }

        // Contrôle visuel du dialogue « Configuration du poste » (sans rien lancer ni enregistrer).
        string? stationShots = args.SkipWhile(a => !string.Equals(a, "--capture-station", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
        if (stationShots is not null)
        {
            return CaptureStationDialogs(stationShots);
        }

        return RunApplication();
    }

    private static int CaptureStationDialogs(string directory)
    {
        Directory.CreateDirectory(directory);
        (string Name, Func<Form> Create)[] cases =
        {
            ("station-serveur", () => new StationConfigDialog(null, null)),
            ("station-client", () => new StationConfigDialog(new StationConfig(StationMode.Client, "192.168.1.20", 5180), null)),
            ("serveur-config-env", () => new ServerConfigDialog(Path.GetTempPath()))
        };
        foreach ((string name, Func<Form> create) in cases)
        {
            using Form dialog = create();
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(-5000, -5000);
            dialog.ShowInTaskbar = false;
            dialog.Show();
            Application.DoEvents();
            Thread.Sleep(400);
            Application.DoEvents();
            using Bitmap bitmap = new(dialog.Width, dialog.Height);
            dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, dialog.Size));
            bitmap.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            dialog.Close();
        }

        return 0;
    }

    private static int RunApplication()
    {
        // Ordre de priorité de l'adresse de l'API : 1. PRESSING_PUBLIC_API_URL (.env) ; 2. poste.json
        // (Configuration du poste) ; 3. http://localhost:5180.
        string? envUrl = Environment.GetEnvironmentVariable("PRESSING_PUBLIC_API_URL");
        bool envDefined = !string.IsNullOrWhiteSpace(envUrl);
        StationConfig? station = StationConfigStore.Load();
        if (station is null && !envDefined)
        {
            station = AskStation(null, null);
            if (station is null)
            {
                return 0; // configuration annulée au premier lancement : on quitte
            }
        }

        ServerHost? host = null;
        string? notice = null;
        try
        {
            while (true)
            {
                if (station is { Mode: StationMode.Server } && host is null)
                {
                    host = StartServer(out notice);
                }

                string apiUrl = ApiAddress.Resolve(envUrl, station, ServerPorts.Api);
                using PressingApiClient api = new(apiUrl) { StationId = StationIdentity.Id, StationName = StationIdentity.Name };
                // Identité de l'enseigne (nom, logo, couleur) avant d'afficher la connexion : marque blanche.
                BrandIdentity.TryLoad(api);
                AppSession? session;
                bool changeServer;
                using (FrmLogin login = new(api, apiUrl, notice))
                {
                    Application.Run(login);
                    session = login.Session;
                    changeServer = login.ChangeServerRequested;
                }

                notice = null;
                if (changeServer)
                {
                    ConfirmStopServer(host);
                    host = null;
                    ServerHost.Current = null;
                    station = AskStation(station, envDefined ? envUrl : null) ?? station;
                    continue;
                }

                if (session is null)
                {
                    return 0; // fenêtre de connexion fermée : on quitte
                }

                using FrmMain main = new(session);
                Application.Run(main);
                switch (main.ExitReason)
                {
                    case MainExitReason.SessionExpired:
                        notice = "Votre session a expiré. Veuillez vous reconnecter.";
                        break;
                    case MainExitReason.LoggedOut:
                        break;
                    default:
                        return 0;
                }
            }
        }
        finally
        {
            ConfirmStopServer(host);
        }
    }

    /// <summary>Affiche « Configuration du poste » ; enregistre et renvoie le choix, ou null si l'utilisateur annule.</summary>
    private static StationConfig? AskStation(StationConfig? current, string? envOverrideUrl)
    {
        using StationConfigDialog dialog = new(current, envOverrideUrl);
        dialog.StartPosition = FormStartPosition.CenterScreen;
        if (dialog.ShowDialog() != DialogResult.OK || dialog.Result is null)
        {
            return null;
        }

        try
        {
            StationConfigStore.Save(dialog.Result);
        }
        catch (Exception ex)
        {
            AppDialogs.Error(null, "Le choix n'a pas pu être enregistré (" + ex.Message + "). Il sera redemandé au prochain lancement.");
        }

        return dialog.Result;
    }

    /// <summary>Démarre l'API, le site et ngrok ; les avertissements non bloquants deviennent la note de l'écran de connexion.</summary>
    private static ServerHost StartServer(out string? notice)
    {
        EnsureServerConfiguration();
        ServerHost host = new(ServerPorts.Api, ServerPorts.Web);
        ServerHost.Current = host;
        using FrmStartup startup = new(host);
        Application.Run(startup);
        ServerStartResult? result = startup.Result;
        notice = null;
        if (result is { Ok: false })
        {
            AppDialogs.Error(null, result.Error ?? "Le serveur n'a pas pu démarrer.", "Serveur non démarré");
        }

        if (result?.Warnings.Count > 0)
        {
            notice = string.Join(" ", result.Warnings);
        }

        return host;
    }

    /// <summary>
    /// Paquet installé (dossier api\ à côté de l'exe) sans .env : propose de l'importer ou de continuer avec la configuration
    /// par défaut. Le choix « par défaut » est mémorisé (un .env déposé plus tard sera pris en compte au lancement suivant).
    /// </summary>
    private static void EnsureServerConfiguration()
    {
        string installDir = ServerHost.InstallDirectory;
        string marker = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PressingEclat", "serveur-sans-env.txt");
        if (!Directory.Exists(Path.Combine(installDir, "api")) || File.Exists(Path.Combine(installDir, ".env")) || File.Exists(marker))
        {
            return;
        }

        using ServerConfigDialog dialog = new(installDir) { StartPosition = FormStartPosition.CenterScreen };
        if (dialog.ShowDialog() == DialogResult.OK)
        {
            EnvFile.LoadFile(Path.Combine(installDir, ".env"));
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            File.WriteAllText(marker, "Configuration par défaut choisie : supprimez ce fichier pour revoir la proposition d'import du .env.");
        }
        catch
        {
            // La proposition sera simplement refaite au prochain lancement.
        }
    }

    /// <summary>« Arrêter aussi le serveur ? » : Oui arrête (par PID) ce que ce Desktop a lancé ; Non laisse tout tourner.</summary>
    private static void ConfirmStopServer(ServerHost? host)
    {
        if (host is null || !host.OwnsRunningProcesses)
        {
            return;
        }

        bool stop = AppDialogs.Confirm(null, "Arrêter aussi le serveur ?",
            "Ce poste a démarré le serveur du pressing (API, site web" + (host.Ngrok == ComponentState.Running ? ", ngrok" : string.Empty) +
            "). Si vous l'arrêtez, les autres postes et le site client ne fonctionneront plus.\n\nOui : arrêter le serveur.\nNon : le laisser tourner pour les autres postes.",
            "Oui, arrêter");
        if (stop)
        {
            host.StopOwned();
        }
    }

    /// <summary>Adresse de l'API pour l'autotest et les usages sans configuration de poste : .env, sinon défaut.</summary>
    public static string ResolveApiUrl() => ApiAddress.Resolve(Environment.GetEnvironmentVariable("PRESSING_PUBLIC_API_URL"), null);

    private static string LogPath
    {
        get
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PressingEclat");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "desktop.log");
        }
    }

    private static void ShowUnhandled(Exception exception, bool recoverable)
    {
        try
        {
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Journal indisponible : sans importance.
        }

        if (exception is ApiException { IsUnauthorized: true })
        {
            return; // géré par la coque (retour à la connexion)
        }

        if (_fatalShown)
        {
            return;
        }

        try
        {
            if (!recoverable)
            {
                _fatalShown = true;
            }

            string message = exception is ApiException api
                ? api.Message
                : "Une erreur inattendue s'est produite. Si le problème persiste, redémarrez l'application." +
                  Environment.NewLine + Environment.NewLine + exception.Message;
            AppDialogs.Error(null, message, recoverable ? "Erreur" : "Erreur fatale");
        }
        catch
        {
            MessageBox.Show(exception.Message, "Pressing Éclat", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        if (!recoverable)
        {
            Environment.Exit(1);
        }
    }
}

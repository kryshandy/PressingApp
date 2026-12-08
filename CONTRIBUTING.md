# Contribuer à Pressing Éclat — fonctionnalités avancées

La **version 3.1.0** est la version **commerciale** : licence et clé d'activation, intégrations configurables,
commandes vocales, dépenses, import de clients (voir [README.md](README.md) et la section 0 ci-dessous).
Ce guide explique **comment l'équipe de 5 développe la suite sans se marcher dessus** : organisation
du code, règles Git, répartition des chantiers avancés et critères de qualité.

> Règle d'or : `main` doit **toujours** compiler, passer les tests et pouvoir être livrée.

---

## 0. Nouveautés de la version commerciale (3.1.0) et règles associées

| Fonctionnalité | Où | Règle pour l'équipe |
| --- | --- | --- |
| **Licence / clé d'activation** (éditions Essentiel, Pro, Entreprise ; essai ; mode restreint ; quota de postes) | `Pressing.Core/Licensing`, `Pressing.Api/Infrastructure/LicenseService.cs`, `Endpoints/LicenseEndpoints.cs`, Desktop › Paramètres › Licence | Une nouvelle fonction premium se protège par `.RequireLicenseFeature(LicenseFeatures.X)` (HTTP 402) ; une création de données par `.RequireLicenseOperational()`. **Jamais** de variable « désactiver la licence » : les tests tournent en essai (base neuve) ou avec une clé de test injectée par `ConfigureTestServices` (voir `LicenseApiTests`). Le mode restreint ne bloque jamais consultation, encaissement ni retrait. |
| **Marque blanche** (logo, couleurs, nom et slogan de l'enseigne) | `Pressing.Core/Branding`, `Endpoints/BrandingEndpoints.cs`, Paramètres › Boutique › Identité visuelle | Toute nouvelle couleur d'accent passe par `Theme.Accent` (Desktop) ou `var(--brass)` (site) : **jamais** de couleur de marque en dur. Le nom affiché vient de `BrandIdentity.Name` (Desktop) ou de la boutique (site, reçus). |
| **Émission et supervision des licences** (`liste`, `stats`, `tableau`, `renouveler`, `revoquer`) | `tools/licence` (outil éditeur, jamais livré), `Licensing/revocations.txt` | La **clé privée** vit hors du dépôt (`%APPDATA%\PressingEclat-Editeur\licence-privee.pem`) ; `*.pem` et `*.lic` sont ignorés par Git. Ne jamais régénérer la paire de clés : toutes les licences vendues en dépendent. |
| **Setup à clé d'activation obligatoire** | `installer/PressingEclat.iss`, `Pressing.Desktop/Services/SetupActivation.cs` | Le setup appelle `PressingEclat.exe --setup-code` et `--setup-licence` : garder ces commandes sans fenêtre et rétrocompatibles. Fichiers `.ps1`, `.iss` et contrat : UTF-8 avec BOM. |
| **Intégrations configurables** (CamerPay, SasPay, SMTP, WhatsApp, ngrok) | `Pressing.Core/Configuration/IntegrationCatalog.cs`, `Endpoints/IntegrationEndpoints.cs`, Desktop › Paramètres › Intégrations | Liste **fermée** : une nouvelle variable d'intégration s'ajoute au catalogue (libellé, aide, `Secret`, options). Un secret n'est **jamais** renvoyé par l'API ni écrit dans un journal. Les tests utilisent `PRESSING_ENV_FILE` (jamais le vrai `.env`). |
| **Messages de rappel personnalisables** | `Pressing.Core/Messaging/MessageTemplates.cs`, Paramètres › Messages de rappel | Nouveau rappel = nouvelle `Definition` (textes d'origine) ; seules les variables du catalogue sont acceptées. |
| **Commandes vocales** (F9) | `Pressing.Core/Assistant/VoiceCommands.cs`, `Pressing.Desktop/Services/MicrophoneRecorder.cs`, `FrmMain.ExecuteVoiceAsync` | Nouvelle commande = une règle dans `VoiceCommands.Parse` **et** son test dans `VoiceCommandsTests` ; une phrase non reconnue reste un dépôt dicté (assistant). |
| **Dépenses et résultat** | `Services/ExpenseService.cs`, Desktop › Finances › Dépenses | Une sortie de caisse (`FromTill`) modifie la clôture du jour : ne jamais l'autoriser sur une caisse validée. |
| **Import de clients CSV** | `Services/ClientImportService.cs`, Desktop › Clients › Importer | Toujours une simulation (`dryRun`) avant l'import ; aucun consentement présumé. |
| **Vitrine commerciale** | `marketing/` | Tarifs alignés sur `docs/produit/PRODUIT-ET-LICENCE.md` ; captures régénérées par `scripts\ci-selftest.ps1 -Captures`. |

**Identité Git** : chaque commit est signé par son auteur réel (`git config user.name` / `user.email`) ; aucune
mention d'outil ou d'assistant (pas de `Co-Authored-By` d'outil) dans les commits, les PR ni les notes de version.

## 1. Comprendre l'architecture en 5 minutes

> Vue complète (schémas, licence, mode serveur, données) : [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). Guides :
> [lancement](docs/GUIDE-LANCEMENT.md) (installation chez un client) et [créateur](docs/GUIDE-EDITEUR.md)
> (clés d'activation, supervision, publication : réservé à l'éditeur).

```
PressingApp.sln
├── src/Pressing.Core      ← le cœur : entités EF Core, DTO, services métier, PDF, e-mails
├── src/Pressing.Api       ← API REST (minimal API, JWT). SEUL projet qui touche la base PostgreSQL
├── src/Pressing.Client    ← client HTTP typé de l'API, partagé par Desktop et Web
├── src/Pressing.Desktop   ← application Windows Forms du personnel (thème sombre)
├── src/Pressing.Web       ← site public + espace client (ASP.NET Core MVC)
├── tests/Pressing.Tests   ← tests unitaires et d'intégration (xUnit)
├── tests/Pressing.E2E     ← tests de bout en bout du site (Playwright)
├── tools/assistant        ← assistant vocal IA local (Whisper + llama.cpp)
├── tools/licence          ← outil ÉDITEUR d'émission des licences (jamais livré)
├── installer/             ← setup Inno Setup (clé d'activation, configuration avancée)
├── marketing/             ← vitrine commerciale et brochure PDF
├── docs/API.md            ← contrat de l'API (référence unique entre les projets)
├── docs/produit/          ← offre, licence, feuille de route métier
└── scripts/               ← build, start, stop, publish, init-postgres, install-service, ci-selftest, check-encoding
```

Le chemin d'une fonctionnalité est **toujours le même** :

1. **Core** : entité (`Entities/`) → DTO (`Dtos/`) → règle métier dans un service (`Services/`).
2. **Api** : une route dans `Endpoints/XxxEndpoints.cs` avec la bonne politique (`StaffOnly`, `ManagerOrAdmin`, `AdminOnly`, `ClientOnly`).
3. **docs/API.md** : ajout de la ligne de la route (même PR !).
4. **Client** : une méthode dans `PressingApiClient.cs`.
5. **Desktop** et/ou **Web** : l'écran qui l'utilise.
6. **Tests** : au minimum un test d'intégration du scénario nominal et un cas refusé.

Règles d'architecture à ne jamais casser :

- Le Desktop et le Web **ne lisent jamais la base directement** : tout passe par l'API.
- La logique métier vit dans **Core** (pas dans les endpoints, pas dans les formulaires).
- Les services lèvent `InvalidOperationException` / `ArgumentException` / `KeyNotFoundException` avec un **message en français lisible** : le middleware de l'API les transforme en 400/404 et le client les affiche tels quels.
- Toute opération sensible appelle `AuditService.LogAsync`.
- Aucun secret dans le dépôt : tout passe par `.env` (modèle : `.env.example`).

## 2. Mettre en place son poste

```powershell
git clone https://github.com/kryshandy/PressingApp.git
cd PressingApp
copy .env.example .env
.\scripts\build.ps1 -Tests
.\scripts\start.ps1
```

Comptes de démonstration : voir la section « Comptes » du README.

**Base de données de développement** : un serveur PostgreSQL doit être accessible (voir
[docs/DEVELOPPEMENT.md](docs/DEVELOPPEMENT.md)). Par défaut l'application vise `127.0.0.1:5432`, base `pressing`,
utilisateur `pressing` ; ajustez `PRESSING_DB_CONNECTION` ou les variables `PRESSING_DB_*` dans `.env`. Pour
expérimenter sans abîmer vos données, utilisez une **base jetable** (`createdb pressing_dev`) et pointez
`PRESSING_DB_NAME=pressing_dev`.

## 3. Workflow Git

| Élément | Règle |
| --- | --- |
| Branche principale | `main`, protégée : on n'y pousse **jamais** directement |
| Branche de travail | `prenom/sujet-court` — ex. `mael/paiement-mobile-money` |
| Commits | petits et fréquents, en français, préfixés par la zone : `API : …`, `Core : …`, `Desktop : …`, `Web : …`, `Tests : …`, `Docs : …` |
| Synchronisation | `git pull --rebase origin main` au moins une fois par jour |
| Pull Request | une PR par fonctionnalité, description = quoi / pourquoi / comment tester / captures d'écran |
| Revue | **Copilot relit automatiquement** chaque PR (effort Max, consignes dans `.github/copilot-instructions.md`) ; on traite chacun de ses commentaires. **+ 1 relecteur humain d'un autre lot** (obligatoire pour `Core/Data`, `Program.cs` et la sécurité, via CODEOWNERS). L'auteur ne fusionne jamais sa PR sans approbation |
| Fusion | « Squash and merge » si les commits sont désordonnés, sinon « Rebase and merge » |

Avant d'ouvrir une PR, **obligatoire** :

```powershell
.\scripts\build.ps1 -Tests
```

…puis tester à la main le scénario dans le Desktop et/ou le site.

### Zones sensibles (prévenir l'équipe avant d'y toucher)

- `Pressing.Core/Data/PressingDbContext.cs` et les entités : changement de schéma (voir §5).
- `Pressing.Api/Program.cs` : authentification, politiques, services enregistrés.
- `Pressing.Desktop/Ui/Theme.cs` et `Pressing.Web/wwwroot/css/site.css` : identité visuelle commune.
- `docs/API.md` : contrat partagé.

## 4. Répartition des chantiers avancés (5 lots)

> **Attribution et échéances à jour : `docs/Bilan-integration-et-attentes.pdf` (28/11/2026)** — lot 1 : Astride ;
> lot 2 : Mael ; lot 3 : Serena ; lots 4 et 5 : Kevin et Victoire. La liste des tâches ci-dessous reste la référence.

Chaque lot est **indépendant** : un propriétaire principal, des fichiers majoritairement à lui,
et des points de contact clairement identifiés. Les priorités sont notées **P1** (à faire en premier) à **P3**.

### Lot A — Notifications & relation client
*Propriétaire : membre 1*

- **P1** Notifications WhatsApp / SMS (commande prête, rappel de retrait, relance d'impayé) via un fournisseur (Twilio, WhatsApp Cloud API, Orange SMS…). Créer une interface `IMessageTransport` sur le modèle de `IEmailTransport` (`Core/Email/EmailTransport.cs`).
- **P1** Tâche planifiée de rappels (`BackgroundService` sur le modèle de `Api/Infrastructure/EmailBackgroundService.cs`) : articles prêts non retirés depuis N jours, soldes impayés.
- **P2** Préférences de contact du client (e-mail / WhatsApp / aucun) dans la fiche client et le profil web.
- **P3** Enquête de satisfaction après retrait.

Points de contact : `EmailService`, `SettingsKeys`, écran Paramètres (Desktop), profil (Web).

### Lot B — Paiement en ligne & livraison
*Propriétaire : membre 2*

- **P1** Paiement en ligne du solde depuis l'espace client (Mobile Money : Orange Money, MTN, Wave, via un agrégateur type CinetPay / PayDunya ; ou Stripe). Webhook de confirmation → `PaymentService.AddPaymentCoreAsync` avec `PaymentMethod.MobileMoney`. **Jamais** de clé de production dans le dépôt ; utiliser le mode test du fournisseur.
- **P1** Demande de collecte / livraison à domicile depuis le site (créneaux), file des demandes côté Desktop. L'entité `Order` possède déjà `DeliveryType`, `DeliveryAddress`, `DeliveryFee`.
- **P2** Planning des livreurs et statut de tournée.
- **P3** Abonnements / forfaits mensuels (ex. 20 chemises par mois).

Points de contact : `OrderService`, `PaymentService`, `PortalEndpoints`, contrôleurs `/compte` du Web.

### Lot C — Atelier & production
*Propriétaire : membre 3*

- **P1** Étiquettes par article (code-barres / QR, `QRCoder` est déjà référencé) imprimables au dépôt ; scan en atelier pour changer le statut d'un article.
- **P1** Impression du ticket sur imprimante thermique 80 mm (en plus du PDF A5 actuel de `Core/Reports/ReceiptService.cs`).
- **P2** Photos des articles au dépôt (taches, défauts) stockées côté API et visibles dans le détail de commande.
- **P2** Postes de travail (lavage, séchage, repassage, contrôle qualité) et temps passé.
- **P3** Gestion du stock de consommables (lessive, cintres, housses) avec alertes.

Points de contact : `OrderItem`, `OrderService.UpdateItemStatusAsync`, écran détail de commande (Desktop).

### Lot D — Gestion, finance & analytique
*Propriétaire : membre 4*

- **P1** Clôture de caisse journalière (« Z de caisse ») : fond de caisse, encaissements par mode, écart constaté, validation par un manager, historique.
- **P1** Dépenses / charges (loyer, électricité, salaires, produits) et marge réelle.
- **P2** Rapports avancés : exports Excel et PDF, comparaison de périodes, meilleurs clients, articles les plus rentables (base : `ReportService`).
- **P3** Multi-boutiques (une `ShopId` sur les entités principales, sélection de la boutique à la connexion).

Points de contact : `ReportService`, `DashboardService`, écrans Caisse et Rapports (Desktop).

### Lot E — Qualité, sécurité & déploiement
*Propriétaire : membre 5 (ou l'intégrateur de l'équipe)*

- **Fait** Migrations EF Core : schéma versionné (`Core/Data/Migrations`), baseline PostgreSQL appliquée automatiquement au démarrage, import des anciennes bases SQLite via `tools/Pressing.DbImport`.
- **Fait** Intégration continue GitHub Actions : `dotnet build` + `dotnet test` sur chaque PR (runner `windows-latest` pour le Desktop), PostgreSQL de test démarré par le workflow.
- **Fait** Sauvegardes automatiques planifiées et rotation (`pg_dump` vérifié par `pg_restore --list`, rétention configurable).
- **P2** Sécurité : double authentification pour les comptes Admin, verrouillage après échecs répétés, politique de mots de passe, écran de consultation du journal d'audit.
- **P3** Déploiement : publication `dotnet publish`, services Windows et PostgreSQL embarqué (installateur Inno Setup) déjà en place ; restent MSIX, conteneur Docker et application mobile / PWA pour le client.

Points de contact : tous les projets — le lot E relit en priorité les PR qui touchent au schéma.

### Ordre conseillé

1. Semaine 1 : **E-P1 (migrations + CI)** pendant que les autres lots écrivent leurs maquettes et leurs services Core sans toucher au schéma.
2. Ensuite, chaque lot avance en parallèle sur ses P1, puis P2.
3. Une **démo d'équipe** à chaque fin de semaine sur `main`.

## 5. Changer le schéma de la base

La base PostgreSQL contient les vraies données du pressing : **on ne supprime jamais le dossier `pgsql-data`**.
Le schéma est versionné par des **migrations EF Core** (`src/Pressing.Core/Data/Migrations`), appliquées au démarrage
de l'API.

**Interdit** : `ALTER TABLE` / `CREATE TABLE` en SQL brut dans `DatabaseInitializer` (c'est ce qui a mis la PR des
migrations en conflit le 27/11). **Toute** modification d'entité passe par une migration :

```powershell
dotnet tool restore                      # une fois : installe dotnet-ef (version figée dans dotnet-tools.json)
.\scripts\stop.ps1                        # l'outil compile l'API : rien ne doit tourner
dotnet tool run dotnet-ef migrations add NomExplicite --project src/Pressing.Core --startup-project src/Pressing.Api --output-dir Data/Migrations
```

1. **Annoncer** dans le canal de l'équipe « je crée la migration X » ; une seule migration en cours à la fois.
2. **Relire le fichier généré** : migration **non destructive** ; une colonne non nulle reçoit une vraie valeur par
   défaut (pour une énumération stockée en texte : son nom, ex. `"None"`, jamais `""`).
3. Si `main` a reçu une autre migration entre-temps : supprimer la sienne (`migrations remove`), se rebaser, la
   **régénérer**. On ne fusionne jamais deux `PressingDbContextModelSnapshot.cs` à la main.
4. Ajouter un test dans `tests/Pressing.Tests/Integration/MigrationTests.cs` si la migration touche des données existantes.
5. La tester sur une **base jetable** (`PRESSING_TEST_DB_CONNECTION` pour les tests, ou une base de développement
   dédiée) : ne jamais appliquer une migration non validée à la base du pressing, et faire une sauvegarde avant
   toute mise à jour en production.

## 6. Conventions de code

- C# moderne (`Nullable` activé, `async/await` partout, jamais de `.Result` / `.Wait()`).
- Noms de types et membres en anglais (comme l'existant), **textes visibles en français** avec accents.
- **Fichiers en UTF-8.** Sous Windows PowerShell 5, `Get-Content`/`Set-Content` sans `-Encoding utf8` corrompent les
  accents (« Ã© ») : avant chaque commit, `git diff` ne doit contenir ni « Ã » ni « â€ ».
- Montants en `decimal`, affichage via `Fmt.Money` ; dates via `Fmt.Date` / `Fmt.DateTime`.
- Desktop : un écran = un `UserControl` enregistré dans la navigation (voir `src/Pressing.Desktop/README-DESKTOP.md`) ; réutiliser les contrôles de `Ui/` (boutons, cartes, grilles) — pas de contrôle Windows gris non stylé.
- Web : réutiliser les variables et composants de `wwwroot/css/site.css` ; pas de nouvelle bibliothèque front sans accord de l'équipe ; accessibilité (labels, contrastes, focus visibles).
- Pas de code mort ni de `Console.WriteLine` de débogage dans les PR.

## 7. Définition de « terminé »

Une fonctionnalité est terminée quand :

- [ ] elle compile sans nouvel avertissement et `.\scripts\build.ps1 -Tests` passe ;
- [ ] la route est dans `docs/API.md` et dans `PressingApiClient` ;
- [ ] les droits sont vérifiés (un rôle non autorisé reçoit 403) ;
- [ ] les messages d'erreur sont clairs en français ;
- [ ] l'écran respecte le thème (Desktop sombre / Web ivoire et laiton) ;
- [ ] le README est mis à jour si l'utilisateur final voit la différence ;
- [ ] un membre d'un autre lot a relu et testé la PR.

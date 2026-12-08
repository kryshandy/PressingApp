# Pressing Éclat : architecture du projet

Vue d'ensemble pour comprendre **comment le logiciel est construit et comment ses parties communiquent**. Le détail
des routes est dans [API.md](API.md) ; les règles d'équipe dans [CONTRIBUTING.md](../CONTRIBUTING.md).

---

## 1. Vue d'ensemble

Pressing Éclat est un logiciel **installé chez le pressing** (pas un site hébergé) : un ordinateur sert de **serveur**,
les autres postes et les clients s'y connectent.

```mermaid
flowchart LR
    subgraph Pressing["Réseau du pressing"]
        D1["Desktop<br/>(poste serveur)"]
        D2["Desktop<br/>(postes de caisse)"]
        API["API REST<br/>:5180"]
        WEB["Site client<br/>:5181"]
        DB[("PostgreSQL<br/>service local")]
        IA["IA locale<br/>Whisper + LLM"]
    end
    Clients["Clients du pressing<br/>(navigateur)"]
    Pay["CamerPay · SasPay<br/>(Mobile Money)"]
    Msg["WhatsApp · SMTP"]

    D1 -- HTTP + JWT --> API
    D2 -- HTTP + JWT --> API
    WEB -- HTTP --> API
    API --> DB
    API --> IA
    Clients --> WEB
    API -- paiements --> Pay
    Pay -- webhooks via ngrok --> API
    API -- rappels --> Msg
```

**Règle d'or** : seule l'**API** touche la base de données. Le Desktop et le site sont des clients de l'API ; toute la
logique métier est donc au même endroit, testée une seule fois.

## 2. Les projets de la solution

| Projet | Rôle | Technologie |
| --- | --- | --- |
| `src/Pressing.Core` | **Le cœur** : entités et base (EF Core, PostgreSQL, migrations), DTO, services métier (commandes, paiements, caisse, rappels, licences, marque blanche…), PDF | .NET 10, EF Core, Npgsql, QuestPDF |
| `src/Pressing.Api` | **API REST** : routes, authentification JWT, autorisations par rôle, limitation de débit, contrôle de licence, webhooks | ASP.NET Core (minimal API) |
| `src/Pressing.Client` | Client HTTP typé de l'API, partagé par le Desktop et le site | HttpClient, System.Text.Json |
| `src/Pressing.Desktop` | Application du **personnel** : comptoir, atelier, caisse, administration ; en mode serveur, elle démarre l'API, le site et ngrok | Windows Forms (thème sombre maison) |
| `src/Pressing.Web` | **Site client** à l'enseigne du pressing : suivi, compte, paiement, avis | ASP.NET Core MVC |
| `tools/assistant` | Moteurs d'**IA locale** (llama.cpp + Whisper), modèles, scripts | PowerShell, binaires vérifiés |
| `tools/licence` | Outil **éditeur** : clés, émission, supervision des licences (jamais livré) | Console .NET |
| `tests/Pressing.Tests` | ≈ 850 tests unitaires et d'intégration (API en mémoire) | xUnit |
| `tests/Pressing.E2E` | Tests de bout en bout du site dans un vrai navigateur | Playwright (Chromium) |
| `installer/` | Setup à clé d'activation obligatoire | Inno Setup 6 |
| `marketing/` | Vitrine commerciale et brochure | HTML/CSS |

## 3. Le chemin d'une fonctionnalité

```
Core (entité → DTO → service) → Api (route + politique) → docs/API.md → Client (méthode) → Desktop / Web (écran) → tests
```

Exemple, « enregistrer une dépense » :
1. `Core/Entities/Expense.cs` (table), `Core/Dtos/ExpenseDtos.cs`, `Core/Services/ExpenseService.cs` (règles : pas de
   date future, caisse validée intouchable) ;
2. `Api/Endpoints/ExpenseEndpoints.cs` : `POST /api/expenses` (`StaffOnly`) ;
3. `Client/PressingApiClient.Expenses.cs` : `CreateExpenseAsync` ;
4. `Desktop/Views/ExpensesView.cs` et `Dialogs/ExpenseDialog.cs` ;
5. `tests/…/ExpenseApiTests.cs`.

## 4. Sécurité et droits

| Mécanisme | Où |
| --- | --- |
| Authentification par **jeton JWT** (personnel ou client), revérifié à chaque requête (compte désactivé = accès coupé) | `Api/Program.cs`, `TokenRevalidation` |
| Rôles : Caissier, Manager, Administrateur ; politiques `StaffOnly`, `ManagerOrAdmin`, `AdminOnly`, `ClientOnly` | chaque route de `Api/Endpoints` |
| Mots de passe hachés (PBKDF2), verrouillage après 5 échecs, **double authentification** des managers | `Core/Security`, `StaffAuthService` |
| Limitation de débit (connexions : 12/min/IP, `PRESSING_AUTH_RATE_LIMIT`) | `Api/Program.cs` |
| **Journal d'audit** de toutes les opérations sensibles | `AuditService` |
| Secrets uniquement dans le `.env` du serveur, jamais renvoyés par l'API | `IntegrationCatalog`, `.gitignore` |
| Site : cookie HttpOnly, anti-falsification, CSP stricte | `Web/Program.cs` |

## 5. Licence et clé d'activation

```mermaid
sequenceDiagram
    participant E as Éditeur (tools/licence)
    participant S as Setup
    participant X as PressingEclat.exe
    participant A as API du serveur
    E->>E: signe la licence (clé privée ECDSA P-256)
    E-->>S: clé d'activation (.lic)
    S->>X: --setup-code → code d'installation
    S->>X: --setup-licence (signature, échéance, ordinateur, révocation)
    X-->>S: code retour 0 = valide
    S->>S: copie l'application + licence.lic + .env
    A->>A: au démarrage : lit licence.lic, calcule l'état
    Note over A: essai · active · grâce · restreint
    A-->>A: 402 si module absent ou mode restreint
```

- **Format** : `PRESSING-ECLAT-LICENCE-1` + charge JSON + signature (base64url). Clé publique compilée dans
  `Core/Licensing/LicenseKeys.cs`.
- **États** (`LicenseEvaluator`) : essai, active (alerte à 30 jours), grâce (15 jours), restreint.
- **Contrôles** dans l'API : filtres `RequireLicenseFeature` (site client, paiements en ligne, WhatsApp, assistant) et
  `RequireLicenseOperational` (nouveaux dépôts, clients, import) → HTTP **402** ; quota de postes à la connexion.
- **Révocation** : `Core/Licensing/revocations.txt`, compilé dans chaque version.

## 6. Mode serveur, réseau et webhooks

- Au démarrage, le Desktop lit `poste.json` (écrit par le setup) : **serveur** (il lance l'API, le site et ngrok,
  puis se connecte à `127.0.0.1:5180`) ou **poste de caisse** (il se connecte à l'adresse IP du serveur).
- **ngrok** ouvre une adresse https publique temporaire : CamerPay et SasPay y envoient leurs **webhooks** (paiement
  confirmé). Sans webhook, l'API vérifie les paiements par relecture du statut (réconciliation).
- **Encaissement unique garanti** : un paiement en ligne n'est crédité qu'une fois, même si le webhook et la
  réconciliation arrivent ensemble.

## 7. Données et configuration

| Donnée | Stockage |
| --- | --- |
| Base (commandes, clients, paiements, paramètres, audit…) | PostgreSQL embarqué, service Windows `PressingEclatPostgres`, données dans `C:\ProgramData\PressingEclat\pgsql-data`, schéma versionné par migrations EF Core appliquées au démarrage |
| Sauvegardes quotidiennes vérifiées | archives `.dump` dans `PRESSING_BACKUP_PATH` (par défaut `C:\ProgramData\PressingEclat\Backups`, + copie optionnelle `BACKUP_COPY_PATH`) |
| Paramètres de la boutique (nom, couleurs, messages de rappel…) | table des paramètres (modifiables dans l'application) |
| Intégrations et secrets (paiements, SMTP, WhatsApp, ngrok) | `.env` du serveur (Paramètres → Intégrations) |
| Licence | `licence.lic` (dossier d'installation ou de données) |
| Logo de l'enseigne, photos des articles | dossiers `Branding` et `Photos` dans `PRESSING_DATA_DIR` |

## 8. Services en arrière-plan (dans l'API)

| Service | Rôle |
| --- | --- |
| E-mails | File d'envoi avec nouvelles tentatives (SMTP) |
| Rappels | Toutes les 15 minutes de 8 h à 20 h : commande prête, non récupérée (J3/J7/J14), solde, échéance ; consentement obligatoire |
| Réconciliation des paiements | Relit le statut des paiements en ligne en attente |
| Sauvegardes | Sauvegarde quotidienne vérifiée, rétention configurable |

## 9. IA locale (assistant vocal et commandes vocales)

- **Whisper** (parole → texte) et un **petit modèle de langage** (texte → brouillon de dépôt) tournent sur le serveur,
  **sans Internet** (`tools/assistant`, ports 8081/8082).
- Le Desktop enregistre le micro (F9), l'API transcrit, puis `VoiceCommands` reconnaît une **commande** (ouvrir un
  écran, chercher, ouvrir un ticket…) ; sinon la phrase devient un **dépôt dicté** que le caissier vérifie.

## 10. Qualité et livraison

| Étape | Outil |
| --- | --- |
| Encodage (accents, BOM des scripts PowerShell) | `scripts/check-encoding.ps1` |
| Compilation stricte (avertissement = erreur) | `dotnet build -warnaserror` |
| Tests unitaires et d'intégration | `tests/Pressing.Tests` |
| Tests de bout en bout du site | `tests/Pressing.E2E` (Chromium) |
| Autotest du Desktop (tous les écrans, captures) | `scripts/ci-selftest.ps1` |
| Intégration continue à chaque push et PR | `.github/workflows/ci.yml` (GitHub Actions) |
| Paquet, setup et zip | `scripts/publish.ps1 -Installeur` |

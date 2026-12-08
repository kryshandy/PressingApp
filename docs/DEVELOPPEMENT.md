# Développement — PostgreSQL, tests et migrations

Guide du poste de développement. Pour l'installation chez un client, voir
[GUIDE-LANCEMENT.md](GUIDE-LANCEMENT.md) ; pour l'architecture, [ARCHITECTURE.md](ARCHITECTURE.md).

Pressing Éclat n'utilise plus SQLite : l'API et les tests travaillent sur **PostgreSQL**. En production, le serveur est
embarqué dans l'installeur ; en développement, il faut simplement un serveur PostgreSQL 17 accessible.

---

## 1. Prérequis

| Outil | Version | Vérification |
| --- | --- | --- |
| Windows | 10 ou 11 | — |
| .NET SDK | 10 | `dotnet --list-sdks` |
| PostgreSQL | 17 | `psql --version` (ou binaires `pgsql\bin`) |
| PowerShell | 5.1 ou plus récent | `$PSVersionTable.PSVersion` |
| Git | — | `git --version` |

Le rôle utilisé par l'application a besoin du droit **CREATEDB** : au premier démarrage, l'API crée la base si elle
n'existe pas (`DatabaseInitializer.EnsureDatabaseExistsAsync`). Les tests créent et suppriment, eux aussi, leurs bases.

## 2. Démarrer un PostgreSQL local

### 2.1 Avec les binaires embarqués (comme en production)

Le dossier livré par `publish.ps1` contient `pgsql\bin`. Depuis la racine du projet (après publication, ou si vous
avez copié `pgsql\` à côté de `scripts\`), en **PowerShell administrateur** :

```powershell
.\scripts\init-postgres.ps1
```

Le script :

- initialise un cluster dans `C:\ProgramData\PressingEclat\pgsql-data` (`initdb`, UTF-8, SCRAM) ;
- l'enregistre comme service Windows `PressingEclatPostgres` (démarrage automatique, écoute `127.0.0.1`) ;
- choisit le premier port libre à partir de 5432 (ou reprend le port du cluster existant) ;
- crée la base `pressing` et le rôle `pressing` avec un mot de passe généré ;
- complète le `.env` : `PRESSING_DB_*`, `PRESSING_DATA_DIR`, `PRESSING_BACKUP_PATH`.

Pour arrêter et désenregistrer le service **sans effacer les données** :

```powershell
.\scripts\remove-postgres.ps1
```

### 2.2 Avec un PostgreSQL déjà installé

Créez un rôle et une base dédiés (adaptez le mot de passe) :

```powershell
psql -U postgres -c "CREATE ROLE pressing LOGIN PASSWORD 'changez-moi' CREATEDB;"
psql -U postgres -c "CREATE DATABASE pressing OWNER pressing ENCODING 'UTF8';"
```

Puis renseignez la connexion dans `.env` (modèle : `.env.example`) :

```ini
PRESSING_DB_HOST=127.0.0.1
PRESSING_DB_PORT=5432
PRESSING_DB_NAME=pressing
PRESSING_DB_USER=pressing
PRESSING_DB_PASSWORD=changez-moi
```

`PRESSING_DB_CONNECTION` (chaîne Npgsql complète) est prioritaire sur toutes les variables `PRESSING_DB_*`.
Si le serveur n'écoute pas sur `127.0.0.1`, adaptez `PRESSING_DB_HOST` ; l'API et les sauvegardes acceptent un serveur
distant, mais l'installeur, lui, ne déploie que le serveur local.

## 3. Lancer l'application

```powershell
copy .env.example .env
.\scripts\start.ps1            # compile puis démarre l'API, le site et le Desktop
.\scripts\stop.ps1             # arrête les applications (pas le service PostgreSQL)
```

`start.ps1` vérifie que PostgreSQL répond et affiche un avertissement explicite sinon. Au premier démarrage, l'API
applique les migrations, crée la base si nécessaire, puis insère les données de démonstration (`PRESSING_SEED_DEMO`).

## 4. Tests

### 4.1 Base de test

`tests/Pressing.Tests` et `tests/Pressing.E2E` créent **une base jetable par test** (préfixes `pressing_test_` et
`pressing_e2e_`), puis la suppriment. La connexion d'administration est lue dans `PRESSING_TEST_DB_CONNECTION` :

```powershell
$env:PRESSING_TEST_DB_CONNECTION = "Host=127.0.0.1;Port=5432;Database=postgres;Username=postgres;Password=postgres;Pooling=false"
$env:PRESSING_PG_BIN = "C:\Program Files\PostgreSQL\17\bin"
dotnet test tests/Pressing.Tests/Pressing.Tests.csproj -c Release
```

- `PRESSING_TEST_DB_CONNECTION` est une connexion à la base de maintenance `postgres` ; l'utilisateur doit pouvoir
  créer et supprimer des bases. Sans cette variable, les tests essaient `postgres/postgres` sur `127.0.0.1:5432`.
- `PRESSING_PG_BIN` indique le dossier de `pg_dump` / `pg_restore` pour les tests de sauvegarde. À défaut, les binaires
  sont cherchés dans `pgsql\bin`, `vendor\pgsql\bin`, le `PATH`, puis `C:\Program Files\PostgreSQL\*\bin`.
- Les tests s'exécutent en parallèle : ne réutilisez pas une base fixe et ne supprimez jamais une base inconnue.
- Nettoyage manuel éventuel : `SELECT datname FROM pg_database WHERE datname LIKE 'pressing_test_%' OR datname LIKE 'pressing_e2e_%';`

### 4.2 Autotest du Desktop et E2E

`scripts/ci-selftest.ps1` crée une base `pressing_ci_<guid>`, lance l'API et le Desktop en mode autonome, puis supprime
la base. Il accepte la connexion d'administration en paramètre :

```powershell
.\scripts\ci-selftest.ps1 -DbConnection "Host=127.0.0.1;Port=5432;Database=postgres;Username=postgres;Password=postgres"
```

Sans `-DbConnection`, le script lit `PRESSING_DB_CONNECTION`, `PRESSING_TEST_DB_CONNECTION`, puis le `.env`, puis les
variables `PRESSING_DB_*`. `psql` est cherché via `PRESSING_PG_BIN`, `pgsql\bin`, `vendor\pgsql\bin`, le `PATH` et
`C:\Program Files\PostgreSQL`.

Les tests Playwright (`tests/Pressing.E2E`) utilisent la même variable `PRESSING_TEST_DB_CONNECTION`.

### 4.3 Intégration continue

Les workflows GitHub Actions (`.github/workflows/ci.yml` et `release.yml`) démarrent le PostgreSQL préinstallé du runner
(`postgresql-x64-*`, utilisateur `postgres`), renseignent `PRESSING_TEST_DB_CONNECTION` et `PRESSING_PG_BIN`, puis
lancent la compilation et les tests. Aucun service externe n'est nécessaire pour une PR.

## 5. Migrations EF Core

Le schéma est versionné dans `src/Pressing.Core/Data/Migrations`. La migration initiale `InitialPostgres` est la
**baseline** : une base neuve est créée directement avec ce schéma, sans passer par SQLite.

```powershell
dotnet tool restore                      # une fois : installe dotnet-ef (version figée dans dotnet-tools.json)
.\scripts\stop.ps1                        # l'outil compile l'API : rien ne doit tourner
dotnet tool run dotnet-ef migrations add NomExplicite --project src/Pressing.Core --startup-project src/Pressing.Api --output-dir Data/Migrations
```

Règles :

1. Annoncer la migration dans le canal de l'équipe ; une seule migration en cours à la fois.
2. Relire le fichier généré : migration **non destructive**, valeur par défaut réelle pour toute colonne non nulle
   (énumération stockée en texte : son nom, jamais `""`).
3. Si `main` a reçu une autre migration entre-temps, supprimer la sienne (`migrations remove`), se rebaser, la
   régénérer. Ne jamais fusionner `PressingDbContextModelSnapshot.cs` à la main.
4. Ajouter ou adapter un test dans `tests/Pressing.Tests/Integration/MigrationTests.cs` si des données existantes sont
   concernées.
5. Valider sur une base jetable, jamais sur la base du pressing. En production, faire une sauvegarde avant la mise à jour :
   les migrations s'appliquent automatiquement au démarrage de l'API.

> Les tests utilisent `Database.MigrateAsync` sur une base neuve : si une migration casse, la suite entière échoue.
> C'est voulu — `main` doit toujours pouvoir créer une base de zéro.

## 6. Importer une ancienne base SQLite

L'import sert uniquement à reprendre les données d'une installation antérieure (SQLite). Il vit dans
`tools/Pressing.DbImport` : c'est le **seul** projet qui référence le provider SQLite.

```powershell
dotnet run --project tools/Pressing.DbImport -- --source "C:\Users\...\AppData\Local\Pressing\pressing.db" `
  --target "Host=127.0.0.1;Port=5432;Database=pressing;Username=pressing;Password=..."
```

- `--replace` vide d'abord les tables cibles (à réserver à une base de test ou après sauvegarde).
- Les identifiants sont conservés et les séquences PostgreSQL sont recalées après l'import.
- Conservez la base SQLite d'origine jusqu'à validation complète de l'application.

## 7. Publication et installeur

```powershell
.\scripts\publish.ps1 -WhatIf              # simulation complète
.\scripts\publish.ps1 -Installeur          # zip + setup Inno Setup (exige ISCC.exe)
.\scripts\publish.ps1 -SansPostgres        # livraison sans serveur embarqué (développement uniquement)
```

`publish.ps1` cherche PostgreSQL dans `-PostgresDir`, puis `vendor\pgsql`, puis `.cache\postgresql\pgsql`, et sinon
télécharge les binaires officiels 17.6 dans `.cache\postgresql\`. Seuls `bin`, `lib` et `share` sont livrés (~130 Mo).
Le setup est un installeur Inno Setup **administrateur** : sur le serveur, il installe PostgreSQL, l'enregistre comme
service, crée la base et écrit le `.env` ; un poste client n'installe pas PostgreSQL.

## 8. Dépannage

| Symptôme | Piste |
| --- | --- |
| `PostgreSQL ne répond pas sur 127.0.0.1:<port>` | `Get-Service PressingEclatPostgres`, ou `pg_isready -h 127.0.0.1 -p <port>` ; vérifier le pare-feu local |
| `password authentication failed` | mot de passe du `.env` différent de celui du rôle ; restaurer le `.env` d'origine ou réinitialiser le rôle avec `psql` |
| `database "pressing" does not exist` | le rôle n'a pas CREATEDB et la base n'a pas été créée : `createdb -O pressing pressing` |
| `port already in use` à l'installation | `init-postgres.ps1` choisit un autre port pour un **nouveau** cluster ; pour un cluster existant, arrêter le serveur qui occupe le port ou modifier `port` dans `postgresql.conf` |
| Tests bloqués sur la création de base | `PRESSING_TEST_DB_CONNECTION` doit viser la base `postgres`, avec un rôle autorisé à créer des bases |
| `pg_dump introuvable` | renseigner `PRESSING_PG_BIN` (dossier des binaires PostgreSQL) |
| Accents corrompus dans un script | `.\scripts\check-encoding.ps1` (les `.ps1` doivent commencer par un BOM UTF-8) |

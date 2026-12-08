# Pressing Éclat — logiciel de gestion de pressing (version 3.1.0)

Solution complète pour un pressing : **une application Desktop pour le personnel**, **un site web pour les clients**
et **une API** qui centralise les données. Tout fonctionne en local sur un poste Windows : l'installeur embarque et
configure lui-même le serveur PostgreSQL, aucun logiciel de base de données n'est à installer séparément.

| Application | Pour qui | Adresse |
| --- | --- | --- |
| **Pressing Desktop** (Windows Forms, thème sombre) | caissiers, managers, administrateur | application Windows |
| **Site client** (ASP.NET Core MVC) | clients du pressing | http://localhost:5181 |
| **API REST** (ASP.NET Core, JWT) | utilisée par le Desktop et le site | http://localhost:5180 |

Les trois partagent **la même base PostgreSQL** à travers l'API : un dépôt enregistré au comptoir est immédiatement visible par le client sur le site.

---

## Documentation

| Document | Pour qui | Contenu |
| --- | --- | --- |
| [docs/GUIDE-LANCEMENT.md](docs/GUIDE-LANCEMENT.md) | installateur, gérant du pressing | Setup, clé d'activation, postes, personnalisation, gestion de la licence, dépannage |
| [docs/GUIDE-UTILISATION.md](docs/GUIDE-UTILISATION.md) | personnel du pressing | Chaque écran, au quotidien |
| [docs/GUIDE-EDITEUR.md](docs/GUIDE-EDITEUR.md) | **créateur du logiciel uniquement** | Clés d'activation, vente, supervision, renouvellement, révocation, publication des versions |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | développeurs | Composants, flux, sécurité, licence, données |
| [docs/DEVELOPPEMENT.md](docs/DEVELOPPEMENT.md) | développeurs | PostgreSQL local, tests, migrations, import SQLite, publication |
| [docs/API.md](docs/API.md) | développeurs | Contrat de l'API |
| [CONTRIBUTING.md](CONTRIBUTING.md) | équipe | Règles de travail, Git, qualité |
| [docs/produit/](docs/produit/) | éditeur | Offre, éditions, tarifs, feuille de route |

## 1. Fonctionnalités de la version 3.1.0

> **Produit commercial** : offre, éditions et tarifs dans [docs/produit/PRODUIT-ET-LICENCE.md](docs/produit/PRODUIT-ET-LICENCE.md),
> couverture métier et feuille de route dans [docs/produit/FEUILLE-DE-ROUTE-METIER.md](docs/produit/FEUILLE-DE-ROUTE-METIER.md),
> vitrine commerciale et brochure PDF dans [marketing/](marketing/README.md).

### Nouveautés de la version commerciale
- **Licence et éditions** (Essentiel, Pro, Entreprise) : essai gratuit de 30 jours, activation hors ligne par une clé
  signée liée au serveur, quota de postes, mode restreint qui ne bloque jamais les commandes en cours
  (Paramètres → Licence ; émission des licences : `tools/licence`, réservé à l'éditeur).
- **Dépenses et résultat du mois** (Finances → Dépenses) ; les sorties de caisse sont déduites à la clôture du jour.
- **Import des clients depuis Excel/CSV** (Clients → Importer), avec simulation et détection des doublons.
- **Messages de rappel personnalisables** e-mail et WhatsApp (Paramètres → Messages de rappel), avec variables et aperçu.
- **Clé d'activation obligatoire à l'installation** : le setup affiche le code d'installation, vérifie la clé officielle
  (signature, échéance, ordinateur) avant de copier le moindre fichier, puis propose la **configuration avancée**
  (paiements CamerPay/SasPay, SMTP, WhatsApp) sur le serveur.
- **Intégrations configurables depuis l'application** (Paramètres → Intégrations, administrateur) : agrégateurs de
  paiement, e-mails, WhatsApp et tunnel, écrits dans le `.env` du serveur ; secrets jamais réaffichés ; redémarrage du
  serveur, WhatsApp et e-mail de test en un clic.
- **Marque blanche** : chaque pressing affiche son **logo**, ses **couleurs**, son nom et son slogan (Paramètres →
  Boutique → Identité visuelle) sur le Desktop, le site client, les reçus PDF et les tickets.
- **Supervision des licences par l'éditeur** (`tools/licence` : liste, statistiques, tableau de bord, renouvellement,
  révocation).
- **Commandes vocales** (F9 ou bouton micro) : « Ouvre les commandes », « Cherche Kamga », « Ouvre le ticket 42 »,
  « Nouvelle dépense »… ; toute autre phrase devient un dépôt dicté pré-rempli (édition Entreprise).


### Nouveautés de la priorité 1 (feuille de route métier)
- **Tarification au kilo** (Tarifs → modifier une catégorie → « Facturer au kilo ») : prix au kilo par service,
  poids minimum facturé, champ « Poids pesé » au nouveau dépôt ; la quantité compte les sacs. Kilos et prix au kilo
  sur le reçu PDF, le ticket thermique, les e-mails et le site.
- **Comptes entreprises** (Finances → Comptes entreprises, manager) : hôtels, restaurants, cliniques. Remise négociée
  appliquée automatiquement, dépôt « sur compte » retiré sans paiement, plafond d'encours, **facture mensuelle groupée**
  en PDF (FAC-AAAA-NNNN, échéance selon le délai du compte), règlement total ou partiel réparti sur les commandes,
  encours et factures échues. Rattachement d'un client : fiche client → « Compte entreprise ».
- **Porte-monnaie prépayé** (fiche client → Porte-monnaie) : recharge en espèces, Mobile Money, carte ou virement,
  bonus de recharge (manager), paiement d'une commande par le solde (mode « Porte-monnaie »), remboursement recrédité,
  retrait et ajustement (manager). Recharges comptées dans la clôture de caisse du jour.
- **Forfaits prépayés** (Administration → Forfaits prépayés) : carnets « N articles d'une catégorie et d'un service »
  avec validité ; vendus depuis le porte-monnaie du client et **déduits automatiquement au dépôt** (l'express reste
  dû), restitués si la commande est annulée. Le client voit son solde et ses forfaits dans son espace web.
- **Stock de consommables** (Finances → Stock) : détergents, cintres, housses… Achats (enregistrables en dépense,
  sortie de caisse comprise), consommations, inventaire, pertes ; alerte « Stock bas » au seuil, valeur du stock et
  jours restants estimés.
- **Équipe et objectifs** (Administration, manager) : par employé et par mois, dépôts, articles, chiffre d'affaires,
  encaissements, retraits, panier moyen ; objectifs mensuels (dépôts, CA) et avancement comparé au mois écoulé.
- **Rapport du soir** (Paramètres → Commandes) : bilan quotidien par e-mail au gérant (recette par mode, dépôts,
  retraits, impayés, dépenses, stock bas, livraisons), à l'heure choisie, une fois par jour.
- **Articles non réclamés** (Atelier → Vêtements non récupérés) : dernier avis au client (message ou avis noté),
  délais de garde configurables, sortie tracée (don, vente, destruction) et registre des sorties.
- **Assistant de mise en service** : à la première connexion de l'administrateur, cinq étapes (boutique, fiscalité,
  ajustement global des tarifs, imprimante, mot de passe) ; relançable depuis Paramètres → Boutique.
- **Factures normalisées** (détail d'une commande → Facture) : numérotation continue par année, NIU, RCCM, TVA
  ventilée HT / TTC et mentions légales (Paramètres → Boutique → Facturation).
- **SMS de secours** (Paramètres → Intégrations → SMS) : un rappel WhatsApp en échec, ou un client sans WhatsApp,
  part par SMS via la passerelle de votre agrégateur.
- **Collecte et livraison** (Quotidien → Collectes et livraisons) : zones et frais, livreurs, créneaux matin /
  après-midi / soir avec capacité, demandes du site client (Mon compte → Collecte à domicile) à confirmer,
  planification (livreur, ordre de passage), feuille de tournée PDF avec sommes à encaisser et signatures, preuve
  de remise ; une livraison terminée enregistre le retrait et l'encaissement (bouton « Livrer » sur une commande).

### Au comptoir (Desktop)
- **Connexion du personnel** avec 3 rôles : *Administrateur*, *Manager*, *Caissier* — le menu s'adapte au rôle.
- **Tableau de bord** : chiffre d'affaires du jour et du mois, commandes actives, prêtes, en retard, total des impayés, graphique des 7 derniers jours, répartition par statut, commandes récentes et prêtes à retirer, notifications.
- **Clients** : fiche complète (nom, prénom, téléphone, WhatsApp, e-mail, adresse, notes), recherche, historique des commandes et paiements, solde dû, points de fidélité, activation de l'**accès web** (mot de passe, e-mail de bienvenue).
- **Nouveau dépôt** : choix ou création rapide du client, plusieurs articles (catégorie × service : lavage, lavage + repassage, repassage, nettoyage à sec, détachage), quantités, prix repris de la grille tarifaire, **express** par article ou global, date de retrait prévue, retrait en boutique ou livraison, remise, code promo, points fidélité, **acompte** ; récapitulatif calculé en direct ; **ticket unique** `PRESS-AAAA-00000`.
- **Suivi des articles** : statut individuel *Déposé → En traitement → Prêt → Retiré* (couleurs bleu, orange, vert, gris) ; le statut de la commande se déduit de ses articles.
- **Paiements** en plusieurs fois (espèces, Mobile Money, carte, virement), solde calculé automatiquement.
- **Retraits** totaux ou **partiels** (choix des articles et quantités), avec encaissement du reste ; retrait refusé tant que le solde n'est pas réglé (paramétrable).
- **Photos des défauts** au dépôt (taches, accrocs) : ajout depuis le détail de commande (fichiers ou glisser-déposer, légende), visibles du client ; le reçu PDF en indique le nombre (§7.3).
- **Paiement en ligne** du solde par le client (Orange Money, MTN MoMo via CamerPay) : encaissement automatique, une seule fois (§6.7).
- **Reçu PDF** (A5, QR code) à imprimer ou envoyer par e-mail.
- **Caisse** : encaissements de la période par mode de paiement ; **clôture de caisse journalière** (« Z de caisse ») : fond de caisse, espèces comptées, écart calculé en direct (commentaire obligatoire en cas d'écart), validation par un Manager ou un Administrateur (la clôture validée n'est plus modifiable), historique et PDF. **Impayés** : liste et total des soldes.
- **Tarifs** : grille catégorie × service, supplément express, délai.
- **Annulation et remboursement** (Manager/Admin), avec remboursement par mode de paiement d'origine.
- **Administration** : promotions, rapports par période avec export CSV, gestion du personnel, paramètres de la boutique, configuration des e-mails, **sauvegarde vérifiée de la base**, journal d'audit.

### Pour les clients (site web)
- Accueil, **tarifs**, **suivi d'une commande** par ticket + téléphone (frise des étapes), contact.
- **Espace client** : tableau de bord (commandes en cours, articles prêts, solde, points), liste et détail des commandes, **téléchargement du reçu PDF**, profil, changement et réinitialisation du mot de passe, historique de fidélité.
- Site responsive (mobile → grand écran), accessible, sécurisé (cookie HttpOnly, anti-falsification, CSP).

### Sécurité et fiabilité
- Mots de passe hachés (PBKDF2), jetons JWT revérifiés à chaque requête (compte désactivé ou rôle changé = accès coupé).
- Un client ne voit **que ses propres** commandes et reçus.
- Limitation des tentatives de connexion par adresse IP ; **verrouillage d'un compte du personnel après 5 échecs
  consécutifs (15 minutes)**, déverrouillable par un administrateur (écran Personnel).
- **Double authentification (application Google/Microsoft Authenticator) pour les managers**, exigée par défaut ;
  l'administrateur peut ne plus l'exiger (Paramètres → Sécurité) ou la réinitialiser pour un manager (écran Personnel).
- Mots de passe du personnel : 8 caractères minimum, avec au moins une lettre et un chiffre.
- **Enquête de satisfaction** : 2 h après le retrait complet, un client consentant reçoit un lien vers la page `/avis`
  du site (note de 1 à 5 et commentaire) ; les avis et la moyenne sont dans l'écran Rappels et sur le tableau de bord.
- Journal d'audit de toutes les opérations sensibles.
- **plus de 450 tests automatisés** (calculs, paiements, retraits, droits, portail, suivi, reprise après panne de l'API,
  migrations, rappels, désinscription, assistant vocal).

---

## 2. Prérequis

| Outil | Version | Vérifier |
| --- | --- | --- |
| Windows | 10 ou 11 (le Desktop est une application Windows Forms) | — |
| [.NET SDK](https://dotnet.microsoft.com/download) | **10 ou plus récent** (le runtime *Windows Desktop* est inclus) | `dotnet --list-sdks` |
| PowerShell | celui de Windows suffit | — |
| Git | pour cloner et contribuer | `git --version` |

Aucune base externe à installer : l'installeur déploie PostgreSQL localement (binaires officiels embarqués), l'enregistre
comme service Windows et crée la base. Les migrations EF Core s'appliquent automatiquement au premier démarrage de l'API.

Si PowerShell refuse de lancer les scripts (« l'exécution de scripts est désactivée »), autorisez-les pour votre
seul compte, une fois pour toutes :

```powershell
Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
```

## 3. Lancer les applications

### 3.1 Premier lancement (poste de développement ou de démonstration)

```powershell
git clone https://github.com/kryshandy/PressingApp.git
cd PressingApp
copy .env.example .env          # facultatif : start.ps1 le crée s'il manque
.\scripts\build.ps1 -Tests      # restaure, compile et lance les tests (doit finir par « Compilation terminée »)
.\scripts\start.ps1             # démarre l'API, puis le site, puis le Desktop
```

`start.ps1` attend que l'API réponde sur `http://localhost:5180/api/health` avant de lancer le site et le Desktop.
Les trois applications partagent la même base, créée automatiquement au premier démarrage de l'API
(catalogue, tarifs, comptes et, par défaut, données de démonstration).

> **Poste de développement** : un serveur PostgreSQL doit être accessible. Indiquez sa connexion dans `.env`
> (`PRESSING_DB_CONNECTION=Host=127.0.0.1;Port=5432;Database=pressing;Username=pressing;Password=...`) ou utilisez
> les binaires embarqués du dossier livré (`pgsql\bin`) avec [`scripts/init-postgres.ps1`](scripts/init-postgres.ps1),
> à lancer **en administrateur**. Les tests, eux, créent leurs propres bases jetables : renseignez
> `PRESSING_TEST_DB_CONNECTION` (voir [CONTRIBUTING.md](CONTRIBUTING.md) §5).

| Application | Adresse | Comment l'ouvrir |
| --- | --- | --- |
| API | http://localhost:5180 | utilisée par les deux autres ; santé : `/api/health`, contrat : `/openapi/v1.json` |
| Site client | http://localhost:5181 | dans un navigateur |
| Desktop | — | s'ouvre tout seul sur l'écran de connexion |

### 3.2 Au quotidien

| Besoin | Commande |
| --- | --- |
| Tout démarrer (recompile d'abord) | `.\scripts\start.ps1` |
| Démarrer sans recompiler (plus rapide) | `.\scripts\start.ps1 -SansBuild` |
| API et site seulement (serveur, ou Desktop lancé ailleurs) | `.\scripts\start.ps1 -SansDesktop` |
| Tout arrêter | `.\scripts\stop.ps1` |
| Voir les journaux | dossier `logs\` (`api.log`, `api.err.log`, `web.log`, `web.err.log`) |

**Toujours lancer `stop.ps1` avant de recompiler** : une API ou un Desktop encore ouvert verrouille les fichiers
de `bin\` et la compilation échoue avec « le fichier est verrouillé par Pressing.Api ».

### 3.3 Lancement manuel, projet par projet (débogage)

Dans trois terminaux, **dans cet ordre** (l'API d'abord) :

```powershell
dotnet run --project src/Pressing.Api      # http://localhost:5180
dotnet run --project src/Pressing.Web      # http://localhost:5181
dotnet run --project src/Pressing.Desktop
```

Chaque application lit le fichier `.env` en remontant depuis son dossier : lancées depuis le dépôt, elles trouvent
toutes le même `.env` à la racine.

## 4. Comptes de démonstration

Créés automatiquement **au premier démarrage** de l'API (une base déjà créée garde ses comptes) :

| Rôle | Identifiant | Mot de passe |
| --- | --- | --- |
| Administrateur | `admin` | `Admin@2026!` (variables `PRESSING_ADMIN_USERNAME` / `PRESSING_ADMIN_PASSWORD`) |
| Manager | `manager` | `Manager@2026!` (à la première connexion, le Desktop demande d'activer la double authentification) |
| Caissier | `caisse` | `Caisse@2026!` |
| Clients démo (site web) | leur téléphone ou e-mail (voir l'écran Clients) | `Client@2026!` |

Les données de démonstration (clients, commandes, paiements, comptes manager et caissier) se désactivent avec
`PRESSING_SEED_DEMO=false`, **avant** le premier démarrage. En production, voir la section 6.

## 5. Parcours type au comptoir

1. **Nouveau dépôt** (F2) → rechercher le client ou « Nouveau client ».
2. Ajouter les articles (catégorie, service, quantité, express), saisir l'acompte → **Valider le dépôt**.
3. Le ticket s'affiche en grand → **Reçu PDF** / **Envoyer par e-mail**.
4. En atelier : dans **Commandes**, ouvrir la commande et passer les articles *En traitement* puis *Prêt*
   (le client reçoit l'e-mail « commande prête » si les e-mails sont configurés).
5. Au retour du client : **Retraits** → saisir/scanner le ticket → cocher les articles → encaisser le reste → valider.
6. En fin de journée : **Caisse** pour le total par mode de paiement, **Impayés** pour les relances.

## 6. Configuration pour un lancement complet

Tout fonctionne **sans rien configurer** sur un seul poste : e-mails simulés (visibles dans Paramètres → E-mails),
données de démonstration, adresses `localhost`. Pour un vrai pressing, faites la liste ci-dessous **dans l'ordre**.

### 6.1 Liste de mise en service

| # | Quoi | Où | Pourquoi |
| --- | --- | --- | --- |
| 1 | Choisir l'emplacement des sauvegardes | `.env` : `PRESSING_BACKUP_PATH` (autre disque ou clé USB). Les données PostgreSQL restent dans `C:\ProgramData\PressingEclat\pgsql-data` | une panne de disque ne doit pas emporter la base et ses sauvegardes |
| 2 | Désactiver la démonstration | `.env` : `PRESSING_SEED_DEMO=false` | pas de faux clients ni de comptes `manager` / `caisse` connus de tous |
| 3 | Mot de passe administrateur | `.env` : `PRESSING_ADMIN_PASSWORD` (long et unique) | lu **une seule fois**, à la création de la base |
| 4 | Mode production | `.env` : `ASPNETCORE_ENVIRONMENT=Production` | page d'erreur publique et HSTS sur le site |
| 5 | Premier démarrage | `.\scripts\start.ps1` puis connexion `admin` | la base, la clé `jwt.key` et le compte admin sont créés |
| 6 | Infos de la boutique | Desktop → **Paramètres → Boutique** (nom, adresse, téléphone, WhatsApp, e-mail, horaires) | elles apparaissent sur les reçus, les e-mails et le site |
| 7 | Tarifs et catégories | Desktop → **Tarifs** | le catalogue de départ est un exemple : ajustez prix, express et délais |
| 8 | Comptes du personnel | Desktop → **Personnel** (un compte par personne, rôle Caissier par défaut) | chaque action est tracée au nom de son auteur dans l'audit |
| 9 | E-mails réels | `.env` (voir 6.3), puis Desktop → **Paramètres → E-mails → e-mail de test** | confirmation de dépôt, « commande prête », reçus, mot de passe oublié |
| 10 | Adresse publique du site | `.env` : `PRESSING_WEB_URL` | les liens des e-mails (suivi, réinitialisation) doivent ouvrir le vrai site |
| 11 | Autres postes du comptoir | voir 6.4 | plusieurs caisses sur la même base |
| 12 | Première sauvegarde | Desktop → **Paramètres → Sauvegardes → Sauvegarder maintenant** | vérifier que le dossier de sauvegarde fonctionne |

Après toute modification du `.env` : `.\scripts\stop.ps1` puis `.\scripts\start.ps1 -SansBuild`.

### 6.2 Variables du `.env`

Toutes les variables sont documentées dans [`.env.example`](.env.example). Le fichier `.env` n'est **jamais** versionné.

| Variable | Rôle | Défaut |
| --- | --- | --- |
| `PRESSING_DB_CONNECTION` | chaîne de connexion PostgreSQL complète : remplace toutes les variables `PRESSING_DB_*` | vide (connexion construite ci-dessous) |
| `PRESSING_DB_HOST` / `PRESSING_DB_PORT` / `PRESSING_DB_NAME` / `PRESSING_DB_USER` / `PRESSING_DB_PASSWORD` | connexion PostgreSQL, écrite par l'installeur et `init-postgres.ps1` | `127.0.0.1` / port choisi à l'installation / `pressing` / `pressing` / généré |
| `PRESSING_DATA_DIR` | dossier local de l'application (`jwt.key`, clés de protection, `Photos`, `Branding`, licence) | `%LOCALAPPDATA%\Pressing` ; `C:\ProgramData\PressingEclat` sur un serveur en service Windows |
| `PRESSING_BACKUP_PATH` | dossier des sauvegardes (archives `.dump`) | `Backups` dans `PRESSING_DATA_DIR` |
| `PRESSING_API_URL` | **adresse d'écoute** de l'API (serveur uniquement) | `http://0.0.0.0:5180` |
| `PRESSING_PUBLIC_API_URL` | **adresse publique** de l'API utilisée par le Desktop et le site | `http://localhost:5180` |
| `PRESSING_PUBLIC_WEBHOOK_URL` | adresse publique des **webhooks** (CamerPay, SasPay) ; remplace `PRESSING_PUBLIC_API_URL` pour ces adresses seulement. Posée automatiquement par le Desktop (mode serveur) avec l'adresse ngrok | vide |
| `NGROK_ENABLED` / `NGROK_AUTHTOKEN` | le Desktop (mode serveur) démarre ngrok et en lit l'adresse publique ; jeton : `ngrok config add-authtoken` ou cette variable | `false` / vide |
| `PRESSING_WEB_URL` | adresse publique du site (liens dans les e-mails) | `http://localhost:5181` |
| `PRESSING_ADMIN_USERNAME` / `PRESSING_ADMIN_PASSWORD` | compte administrateur initial | `admin` / `Admin@2026!` |
| `PRESSING_SEED_DEMO` | données de démonstration | `true` |
| `PRESSING_JWT_KEY` | clé de signature des jetons | vide : générée dans `jwt.key` (dans `PRESSING_DATA_DIR`) |
| `EMAIL_PROVIDER` | `auto`, `resend`, `smtp` ou `simulated` | `auto` |
| `RESEND_*` ou `SMTP_*` | envoi réel des e-mails | vide |
| `EMAIL_BACKGROUND_ENABLED` | traitement automatique de la file d'e-mails | `true` |
| `REMINDERS_ENABLED` | rappels automatiques (WhatsApp / e-mail) aux clients consentants | `true` |
| `BACKUP_SCHEDULE_ENABLED` / `BACKUP_HOUR` / `BACKUP_RETENTION_DAYS` / `BACKUP_COPY_PATH` | sauvegardes automatiques quotidiennes (voir 7.1) | `true` / `22` / `30` / vide |
| `WHATSAPP_PROVIDER` | `simulated` ou `meta` | `simulated` |
| `WHATSAPP_ACCESS_TOKEN` / `WHATSAPP_PHONE_NUMBER_ID` | accès à l'API WhatsApp Business Cloud (Meta) | vide |
| `WHATSAPP_WEBHOOK_VERIFY_TOKEN` / `WHATSAPP_APP_SECRET` | webhook Meta (réponse « STOP ») | vide |
| `PRESSING_TRUSTED_PROXIES` | IP des proxys de confiance (reverse proxy) | vide |

`PRESSING_API_URL` et `PRESSING_PUBLIC_API_URL` sont **différents** : le premier dit à l'API sur quelle adresse
elle écoute (`0.0.0.0:5180` derrière un proxy) ; le second dit aux clients quelle adresse appeler
(`https://api.exemple.local` si un reverse proxy termine TLS). En local, les deux valeurs par défaut pointent vers
`localhost:5180`. Les en-têtes `X-Forwarded-For` / `X-Forwarded-Proto` ne sont acceptés que depuis la boucle locale
ou les IP listées dans `PRESSING_TRUSTED_PROXIES` ; `X-Real-IP` n'est pas utilisé.

La clé JWT générée (`jwt.key`, dans `PRESSING_DATA_DIR`) est ignorée par Git ; ne la copiez pas sur un autre poste
(chaque serveur doit avoir la sienne).

### 6.3 Activer les vrais e-mails

Avec `EMAIL_PROVIDER=auto`, l'API choisit Resend si `RESEND_API_KEY` est rempli, sinon SMTP si `SMTP_HOST` est rempli,
sinon le mode simulé (rien ne part, tout est journalisé).

**Option A — Resend** (le plus simple) : créez une clé sur resend.com, puis :

```
RESEND_API_KEY=re_xxxxxxxx
RESEND_FROM_EMAIL=contact@votre-domaine.com
RESEND_FROM_NAME=Pressing Éclat
```

L'expéditeur de test `onboarding@resend.dev` n'envoie qu'à l'adresse du compte Resend : pour écrire aux clients,
vérifiez votre domaine dans Resend et utilisez une adresse de ce domaine.

**Option B — SMTP avec un mot de passe d'application** (Gmail, Outlook, OVH…). Exemple Gmail (la validation en
deux étapes doit être active sur le compte pour créer un mot de passe d'application) :

```
SMTP_HOST=smtp.gmail.com
SMTP_PORT=587
SMTP_USE_SSL=true
SMTP_USER=votre.adresse@gmail.com
SMTP_APP_PASSWORD=xxxx xxxx xxxx xxxx
```

Vérifiez ensuite dans Desktop → **Paramètres → E-mails** : envoyez un e-mail de test et cochez les envois
automatiques voulus (confirmation, commande prête, reçu).

### 6.4 Plusieurs postes au comptoir

1. Choisissez un poste « serveur » toujours allumé : il lance l'API et le site (`.\scripts\start.ps1 -SansDesktop`)
   et garde la base sur **son disque local**.
2. Sur ce serveur, ouvrez le port de l'API au réseau privé (PowerShell **administrateur**) ; ajoutez 5181 si des
   clients consultent le site depuis le Wi-Fi de la boutique :

   ```powershell
   New-NetFirewallRule -DisplayName "Pressing API" -Direction Inbound -Protocol TCP -LocalPort 5180 -Action Allow -Profile Private
   ```

3. Sur chaque autre poste : installez `PressingEclat.exe` (setup ou copie, voir §11) ; au premier lancement, choisissez
   **« Se connecter au serveur »**, saisissez l'adresse IP et le port (5180) puis « Tester la connexion ». Un poste
   client n'a **jamais** besoin de `.env`. (Ancienne méthode, toujours valable et prioritaire :
   `PRESSING_PUBLIC_API_URL=http://<ip-du-serveur>:5180` dans un `.env` à côté de l'exe.)
4. Ne partagez **jamais** le fichier `.db` par le réseau : tous les postes passent par l'API.

### 6.5 Rappels WhatsApp et e-mail

- **Consentement d'abord** : un client ne reçoit des rappels que si sa fiche (Desktop → Clients → modifier) indique un
  **canal de rappel** (WhatsApp ou e-mail). Ce choix est daté ; « Aucun rappel » date la révocation.
- **Quels rappels** (toutes les 15 min, entre 8 h et 20 h) : commande prête (WhatsApp), commande non retirée à J+3,
  J+7 puis J+14 (un seul palier à la fois), solde restant quand la commande attend son retrait, veille de l'échéance.
  Chaque rappel ne part qu'une fois par commande.
- **SMS de secours** (`SMS_PROVIDER=http`, `SMS_API_URL`, `SMS_API_KEY`, `SMS_SENDER`) : un rappel WhatsApp en échec,
  ou un client sans numéro WhatsApp, reçoit le même texte par SMS. La passerelle reçoit un POST JSON
  `{ to, from, text }` (clé en Bearer), format accepté par la plupart des agrégateurs ; `simulated` pour essayer.
- **E-mail** : utilise la configuration de la section 6.3 ; chaque e-mail contient un lien vers la page
  `/desabonnement` du site (`PRESSING_WEB_URL` doit donc être l'adresse publique du site).
- **Choix du client** : depuis son profil du site (**Mon compte → Mon profil**, canal « Aucun rappel / WhatsApp / E-mail »
  avec case de consentement obligatoire) ou depuis sa fiche dans le Desktop.
- **Écran Rappels** (Desktop, Manager/Admin) : journal des envois (ticket, client, type, canal, résultat ; filtres par
  type, canal et période) et bouton **Relancer le client**, qui envoie une relance manuelle. Elle est refusée si le client
  n'a pas consenti, et journalisée et auditée.
- **WhatsApp par GREEN-API (le plus rapide pour une démonstration)** : `WHATSAPP_PROVIDER=greenapi`. Un compte WhatsApp
  ordinaire (de préférence un numéro **dédié** au pressing) est relié par QR code dans https://console.green-api.com,
  sans validation Meta ni modèles approuvés. Recopiez dans le `.env` les valeurs de la page de l'instance :
  `GREENAPI_API_URL` (apiUrl), `GREENAPI_ID_INSTANCE` (idInstance), `GREENAPI_API_TOKEN` (apiTokenInstance, secret).
  Les numéros des clients saisis sans indicatif reçoivent `WHATSAPP_DEFAULT_COUNTRY_CODE` (237 par défaut).
  **Limites** : le plan gratuit « Developer » ne permet d'écrire qu'à **3 contacts par mois** (au-delà, le rappel est
  journalisé en échec « limite GREEN-API atteinte ») ; c'est un service non officiel de WhatsApp : pour un vrai
  pressing avec beaucoup de clients, préférez l'API officielle `meta` ci-dessous ou un plan payant, et n'envoyez que des
  rappels à des clients consentants (risque de blocage du numéro en cas d'envois massifs). Vérification :
  l'état de l'instance doit être « authorized » dans la console GREEN-API.
- **WhatsApp** : par défaut `WHATSAPP_PROVIDER=simulated` (rien ne part, tout est journalisé). Avec `meta`, renseignez
  `WHATSAPP_ACCESS_TOKEN` et `WHATSAPP_PHONE_NUMBER_ID` (Meta for Developers → WhatsApp). En dehors des 24 h qui suivent
  un message du client, Meta n'accepte que des **modèles de messages approuvés** : configurez-les comme ci-dessous.
  Sans nom de modèle pour un type de rappel, ce rappel part en texte libre (réservé aux tests).

  **Créer les modèles WhatsApp** (WhatsApp Manager → *Modèles de messages* → *Créer un modèle*) : catégorie
  **Utilitaire**, langue **Français** (code `fr`, ou `fr_FR` selon votre choix : le reporter dans
  `WHATSAPP_TEMPLATE_LANGUAGE`), type de contenu *Texte*. Créez un modèle par type de rappel ; les variables du corps
  sont fournies dans cet ordre, `{{1}}` = prénom et `{{2}}` = numéro de ticket :

  | Variable `.env` | Type de rappel | `{{3}}` | Exemple de corps |
  | --- | --- | --- | --- |
  | `WHATSAPP_TEMPLATE_READY` | commande prête | (aucune) | « Bonjour {{1}}, votre commande {{2}} est prête. Vous pouvez venir la récupérer. » |
  | `WHATSAPP_TEMPLATE_UNCOLLECTED` | non retirée (J+3, J+7, J+14) | nombre de jours (3, 7 ou 14) | « Bonjour {{1}}, votre commande {{2}} attend d'être récupérée depuis {{3}} jours. » |
  | `WHATSAPP_TEMPLATE_BALANCE` | solde impayé | montant (ex. « 3 500 FCFA ») | « Bonjour {{1}}, le solde restant de votre commande {{2}} est de {{3}}. » |
  | `WHATSAPP_TEMPLATE_DUE` | veille de l'échéance | date jj/MM/aaaa | « Bonjour {{1}}, votre commande {{2}} a une échéance prévue le {{3}}. » |

  Mettez dans `.env` le **nom** exact du modèle (minuscules, chiffres et `_`, ex. `rappel_solde`), une fois le modèle au
  statut *Approuvé* (quelques minutes à quelques heures chez Meta), puis redémarrez l'API. Un modèle qui n'a pas le
  bon nombre de variables est refusé par Meta : l'envoi est alors journalisé en échec dans l'écran Rappels. La relance
  manuelle part toujours en texte libre : elle n'aboutit que si le client a écrit au pressing dans les 24 dernières heures.
- **Enquête de satisfaction** : mêmes règles de consentement, de plage horaire (8 h – 20 h) et de journal. Une demande part
  une seule fois par commande, 2 h après le retrait complet, avec un lien `PRESSING_WEB_URL/avis?token=…` valable 14 jours.
  Pour WhatsApp, créez un modèle « avis » (`{{1}}` prénom, `{{2}}` ticket, `{{3}}` lien) et renseignez
  `WHATSAPP_TEMPLATE_FEEDBACK`. Le Desktop (Manager/Admin) montre la note moyenne des 30 jours sur le tableau de bord
  et la liste des avis dans l'écran Rappels (bouton « Avis clients »).
- **Double authentification** : sauvegardez le dossier `dataprotection-keys` (dans `PRESSING_DATA_DIR`) avec la base ; sans lui, les
  secrets enregistrés sont illisibles et un administrateur doit réinitialiser la 2FA des managers concernés.
- Pour tout couper : `REMINDERS_ENABLED=false`.

Pas encore disponibles (v3 en cours, voir `docs/Bilan-integration-et-attentes.pdf`) : l'assistant vocal IA, les
étiquettes QR, le ticket thermique et la clôture de caisse. Le paiement en ligne est décrit en 6.7.

### 6.6 Dépannage

| Symptôme | Cause probable et solution |
| --- | --- |
| « L'API ne répond pas encore » au démarrage | lire `logs\api.err.log` ; port 5180 déjà pris (`.\scripts\stop.ps1`, ou `Get-NetTCPConnection -LocalPort 5180`) |
| Compilation : fichier verrouillé par `Pressing.Api` ou `Pressing.Desktop` | une instance tourne encore : `.\scripts\stop.ps1` puis recompiler |
| Voyant rouge sous « Vérification du serveur » sur l'écran de connexion du Desktop | l'API est arrêtée, ou `PRESSING_PUBLIC_API_URL` pointe ailleurs (poste distant : pare-feu du serveur, 6.4) |
| Le site affiche « service momentanément indisponible » | l'API est arrêtée : relancer `start.ps1` ; les formulaires saisis sont conservés |
| Les e-mails restent « simulés » | aucune clé Resend ni hôte SMTP dans `.env`, ou API non redémarrée après la modification |
| Le mot de passe admin du `.env` ne marche pas | la base existait déjà : le mot de passe n'est lu qu'à sa création ; changez-le dans Desktop → **Mon compte** |
| `dotnet` introuvable ou « SDK not found » | installer le .NET SDK 10+ puis rouvrir le terminal |

### 6.7 Paiement en ligne CamerPay (Orange Money, MTN MoMo)

Un client peut payer le **solde** d'une commande depuis son espace (bouton « Payer le solde en ligne », page
`/compte/commandes/<n>`). Le paiement est traité par l'agrégateur **CamerPay** ; Pressing Éclat ne voit jamais de numéro de carte
ni de code secret. Quand CamerPay confirme, un paiement **Mobile Money** normal apparaît dans la commande (caisse, reçu,
points de fidélité), encaissé « Paiement en ligne », **une seule fois** même si l'information arrive plusieurs fois.

**Configuration** (fichier `.env`, redémarrer l'API ensuite ; toutes les variables sont dans `.env.example`) :

| Variable | Rôle |
| --- | --- |
| `PAYMENT_PROVIDER` | `simulated` (défaut : démonstration, aucun argent) ou `camerpay` |
| `CAMERPAY_BASE_URL` | `https://camerpay.biz/api` (le suffixe `/api` est ajouté s'il manque) |
| `CAMERPAY_API_TOKEN` | jeton d'API du compte marchand (**sandbox** pour les essais). Jamais dans Git |
| `CAMERPAY_WEBHOOK_SECRET` | secret HMAC du webhook (tableau de bord CamerPay). Sans lui, le webhook est refusé (503) |
| `CAMERPAY_CURRENCY` | `XAF` |
| `CAMERPAY_INVOICE_PREFIX` | préfixe facultatif des identifiants de facture si plusieurs bases partagent le compte |
| `ONLINE_PAYMENT_RECONCILE_ENABLED` | `true` (défaut) : relecture automatique toutes les 2 min |
| `PAYMENT_SIMULATION_ENABLED` | `true` autorise `simulated` hors développement (démonstration) ; jamais en production |

Le bouton n'apparaît que si le paiement en ligne est utilisable : `camerpay` avec un jeton, ou `simulated` en développement.
En mode `simulated`, la page de retour confirme tout de suite le paiement (« mode démonstration »).

**Deux façons de savoir qu'un paiement est confirmé** (le Desktop et le site affichent le même résultat) :

1. **Relecture du statut** (sans rien exposer sur Internet, suffisante en local) : à l'arrivée du client sur la page de retour,
   toutes les 2 minutes en tâche de fond (paiements en attente de moins de 24 h) et à la demande avec le bouton
   **Vérifier le paiement en ligne** du détail de commande (Desktop).
2. **Webhook** (confirmation immédiate) : CamerPay appelle `POST <PRESSING_PUBLIC_API_URL>/api/public/payments/camerpay/webhook`.
   Cela exige une adresse **publique en https** (reverse proxy du serveur, ou tunnel `cloudflared` / `ngrok` en essai). Dans le
   tableau de bord CamerPay, générez le **secret HMAC** et copiez-le dans `CAMERPAY_WEBHOOK_SECRET`. Chaque appel est signé :
   HMAC-SHA256 hexadécimal minuscule de `uuid|invoice_id|status|amount` ; l'API compare à temps constant, refuse (401) toute
   signature fausse et répond `200 OK` immédiatement quand elle est valide. Un même événement rejoué ne crée jamais un
   deuxième paiement.

**Adresses envoyées à CamerPay** : retour du client `PRESSING_WEB_URL/compte/paiements/<n>/retour` et webhook
`PRESSING_PUBLIC_API_URL/api/public/payments/camerpay/webhook`. Vérifié en sandbox le 28/11/2026 : CamerPay **accepte**
des adresses `http://localhost…` à la création du paiement (aucun refus 422) ; seuls le retour automatique du navigateur et le
webhook ne peuvent pas atteindre un poste local. Si votre compte les refuse (message « merci de fournir des adresses https
publiques » dans le site), lancez un tunnel et mettez son adresse dans `PRESSING_WEB_URL` et `PRESSING_PUBLIC_API_URL`.

**Cas particuliers gérés** : un paiement « échec » puis « confirmé » (reprise côté opérateur) est encaissé une fois ; un montant
reçu inférieur au montant demandé n'est **pas** encaissé (statut « Montant insuffisant » et alerte au personnel) ; un paiement
reçu alors que la commande a été soldée autrement n'est pas encaissé une seconde fois (alerte « à rembourser ») ; un paiement
remboursé chez CamerPay déclenche une alerte (le remboursement en caisse reste manuel). Montants Orange/MTN : 100 à 1 000 000 XAF.

**Essai en sandbox** : la page de simulation de CamerPay (`/sandbox/simulate/…`) est protégée par une vérification de
navigateur de l'hébergeur qui bloque les navigateurs automatisés : le scénario de bout en bout
(`tests/Pressing.E2E/CamerPaySandboxTests.cs`, uniquement si `CAMERPAY_API_TOKEN` est défini, jamais en CI) s'arrête alors après
la création du paiement ; avec `SANDBOX_HANDOFF_DIR`, il dépose l'adresse à ouvrir dans un navigateur ordinaire, où l'on clique
« Simuler un paiement réussi » ou « Simuler un échec », puis il vérifie l'encaissement unique.

### 6.8 Paiement en ligne SasPay, lien SasPay et QR code

**Plusieurs fournisseurs à la fois.** `PAYMENT_PROVIDERS=camerpay,saspay,saspay-link` (liste séparée par des virgules, le premier est
le fournisseur par défaut) remplace `PAYMENT_PROVIDER`, qui garde son comportement quand il est seul. Un fournisseur n'est proposé que
si ses identifiants sont renseignés. Sur le site, si plusieurs fournisseurs sont actifs, « Payer le solde en ligne » propose le choix
(« CamerPay — Orange Money / MTN », « SasPay — Mobile Money / carte », « Lien SasPay ») ; avec un seul fournisseur, rien ne change.
Le fournisseur est mémorisé sur chaque paiement (colonne `Provider`, migration `PaiementMultiFournisseurs`, « camerpay » pour les
paiements existants) ; la relecture et le webhook sont routés par fournisseur ; l'encaissement reste **unique** quel que soit le fournisseur.

**SasPay (checkout hébergé)** — documentation officielle : <https://docs.saspay.me>. L'API crée une session
(`POST /checkout-sessions/`, pays `CM`, devise `XAF`), le client paie sur la page `checkout_url`, puis l'application relit
`GET /checkout-sessions/{id}/status/` et confirme avec `GET /payments/{id}/verify/` (statut `SUCCESS`) avant d'encaisser.
Réponses lues avec ou sans l'enveloppe `{"success", "data"}`.

1. **Créer un compte SasPay SANDBOX séparé** : sur <https://app.saspay.me>, ouvrez le sélecteur **Sandbox / Live** (en haut du
   tableau de bord) et créez/ouvrez le compte **Sandbox** ; il a ses propres clés (`sk_test_…`), distinctes du compte Live
   (`sk_live_…`). En sandbox, le dernier chiffre du numéro de téléphone décide du résultat : 0 succès, 1 échec, 2 solde insuffisant,
   9 en attente (<https://docs.saspay.me/sandbox>). Aucun argent réel n'est débité.
2. Renseigner le `.env` : `SASPAY_ENVIRONMENT=sandbox`, `SASPAY_API_KEY=` (clé du compte sandbox), `SASPAY_COUNTRY=CM`,
   `SASPAY_CURRENCY=XAF`, puis redémarrer l'API. Au démarrage, le journal indique « SasPay : environnement sandbox » (ou
   « PRODUCTION ») et l'adresse du webhook à déclarer — jamais la clé. **L'adresse de l'API est déduite de
   `SASPAY_ENVIRONMENT`** (sandbox : `https://sandbox-api.saspay.me/api/v1`, production : `https://api.saspay.me/api/v1`),
   jamais du préfixe de la clé. Garde-fou : en `production`, l'API **refuse de démarrer** avec une clé `sk_test_`.
3. **Déclarer le webhook** dans le tableau de bord SasPay (compte sandbox, puis compte Live) avec l'adresse publique de l'API :
   `<adresse ngrok>/api/public/payments/saspay/webhook` (renseignez `PRESSING_PUBLIC_WEBHOOK_URL` avec l'adresse ngrok, sinon
   `PRESSING_PUBLIC_API_URL` est utilisée), puis copiez le **secret de signature** du webhook dans `SASPAY_WEBHOOK_SECRET`.
   Chaque appel est signé (`X-Webhook-Signature` = HMAC-SHA256 hexadécimal de `{X-Webhook-Timestamp}.{corps brut}`, tolérance
   de 5 minutes, comparaison à temps constant) ; une signature fausse ou périmée donne 401, un secret absent 503. Le webhook ne
   crédite jamais par lui-même : il déclenche la **relecture du statut chez SasPay**, qui reste la sécurité principale (relecture
   à l'arrivée du client sur la page de retour, toutes les 2 minutes, et par le bouton « Vérifier le paiement en ligne »).
4. **Passer en production** : créer/ouvrir le compte **Live**, y créer la clé `sk_live_…` et le webhook, puis
   `SASPAY_ENVIRONMENT=production` avec la clé live et le secret du webhook Live ; redémarrer ; vérifier « PRODUCTION » dans le
   journal ; faire un premier encaissement de faible montant.

SasPay n'accepte pas d'en-tête `Idempotency-Key` sur la création d'une session (documentation) et n'a pas de champ d'adresse de
rappel : le webhook se déclare dans le tableau de bord, et un paiement récent en attente pour le même montant est réutilisé pour
éviter les doublons. SasPay exige un e-mail client : `SASPAY_FALLBACK_EMAIL` sert pour les clients du comptoir qui n'en ont pas.
Les frais (`fee_charge_mode`) suivent le réglage de votre compte SasPay ; le montant comparé est le montant demandé.

**Lien de paiement SasPay fixe** (`saspay-link`, `SASPAY_PAYMENT_LINK_URL=https://link.saspay.me/xxxx`) : le client ouvre le lien,
saisit lui-même le montant (la page du site affiche le **montant exact** et le **ticket** à indiquer) et paie. Ce lien ne prévient
pas l'application : le paiement reste « à confirmer par le personnel » ; dans le détail de commande du Desktop, un Manager ou
Administrateur clique **Confirmer le paiement reçu**, saisit la référence SasPay (vérifiée dans le tableau de bord) et l'encaissement
est créé **une seule fois** (audit « online-payment-manual-confirm »). L'API SasPay expose bien
`GET /payment-links/{id}/transactions/`, mais le lien fixe ne porte pas le ticket de la commande : rapprocher automatiquement par
montant risquerait d'encaisser le mauvais ticket ; la confirmation reste donc manuelle (choix volontaire).

**Paiement par QR code** (pour la présentation) :
- Desktop, détail de commande : **Paiement par QR code** (solde > 0 et fournisseur actif) : choix CamerPay ou SasPay, QR de la page
  de paiement, montant et ticket affichés, statut relu toutes les 3 s, « Paiement reçu » avec encaissement unique, bouton Annuler.
- Desktop : **QR du lien SasPay** (détail de commande) et carte « Paiement par lien SasPay » dans Paramètres → Reçus (imprimer et
  poser au comptoir).
- Reçu PDF : si un solde reste à payer et que le paiement en ligne est actif, un QR « Scannez pour payer le solde » pointe vers
  `PRESSING_WEB_URL/payer/<jeton>` (jeton signé de 30 jours, type « pay », propre à une commande, refusé partout ailleurs). La page
  affiche le solde et le choix du fournisseur ; **le paiement n'est créé qu'à la validation**. La même adresse est affichée en QR
  sur le détail de commande de l'espace client (pour payer depuis un autre téléphone).

## 7. Données et sauvegardes

- Base : **PostgreSQL embarqué**, service Windows `PressingEclatPostgres` (démarrage automatique, écoute
  `127.0.0.1` uniquement). Données : `C:\ProgramData\PressingEclat\pgsql-data`, chemin fixé par l'installeur.
- **Paramètres → Sauvegardes → Sauvegarder maintenant** crée une archive PostgreSQL personnalisée vérifiée dans
  `PRESSING_BACKUP_PATH` : `pg_dump`, puis relecture du sommaire avec `pg_restore --list`.
- Ne supprimez jamais le dossier `pgsql-data` : faites d'abord une sauvegarde. Une mise à jour de l'application ne
  touche ni aux données, ni aux sauvegardes, ni au `.env`.
- Le schéma est versionné par des **migrations EF Core** (`src/Pressing.Core/Data/Migrations`), appliquées
  automatiquement au démarrage de l'API. Avant de mettre à jour une installation en production, créez une sauvegarde
  manuelle (7.1).
- Développeurs : `dotnet tool restore` installe `dotnet-ef` ; ajout d'une migration, voir CONTRIBUTING §5.

### 7.1 Sauvegardes automatiques

L'API crée **chaque jour** une archive vérifiée dans le dossier de sauvegarde, sous le nom
`pressing-auto-AAAAMMJJ-HHmmss.dump`. Réglages dans le `.env` (modèle : `.env.example`) :

| Variable | Rôle | Défaut |
| --- | --- | --- |
| `BACKUP_SCHEDULE_ENABLED` | `false` coupe les sauvegardes planifiées | `true` |
| `BACKUP_HOUR` | heure locale (0 à 23) à partir de laquelle la sauvegarde du jour est faite | `22` |
| `BACKUP_RETENTION_DAYS` | durée de conservation des sauvegardes **automatiques** | `30` |
| `BACKUP_COPY_PATH` | copie secondaire de chaque sauvegarde automatique (autre disque, clé USB, dossier synchronisé) | vide (pas de copie) |

- **Une seule fois par jour** : la présence d'un fichier `pressing-auto-<date du jour>-…` suffit à l'établir, même après
  un redémarrage de l'API. Si l'API est arrêtée à l'heure dite, la sauvegarde est faite à son redémarrage le même jour
  (après l'heure choisie).
- **Rotation** : les sauvegardes automatiques de plus de `BACKUP_RETENTION_DAYS` jours (`pressing-auto-…dump`) sont
  supprimées, dans le dossier principal **et** dans `BACKUP_COPY_PATH`. Les sauvegardes **manuelles**
  (`pressing-AAAAMMJJ-…dump`) ne sont **jamais** supprimées automatiquement.
- **Copie secondaire** : si le dossier est indisponible (clé retirée, disque absent), l'erreur est journalisée et la
  sauvegarde locale est conservée ; la copie n'est pas rejouée ce jour-là. Pensez à vérifier ce dossier de temps en temps.
- Une sauvegarde qui ne peut pas être relue par `pg_restore --list` est supprimée et réessayée au passage suivant
  (toutes les 5 minutes).
- Elles apparaissent dans **Paramètres → Sauvegardes** comme les sauvegardes manuelles.

### 7.2 Restaurer une sauvegarde

La restauration se fait en ligne de commande (il n'existe pas d'écran de restauration) ; elle exige l'**API arrêtée** :

1. Arrêter le service API (ou `scripts\stop.ps1`), et le site de préférence.
2. **Garder une copie** de la base actuelle (nouvelle sauvegarde manuelle) : si la restauration ne convient pas, on
   revient en arrière.
3. Restaurer l'archive avec `pg_restore.exe`, livré dans `pgsql\bin` (port et mot de passe : `PRESSING_DB_PORT` et
   `PRESSING_DB_PASSWORD` du `.env`) :

   ```powershell
   .\pgsql\bin\pg_restore.exe --clean --if-exists --no-owner `
     -h 127.0.0.1 -p 5432 -U pressing -d pressing `
     "C:\ProgramData\PressingEclat\Backups\pressing-auto-20261207-220000.dump"
   ```

4. Redémarrer l'API ; si l'archive date d'une version plus ancienne, les migrations s'appliquent seules au démarrage.
5. Vérifier quelques commandes, puis conserver l'archive d'origine jusqu'à validation complète.

### 7.3 Photos des articles au dépôt

Depuis le détail d'une commande (Desktop), sélectionnez un article puis **Photos** : ajout par sélection de fichiers ou **glisser-déposer**,
légende facultative (« tache de vin », « accroc manche »), vignettes, agrandissement (double-clic) et suppression (Manager / Admin). À créer
**juste après le dépôt** : l'écran Nouveau dépôt ne prend pas de photos. Le client les retrouve dans le détail de sa commande sur le site, et le reçu PDF
indique « N photo(s) de l'état au dépôt » pour chaque article concerné. Formats JPEG, PNG et WEBP vérifiés par leur contenu, 5 Mo et 10 photos par article au
maximum ; les images sont stockées telles quelles (pas de redimensionnement côté serveur).

- **Où** : `PRESSING_PHOTOS_PATH`, par défaut le dossier `Photos` dans `PRESSING_DATA_DIR` (jamais dans le dépôt Git).
- **Sauvegardes** : la sauvegarde de la base (7.1) **n'inclut pas** les photos. Copiez le dossier `Photos` en même temps que la sauvegarde (ou
  placez-le dans un dossier déjà synchronisé) ; sans lui, les lignes restent en base mais les images s'affichent comme introuvables.
- **Vie privée** : une photo n'est visible que du personnel connecté et du client propriétaire de la commande.

## 8. Architecture

```
src/Pressing.Core      Entités EF Core (PostgreSQL), DTO, services métier, reçus PDF (QuestPDF), e-mails
src/Pressing.Api       API REST minimal API + JWT ; seul projet qui accède à la base
src/Pressing.Client    Client HTTP typé de l'API (partagé par le Desktop et le site)
src/Pressing.Desktop   Application Windows Forms du personnel
src/Pressing.Web       Site public + espace client
tests/Pressing.Tests   Tests unitaires et d'intégration (xUnit, WebApplicationFactory)
docs/API.md            Contrat de toutes les routes de l'API
scripts/               build.ps1, start.ps1, stop.ps1, publish.ps1, init-postgres.ps1, install-service.ps1
```

Documentation de l'API générée : http://localhost:5180/openapi/v1.json — exemples de requêtes dans `src/Pressing.Api/Pressing.Api.http`.

Guides internes :
- [docs/API.md](docs/API.md) — contrat de l'API et règles métier
- [src/Pressing.Desktop/DESIGN.md](src/Pressing.Desktop/DESIGN.md) — charte de mise en page du Desktop
- [src/Pressing.Desktop/README-DESKTOP.md](src/Pressing.Desktop/README-DESKTOP.md) — ajouter un écran au Desktop
- [CONTRIBUTING.md](CONTRIBUTING.md) — **organisation de l'équipe et fonctionnalités avancées à venir**

## 9. Tests et vérifications

```powershell
.\scripts\build.ps1 -Tests
```

- Tests unitaires et d'intégration : base PostgreSQL jetable par test, jamais la base réelle (voir
  `PRESSING_TEST_DB_CONNECTION` dans CONTRIBUTING §5).
- Autotest de l'application Desktop (API démarrée) :
  `src\Pressing.Desktop\bin\Debug\net10.0-windows\Pressing.Desktop.exe --selftest` — parcourt tous les écrans et un
  dépôt complet (dépôt → statuts → paiement → retrait → reçu) et affiche `SELFTEST OK`.
- **Tests de bout en bout du site client** (`tests/Pressing.E2E`, Playwright pour .NET + Chromium sans interface) :
  pages publiques, suivi, contact, désinscription, espace client (connexion, commandes, reçu PDF, profil, déconnexion),
  sécurité (redirection, cloisonnement des commandes, jeton anti-falsification) et affichage mobile/bureau.
  Le test démarre lui-même l'API (port 5321) et le site (port 5322) en Release avec une base temporaire et les données
  de démonstration, puis les arrête : vos instances 5180/5181 ne sont jamais touchées. Première utilisation, une seule fois
  par poste (télécharge Chromium, environ 130 Mo) :

  ```powershell
  dotnet build PressingApp.sln -c Release
  powershell -File tests\Pressing.E2E\bin\Release\net10.0\playwright.ps1 install chromium
  dotnet test tests/Pressing.E2E -c Release --no-build
  ```

  Sans Chromium (ou sans compilation Release), `dotnet test PressingApp.sln` **ignore** ces tests avec un message
  explicatif au lieu d'échouer ; en CI (`CI=true`), leur absence fait échouer l'étape.

## Assistant vocal IA local — Membre 1

Le moteur est **entièrement local** : whisper.cpp transcrit un WAV 16 kHz mono en français sur `127.0.0.1:8082`,
puis llama.cpp (Qwen2.5-1.5B-Instruct Q4_K_M) extrait une intention JSON sur `127.0.0.1:8081`. Aucune donnée ne sort
de la machine, aucun modèle n'est versionné et les fichiers audio ne sont jamais écrits sur le disque.

```powershell
.\tools\assistant\install.ps1          # téléchargements vérifiés par SHA-256 officiel
.\tools\assistant\update-vocab.ps1     # catalogue réel -> vocabulaire (API publique en lecture seule)
.\tools\assistant\start-ai.ps1         # 8081 + 8082, journaux dans %LOCALAPPDATA%\Pressing\ai\logs
.\tools\assistant\stop-ai.ps1
```

Le contrat JSON M1 est défini dans `src/Pressing.Core/Assistant/AssistantContracts.cs`
(`IntentPayload`, `IntentClient`, `IntentItem`). Le DTO officiel attendu par le contrat T2.1 du Membre 2 est
`Pressing.Core.Dtos.AssistantIntentDto`, avec un mapping explicite sans duplication de noms de champs. Le Membre 2
consomme ce DTO via `IM2IntentExtractor` / `IM2SpeechToText`, sans créer de second DTO concurrent, et transforme le
brouillon en commande via les routes existantes. Les points d'intégration (`ISpeechToText`, `IIntentExtractor`,
`IM2*`, `LocalAssistantPipeline`, `AssistantClientFactory`) sont détaillés dans
[tools/assistant/README.md](tools/assistant/README.md) et [docs/API.md](docs/API.md).

Règles garanties par le code : champs inconnus à `null`, confiance < 0,6 ou intention `unknown` ⇒
« je n'ai pas compris » + transcription, silences détectés avant inférence, enregistrements limités à 20 s,
une seule inférence à la fois, lecture seule du catalogue, aucune opération métier déclenchée par l'IA.
Les routes `/api/assistant/*` ne font que proposer un brouillon : le caissier confirme toujours dans le Desktop.

> **Divergence de documentation à trancher par l'équipe** : `CONTRIBUTING.md` attribue actuellement les
> notifications WhatsApp/e-mail au « membre 1 », alors que la feuille de route v3 les attribue au **Membre 3**.
> Ce module suit la feuille de route v3 et n'a pas modifié `CONTRIBUTING.md`.

Aucun WER réel n'est publié : le banc officiel nécessite 150 enregistrements avec consentement, qui n'ont pas été
fournis. Un banc TTS reproductible de 150 appels a été mesuré ; le p95 reste supérieur à 5 s. Voir
[tools/assistant/RESULTATS.md](tools/assistant/RESULTATS.md).

## 10. Suite du projet

État d'avancement, travail attendu de chaque membre et règles pour éviter les conflits :
**`docs/Bilan-integration-et-attentes.pdf`** (28/11/2026). Organisation Git et conventions :
**[CONTRIBUTING.md](CONTRIBUTING.md)**. Feuille de route initiale : `docs/Brief-etat-et-feuille-de-route-v3.pdf`.

## 11. Déploiement

```powershell
.\scripts\publish.ps1                    # dist\<version>\PressingEclat\ (exe, api\, web\, scripts\, .env.example, LISEZMOI), le setup si Inno Setup est installé, et le zip
.\scripts\publish.ps1 -DependantDuFramework   # variante sans runtime .NET embarqué (petite, runtimes à installer)
.\scripts\publish.ps1 -Installeur        # exige Inno Setup ; -SansInstalleur / -SansZip / -SansTests pour les omettre
.\scripts\publish.ps1 -WhatIf            # simulation
```

- **Un exécutable unique pour le Desktop.** `PressingEclat.exe` (self-contained win-x64, un seul fichier) demande au
  premier lancement le rôle du poste : **serveur du pressing** (il démarre alors, cachés, l'API, le site et, si
  `NGROK_ENABLED=true`, ngrok depuis `api\` et `web\` à côté de lui) ou **poste client** (adresse IP et port du serveur,
  bouton « Tester la connexion »). Le choix est dans `%LOCALAPPDATA%\PressingEclat\poste.json` ; lien « Changer de
  serveur » sur l'écran de connexion. **Ordre de l'adresse de l'API :** `PRESSING_PUBLIC_API_URL` du `.env`, puis
  `poste.json`, puis `http://localhost:5180`. À la fermeture du serveur, « Arrêter aussi le serveur ? » n'arrête que les
  processus lancés par ce Desktop (par PID). Ports de test : `PRESSING_SERVER_API_PORT` / `PRESSING_SERVER_WEB_PORT`.
- **Webhooks et ngrok.** Avec `NGROK_ENABLED=true`, `ngrok.exe` (non fourni : https://ngrok.com/download ; jeton par
  `ngrok config add-authtoken <jeton>`) est lancé *avant* l'API ; son adresse https (qui change à chaque lancement) est
  lue sur `http://127.0.0.1:4040/api/tunnels` puis transmise à l'API (`PRESSING_PUBLIC_WEBHOOK_URL`). Desktop → Paramètres →
  **Serveur et webhooks** : adresse complète de chaque webhook (CamerPay, SasPay) avec bouton « Copier ». Sans ngrok ou en
  cas d'échec, tout fonctionne (relecture du statut des paiements) avec un avertissement non bloquant.
- **Installeur** (`installer\PressingEclat.iss`, Inno Setup 6, droits administrateur) : choix **serveur / client**.
  Sur le serveur, il installe PostgreSQL embarqué (service Windows `PressingEclatPostgres`, écoute `127.0.0.1`), crée
  la base et complète le `.env`. La page facultative « Fichier de configuration du serveur » **copie** un `.env` choisi
  (jamais embarqué dans le setup, jamais écrasé s'il existe, non supprimé à la désinstallation). Un poste client n'a
  jamais besoin de `.env` ni de PostgreSQL. `/VERYSILENT /DIR=<dossier> [/ROLE=serveur|client] [/ENVFILE=<fichier>]`
  pour une installation silencieuse.
- **Pare-feu du serveur** (PowerShell administrateur) : `New-NetFirewallRule -DisplayName "Pressing API" -Direction Inbound -Protocol TCP -LocalPort 5180 -Action Allow -Profile Private` et idem pour 5181 (site).
- **Choix par défaut : publication autonome (win-x64)** : aucun prérequis sur les postes ; `-DependantDuFramework` donne
  une livraison plus petite qui exige *ASP.NET Core Runtime 10* (serveur) et *.NET Desktop Runtime 10* (postes).
  `dist/` est ignoré par Git.
- **Services Windows** (PowerShell en administrateur, depuis `dist\<version>\`) :
  `.\scripts\install-service.ps1` initialise d'abord PostgreSQL (`init-postgres.ps1`), puis enregistre
  `PressingEclatApi` et `PressingEclatWeb` (démarrage automatique, redémarrage après 5 s, 5 s puis 30 s en cas
  d'échec). L'API **dépend** du service PostgreSQL et le site dépend de l'API. Le `.env` est créé dans
  `C:\ProgramData\PressingEclat` (données, sauvegardes, `jwt.key`). `.\scripts\install-service.ps1 -Desinstaller`
  supprime les services de l'application (base, PostgreSQL, sauvegardes et `.env` conservés) ; `scripts\remove-postgres.ps1`
  arrête et désenregistre le service PostgreSQL sans effacer les données. Option `-WhatIf` pour simuler.
- Un service ne tourne pas sous votre profil : les données et les sauvegardes sont placées dans
  `C:\ProgramData\PressingEclat` par l'installeur ; `PRESSING_DB_*` et `PRESSING_BACKUP_PATH` sont écrits dans le `.env`
  du dossier d'installation. Aucun partage SMB : les postes passent par l'API.
- Postes du comptoir : installer `PressingEclat.exe` et choisir « Se connecter au serveur » (aucun `.env`).
- Contrôles qualité : `.\scripts\check-encoding.ps1` (accents corrompus, scripts sans BOM) et
  `.\scripts\ci-selftest.ps1` (autotest Desktop sur une API jetable) tournent aussi dans la CI.

## Équipe

Projet réalisé par l'équipe B2A Keyce — 5 membres. Le thème sombre du Desktop s'appuie sur le travail initial de Mael.

# Pressing Éclat : guide du créateur (éditeur du logiciel)

Ce guide est réservé à **l'éditeur** : la personne qui produit le logiciel, émet les clés d'activation, suit les ventes
et publie les versions. Il ne doit pas être remis aux clients.

- Offre, éditions et tarifs : [produit/PRODUIT-ET-LICENCE.md](produit/PRODUIT-ET-LICENCE.md).
- Mise en service chez un client : [GUIDE-LANCEMENT.md](GUIDE-LANCEMENT.md).
- Fonctionnement interne : [ARCHITECTURE.md](ARCHITECTURE.md).

---

## 1. Le principe en une minute

```
   VOUS (éditeur)                                      LE PRESSING (client)
   ─────────────────                                   ────────────────────
   clé PRIVÉE (secrète)  ──signe──▶  clé d'activation  ──▶  setup / Paramètres → Licence
   tools/licence                     (fichier .lic)          │
   registre des ventes                                       ▼
                                                     clé PUBLIQUE compilée dans
                                                     l'application : vérifie la signature,
                                                     l'échéance, l'ordinateur, la révocation
```

- Une **clé d'activation** est un texte signé contenant : numéro, client, édition, nombre de postes, modules, date
  d'émission, échéance (ou perpétuelle) et **code d'installation** de l'ordinateur serveur.
- Seule **votre clé privée** peut produire une signature valide. L'application ne contient que la clé publique : un
  client peut lire sa clé, mais pas la modifier ni en fabriquer une.
- Tout fonctionne **hors ligne** : aucune connexion n'est nécessaire chez le client ni chez vous.

## 2. Votre poste d'éditeur

Tout est dans `%APPDATA%\PressingEclat-Editeur` (jamais dans le dépôt Git) :

| Fichier | Rôle | Précaution |
| --- | --- | --- |
| `licence-privee.pem` | Clé de signature | **Secret absolu.** Sauvegardez-la sur deux supports hors ligne (clé USB chiffrée, coffre). La perdre = impossible d'émettre des clés compatibles avec les versions vendues ; la divulguer = n'importe qui peut fabriquer des licences. |
| `registre-licences.csv` | Toutes les clés émises | C'est votre registre des ventes : sauvegardez-le avec la clé privée. |
| `revocations.csv` | Clés révoquées, date et motif | |
| `tableau-licences.html` | Tableau de bord généré | |
| `licences\` | Copies des clés remises (une par client, conseillé) | |

La paire de clés a déjà été créée (commande `cle`) et la clé publique est compilée dans
`src/Pressing.Core/Licensing/LicenseKeys.cs`. **Ne relancez jamais `cle`** : l'outil refuse d'ailleurs de remplacer
une clé existante.

Toutes les commandes se lancent depuis la racine du dépôt :

```powershell
dotnet run --project tools/licence -- <commande> [options]
```

## 3. Vendre : le parcours type

1. **Démonstration** : vitrine (`marketing/`), brochure PDF, démonstration sur votre poste.
2. **Essai** : émettez une clé d'essai officielle (30 jours, toutes fonctions) :

   ```powershell
   dotnet run --project tools/licence -- emettre --essai --client "Pressing La Rosée"
   ```

   La clé n'est liée à aucun ordinateur (le client peut installer tout de suite). Envoyez le fichier `.lic` par
   WhatsApp ou e-mail.
3. **Achat** : le client vous envoie le **code d'installation** de son serveur (affiché par le setup et dans
   *Paramètres → Licence*). Émettez la licence de son édition :

   ```powershell
   dotnet run --project tools/licence -- emettre --client "Pressing La Rosée SARL" --edition pro --installation 7KQ2-M9XD-4TPA-R3VW --expire 2027-12-31 --numero PE-2026-0042
   ```

   Options : `--postes N` (sinon : 1 en Essentiel, 3 en Pro, illimité en Entreprise), `--perpetuelle` (sans échéance),
   `--modules portal,online-payments,whatsapp,assistant` (options vendues à part), `--sortie fichier.lic`.
4. **Activation** : le client importe la clé (*Paramètres → Licence → Importer*) : effet immédiat, sans réinstaller.
5. **Renouvellement** (voir section 5) un mois avant l'échéance.

Conventions conseillées :
- **Numéro de licence** `PE-AAAA-NNNN` (facture, support, relances) ; les clés d'essai sont numérotées `PE-ESSAI-…`.
- **Une clé par serveur** ; les postes de caisse utilisent la même clé (le quota de postes est contrôlé par le serveur).

## 4. Superviser vos licences

| Commande | Ce qu'elle montre |
| --- | --- |
| `liste` | Chaque licence : client, édition, échéance, ordinateur, **état** (active, à renouveler sous N jours, expirée, révoquée, perpétuelle) |
| `stats` | Nombre par édition, actives, à renouveler sous 30 jours, expirées, révoquées, **taux de conversion des essais** |
| `tableau` | Tableau de bord HTML (indicateurs + tableau des licences), ouvert dans votre navigateur |
| `verifier fichier.lic` | Contenu et validité d'une clé (utile au support) |
| `code` | Code d'installation de **votre** poste (pour vous émettre une clé de démonstration) |

Routine conseillée : **chaque lundi**, `tableau` ; relancez les clients « à renouveler » ; vérifiez les essais arrivés
à échéance (proposer l'achat).

**Ce que vous ne voyez pas** avec ce modèle hors ligne : l'usage réel (le client a-t-il installé ? sur combien de
postes ?). Voir section 8 pour l'étape suivante.

## 5. Renouveler, changer d'édition, changer d'ordinateur

```powershell
dotnet run --project tools/licence -- renouveler PE-2026-0042
```

réémet la licence pour **le même client et le même ordinateur**, avec un an de plus à partir de l'échéance actuelle
(ou d'aujourd'hui si elle est passée). Options : `--expire AAAA-MM-JJ`, `--edition entreprise`, `--postes 5`.

**Changement d'ordinateur** (panne, réinstallation de Windows) : demandez le nouveau code d'installation et émettez une
clé avec `emettre … --installation NOUVEAU-CODE --numero PE-2026-0042` (même numéro). Révoquez l'ancienne si
nécessaire.

## 6. Révoquer une licence

En cas d'impayé, de remboursement, de fraude ou de clé divulguée :

```powershell
dotnet run --project tools/licence -- revoquer PE-2026-0042 --motif "Impayé"
```

- La révocation est inscrite dans `revocations.csv` (votre registre).
- Lancée depuis la racine du dépôt, la commande ajoute aussi le numéro à `src/Pressing.Core/Licensing/revocations.txt`,
  **compilé dans l'application** : la version suivante (application **et** setup) refuse cette licence.
- **Limite** : une installation qui ne se met jamais à jour n'est pas atteinte. C'est la limite du modèle hors ligne ;
  le serveur d'activation (section 8) la lève.

## 7. Publier une nouvelle version

1. Vérifiez que tout est vert : `.\scripts\build.ps1 -Tests`, autotest `.\scripts\ci-selftest.ps1 -Port 5290`, et la CI
   GitHub sur `main`.
2. Augmentez la version dans `Directory.Build.props` (`<Version>3.2.0</Version>`).
3. Construisez le paquet complet :

   ```powershell
   .\scripts\publish.ps1 -Installeur
   ```

   Résultat dans `dist\<version>\` : `PressingEclat-Setup-<version>.exe` (setup à clé d'activation obligatoire) et
   `PressingEclat-<version>-win-x64.zip`. Le paquet ne contient jamais de `.env`, de base, de licence ni de clé
   (vérifié par le script et par l'exclusion du setup).
4. **Testez le setup** avant de le diffuser : une clé falsifiée doit être refusée, une clé valide doit installer.

   ```powershell
   .\dist\3.2.0\PressingEclat-Setup-3.2.0.exe /VERYSILENT /CURRENTUSER /DIR="C:\Temp\essai" /CLE="C:\cles\demo.lic" /ROLE=serveur
   ```

5. **Publiez sur GitHub** : une étiquette de version déclenche la construction et la Release automatiquement
   (workflow `.github/workflows/release.yml`) :

   ```powershell
   git tag -a v3.2.0 -m "Pressing Éclat 3.2.0"
   ```

   ```powershell
   git push origin v3.2.0
   ```

   GitHub construit le setup sur une machine Windows neuve (compilation stricte, tests, Inno Setup), puis crée la
   Release « Pressing Éclat 3.2.0 » avec **PressingEclat-Setup-3.2.0.exe** et **SHA256SUMS.txt** (onglet *Releases* du
   dépôt). L'étiquette doit être identique à `<Version>` de `Directory.Build.props`, sinon la publication s'arrête.
   Le zip portable n'est volontairement pas publié : il permettrait de lancer l'application sans clé d'activation.
6. **Kit de recette (QA)** pour l'équipe : poussez l'étiquette `qa-v3.2.0` sur le même commit. GitHub crée une Release
   **brouillon** (visible des seuls membres du dépôt) avec le setup, l'application portable (zip) et la console éditeur
   (sans clé privée). Générez ensuite les clés de test (non liées, 60 jours, numéros `PE-QA-…`), zippez-les avec un
   LISEZMOI et **glissez `Kit-QA-Cles-<v>.zip` dans le brouillon** depuis la page GitHub (ou remettez-le en privé).
   Procédure de recette : [QA-CHECKLIST.md](QA-CHECKLIST.md). Après la recette : `revoquer PE-QA-… --motif "Fin de recette"`.
7. Diffusez le lien de la Release (ou le setup sur clé USB). Les clients mettent à jour en relançant le setup : la
   configuration (`.env`), la licence et les données sont conservées.

> **Dépôt public = code visible.** Tant que le dépôt est public, n'importe qui peut lire le code, le recompiler et
> retirer le contrôle de licence. Pour un produit commercial, passez le dépôt en **privé** (Settings → General →
> Danger Zone → Change repository visibility) : les Releases restent alors accessibles aux seuls membres, et vous
> diffusez le setup par votre propre lien de téléchargement.

Inno Setup 6 doit être installé sur votre poste pour produire le setup (sinon seul le zip est produit).

## 8. Aller plus loin : l'activation en ligne

| Besoin | Solution |
| --- | --- |
| Voir chaque installation réelle | Serveur d'activation : à l'installation, l'application envoie clé + code d'installation ; le serveur enregistre l'activation et renvoie la licence signée |
| Révocation immédiate | Contrôle périodique (« heartbeat ») : l'application vérifie sa licence quand Internet est disponible, avec une tolérance hors ligne (ex. 30 jours) |
| Renouvellement en libre-service | Paiement Mobile Money sur votre site → émission automatique de la clé |
| Aucune installation chez le client | Version hébergée (SaaS) |

Recommandation : garder le modèle actuel (fiable, hors ligne) et ajouter un serveur d'activation quand le parc
dépasse quelques dizaines de clients. Le format de clé ne change pas : le serveur signe à la place de l'outil.

## 9. Marque blanche : ce que chaque client personnalise

Vous livrez **le même setup à tous les clients**. Chaque pressing configure lui-même, sans intervention de votre part :
nom, slogan, coordonnées, **logo**, **couleurs**, tarifs, messages de rappel, intégrations (ses propres comptes
CamerPay, SasPay, SMTP, WhatsApp). Le nom du produit « Pressing Éclat » ne reste visible que dans le setup et dans
*Paramètres → Licence*.

## 10. Sécurité de l'éditeur : à ne jamais faire

- Committer `licence-privee.pem`, un `.lic` ou un `.env` (ils sont ignorés par Git ; vérifiez quand même `git status`).
- Envoyer la clé privée par e-mail ou messagerie.
- Émettre une licence liée sans le code d'installation fourni par le client.
- Diffuser un setup que vous n'avez pas testé avec une clé valide **et** une clé falsifiée.

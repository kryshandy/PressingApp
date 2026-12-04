# Pressing Éclat : checklist de recette (QA)

Pour le membre de l'équipe qui valide une version **avant sa diffusion**. Durée : environ 1 h 30. Cochez chaque ligne ;
toute ligne en échec bloque la diffusion (ouvrez une *issue* GitHub avec capture d'écran et étapes).

## Le kit de recette

| Élément | Où | Rôle |
| --- | --- | --- |
| `PressingEclat-Setup-<v>.exe` | Release publique | Le setup à tester |
| `PressingEclat-<v>-win-x64.zip` | Release brouillon « Kit QA » (membres du dépôt) | Application portable (sans setup) |
| `PressingEclat-Console-Editeur-<v>.zip` | Release brouillon « Kit QA » | Console éditeur (gestion des licences), **sans clé privée** |
| `Kit-QA-Cles-<v>.zip` | Transmis par l'éditeur (brouillon ou en privé) | Clés d'activation de test (voir README du kit) |

La **clé privée de signature n'est jamais transmise** : la console permet de tout tester sauf l'émission de clés
acceptées par l'application (l'éditeur fournit ces clés dans le kit).

## 1. Setup et activation

- [ ] Clé **falsifiée** (`falsifiee.lic`) : le setup refuse avec « signature invalide », rien n'est installé.
- [ ] Clé **d'un autre ordinateur** (`autre-ordinateur.lic`) en rôle *Serveur* : refusée avec le code de ce PC.
- [ ] Même clé en rôle *Poste de caisse* : acceptée (un poste n'est pas lié).
- [ ] Clé **Entreprise** valide en rôle *Serveur* : installation complète ; `licence.lic` et `.env` présents dans le dossier.
- [ ] Le Desktop démarre en mode serveur ; *Paramètres → Licence* : état **active**, édition Entreprise, bon titulaire.
- [ ] Installation silencieuse : `/VERYSILENT /CLE=… /ROLE=serveur` → code retour 0 ; avec la clé falsifiée → code ≠ 0.
- [ ] Désinstallation : application retirée, `.env` et `licence.lic` conservés.

## 2. Éditions et modules

Importer chaque clé dans *Paramètres → Licence → Importer un fichier .lic…* :

- [ ] **Essentiel** (1 poste) : site client (connexion, suivi) affiche « Service non proposé en ligne » ; démarrer un paiement
  en ligne → message « édition Pro » ; assistant vocal → « édition Entreprise » ; la caisse et les dépôts fonctionnent.
- [ ] Essentiel : connexion d'un **2ᵉ poste** refusée « Nombre de postes atteint » ; libérer un poste → accepté.
- [ ] **Pro** : site client, paiements en ligne et WhatsApp actifs ; assistant refusé.
- [ ] **Entreprise** : tout actif ; postes illimités.
- [ ] Une clé collée avec des retours à la ligne est acceptée (*Coller la clé*).

## 3. Marque blanche

- [ ] Paramètres → Boutique → Identité visuelle : logo PNG, couleur principale (ex. `#1D4ED8`), couleur sombre.
- [ ] Le Desktop change aussitôt (menu, connexion, boutons) ; le nom et le slogan suivent la carte « Identité ».
- [ ] Site client : couleurs et logo sous 2 minutes ; reçu PDF : logo et nom en couleur.
- [ ] Logo invalide (fichier texte renommé .png) refusé ; couleur `bleu` refusée.

## 4. Intégrations et messages

- [ ] Paramètres → Intégrations : modifier SMTP, WhatsApp, SasPay ; les secrets ne sont jamais réaffichés ; *Redémarrer
  le serveur* ; *WhatsApp de test* et *E-mail de test* (en `simulated`, le message l'indique).
- [ ] Paramètres → Messages de rappel : modifier un texte avec `{prenom}` et `{ticket}` ; l'aperçu se met à jour ;
  `{inconnue}` refusée ; *Rétablir le texte d'origine*.

## 5. Métier

- [ ] Dépôt complet (F2) : client, articles, express, acompte → ticket et reçu PDF.
- [ ] Atelier : scan des étiquettes jusqu'à « Prêt » ; retrait partiel puis total ; encaissement.
- [ ] Dépense « payée avec le tiroir » → déduite à la clôture du jour ; après validation de la clôture, ajout refusé.
- [ ] Import de clients CSV (Excel) : simulation, doublons ignorés, import.
- [ ] Paiement par QR code (mode `simulated`) : solde réglé une seule fois.

## 6. Commandes vocales (si les moteurs IA sont installés sur le serveur)

- [ ] F9, « Ouvre les commandes », F9 → écran Commandes ; « Cherche Kamga » ; « Nouvelle dépense » ouvre la saisie.
- [ ] Une phrase de dépôt dicté pré-remplit le Nouveau dépôt.

## 7. Console éditeur (sans clé privée)

Dans un dossier de test, avec un **jeu de clés de test** (jamais celui de l'éditeur) :

```powershell
$env:PRESSING_LICENCE_EDITEUR_DIR = "C:\QA\editeur"
```

```powershell
.\pressing-licence.exe cle
```

- [ ] `emettre --essai --client "QA"`, `emettre --client "QA Pro" --edition pro --non-liee` : fichiers créés.
- [ ] `liste`, `stats`, `tableau` (page HTML), `renouveler`, `revoquer … --motif "QA"` : états corrects.
- [ ] `verifier` d'une clé du **kit** : « Signature valide » ; d'une clé émise avec la paire de test : refusée (normal :
  seule la clé de l'éditeur est reconnue par l'application).

## 8. Fin de recette

- [ ] Aucune donnée réelle utilisée ; dossier de test et installation de test supprimés.
- [ ] Résultat noté dans l'issue de recette de la version (OK / bloquants).

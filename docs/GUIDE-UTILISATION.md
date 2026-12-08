# Guide d'utilisation — Pressing Éclat

Ce guide s'adresse au gérant et au personnel du pressing. Il décrit l'application telle qu'elle existe dans ce dépôt (version 2.0.0). Les libellés de boutons et de menus sont ceux de l'interface.

---

## 1. Présentation de l'application

Pressing Éclat est composé de trois applications qui partagent **la même base PostgreSQL** à travers l'API :

| Application | Public | Adresse |
| --- | --- | --- |
| **Desktop** (Windows Forms) | comptoir, atelier, caisse | s'ouvre sur l'écran de connexion |
| **Site client** (ASP.NET Core MVC) | clients du pressing | `http://localhost:5181` |
| **API REST** | utilisée par le Desktop et le site | `http://localhost:5180` |

Un dépôt enregistré au comptoir est immédiatement visible par le client sur le site. Aucun serveur de base de données n'est à installer : l'installeur déploie PostgreSQL localement et l'enregistre comme service Windows.

Le Desktop est l'outil de travail quotidien. Le site sert au suivi des commandes, au paiement du solde et à l'envoi d'avis.

---

## 2. Installation et premier démarrage

### 2.1 Prérequis

| Outil | Version | Vérification |
| --- | --- | --- |
| Windows | 10 ou 11 | — |
| .NET SDK | 10 ou plus récent (runtime Windows Desktop inclus) | `dotnet --list-sdks` |
| PowerShell | celui de Windows suffit | — |
| Git | pour cloner le dépôt | `git --version` |
| PostgreSQL | 17, localement (serveur installé ou binaires `pgsql\bin`) | voir [DEVELOPPEMENT.md](DEVELOPPEMENT.md) |

Si PowerShell refuse de lancer les scripts, autorisez-les une fois pour votre compte :

```powershell
Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
```

### 2.2 Premier lancement

```powershell
git clone https://github.com/kryshandy/PressingApp.git
cd PressingApp
copy .env.example .env
.\scripts\build.ps1 -Tests
.\scripts\start.ps1
```

`start.ps1` attend que l'API réponde sur `http://localhost:5180/api/health` avant de lancer le site et le Desktop. Au premier démarrage, l'API applique les migrations puis crée le catalogue, les tarifs, les comptes et les données de démonstration. Un serveur PostgreSQL local doit être démarré (voir [DEVELOPPEMENT.md](DEVELOPPEMENT.md)).

### 2.3 Au quotidien

| Besoin | Commande |
| --- | --- |
| Tout démarrer (recompile d'abord) | `.\scripts\start.ps1` |
| Démarrer sans recompiler | `.\scripts\start.ps1 -SansBuild` |
| API et site seulement | `.\scripts\start.ps1 -SansDesktop` |
| Tout arrêter | `.\scripts\stop.ps1` |
| Voir les journaux | dossier `logs\` (`api.log`, `api.err.log`, `web.log`, `web.err.log`) |

**Toujours lancer `stop.ps1` avant de recompiler** : une API ou un Desktop encore ouvert verrouille les fichiers de `bin\`.

### 2.4 Comptes créés au premier démarrage

| Rôle | Identifiant | Mot de passe |
| --- | --- | --- |
| Administrateur | `admin` | `Admin@2026!` |
| Manager | `manager` | `Manager@2026!` |
| Caissier | `caisse` | `Caisse@2026!` |
| Clients de démonstration | leur téléphone ou e-mail | `Client@2026!` |

En production, désactivez la démonstration avec `PRESSING_SEED_DEMO=false` **avant** le premier démarrage et choisissez un mot de passe administrateur long et unique (`PRESSING_ADMIN_PASSWORD`). Ce mot de passe n'est lu qu'à la création de la base.

### 2.5 Fichier de configuration `.env`

Le fichier `.env` se crée à partir de `.env.example`. Il n'est jamais versionné. Les variables les plus utiles au gérant :

| Variable | Rôle |
| --- | --- |
| `PRESSING_DB_CONNECTION` | connexion PostgreSQL complète (remplace les variables `PRESSING_DB_*`) |
| `PRESSING_DB_HOST` / `PRESSING_DB_PORT` / `PRESSING_DB_NAME` / `PRESSING_DB_USER` / `PRESSING_DB_PASSWORD` | connexion PostgreSQL (défaut : `127.0.0.1`, port choisi à l'installation, `pressing`, `pressing`, généré) |
| `PRESSING_DATA_DIR` | dossier local (photos, logo, clé JWT, licence) ; `C:\ProgramData\PressingEclat` en service Windows |
| `PRESSING_BACKUP_PATH` | dossier des sauvegardes `.dump` (à placer sur un autre disque) |
| `PRESSING_WEB_URL` | adresse publique du site, utilisée dans les e-mails |
| `PRESSING_PUBLIC_API_URL` | adresse publique de l'API |
| `PRESSING_PHOTOS_PATH` | dossier des photos d'articles |
| `EMAIL_PROVIDER` | `auto`, `resend`, `smtp` ou `simulated` |
| `WHATSAPP_PROVIDER` | `simulated`, `meta` ou `greenapi` |
| `PAYMENT_PROVIDER` / `PAYMENT_PROVIDERS` | fournisseurs de paiement en ligne |
| `REMINDERS_ENABLED` | active ou coupe les rappels automatiques |

Après toute modification du `.env` : `.\scripts\stop.ps1` puis `.\scripts\start.ps1 -SansBuild`.

---

## 3. Rôles et connexion

### 3.1 Les trois rôles

| Rôle | Accès principaux |
| --- | --- |
| **Administrateur** | tout, y compris Personnel, Sécurité, Sauvegardes et Journal d'audit |
| **Manager** | comptoir, atelier, caisse, tarifs, promotions, rapports, rappels, paramètres en lecture (sauf capacité de l'atelier) |
| **Caissier** | comptoir, atelier, caisse, retraits, impayés, tarifs en consultation, son compte |

Le menu latéral s'adapte au rôle : les écrans réservés n'apparaissent pas. Par exemple, **Personnel** n'est visible que par un administrateur, et **Promotions**, **Rapports** et **Rappels** que par un manager ou un administrateur.

### 3.2 Se connecter

1. Lancez le Desktop : l'écran de connexion s'affiche.
2. Saisissez votre identifiant et votre mot de passe.
3. Un manager doit, après son mot de passe, saisir un code à 6 chiffres de son application d'authentification (voir 3.4).

### 3.3 Règles de mot de passe et verrouillage

- Le mot de passe doit contenir **au moins 8 caractères, une lettre et un chiffre**.
- Après **5 échecs consécutifs**, le compte est verrouillé **15 minutes**.
- Un administrateur peut déverrouiller un compte depuis l'écran **Personnel**.

### 3.4 Double authentification (managers uniquement)

La double authentification concerne **uniquement les managers** ; les administrateurs et les caissiers n'en ont pas.

1. À la première connexion d'un manager, le Desktop impose son activation : un QR code s'affiche.
2. Dans **Google Authenticator** ou **Microsoft Authenticator**, ajoutez un compte en scannant le QR code (ou saisissez le secret affiché).
3. Saisissez le code à 6 chiffres affiché par l'application, puis cliquez sur **Activer**.
4. Notez les **8 codes de secours** affichés une seule fois. Chaque code ne sert qu'une fois. Vous pouvez les copier avec **Copier les codes**.
5. Cliquez sur **J'ai noté mes codes**.

Pour désactiver la double authentification : **Mon compte → Double authentification → Désactiver**, puis saisissez votre mot de passe et un code (application ou code de secours). Si l'administrateur l'exige pour votre compte, seul lui peut la désactiver.

### 3.5 Mon compte

L'écran **Mon compte** affiche votre nom, identifiant, rôle, e-mail, dernière connexion et l'adresse du serveur. Il permet de changer votre mot de passe (mot de passe actuel, nouveau mot de passe, confirmation) et, pour un manager, de gérer la double authentification.

---

## 4. Le comptoir au quotidien

### 4.1 Tableau de bord

L'écran **Tableau de bord** affiche :

- le chiffre d'affaires des **7 derniers jours** (encaissements par jour) ;
- la **charge de l'atelier** sur les **14 prochains jours** (articles attendus) ;
- un bouton **Nouveau dépôt** et un bouton **Ouvrir l'atelier**.

### 4.2 Créer un dépôt

1. Ouvrez **Nouveau dépôt** (raccourci **F2**).
2. Recherchez le client par nom, prénom ou téléphone, ou cliquez sur **Nouveau client**.
3. Pour chaque article : choisissez la catégorie, le service, la quantité, cochez **Express** si besoin et ajoutez une description ou une remarque.
4. Cliquez sur **Ajouter** pour ajouter la ligne.
5. Renseignez si nécessaire :
   - **Dépôt express (tous les articles)** ;
   - l'adresse de livraison et les frais de livraison ;
   - une remise manuelle ;
   - un code de promotion ;
   - l'utilisation de points de fidélité ;
   - une note interne (visible par le personnel seulement).
6. Saisissez l'acompte et, si besoin, la référence de transaction.
7. Cochez **Payer la totalité maintenant** si le client règle tout.
8. Cliquez sur **Valider le dépôt**. Le ticket s'affiche en grand.

Un ticket a la forme `PRESS-AAAA-NNNNN` (par exemple `PRESS-2026-00012`).

### 4.3 Après le dépôt

Le ticket affiché après validation permet d'imprimer le **Reçu PDF** et de l'**Envoyer par e-mail**. Le détail de la commande ajoute :

- **Étiquettes** : imprime une planche A4 d'étiquettes QR (3 × 8) ;
- **Ticket 80 mm** : imprime le ticket sur une imprimante thermique (si configurée).

### 4.4 Nouveau client

Le formulaire **Nouveau client** demande :

- **Prénom**, **Nom**, **Téléphone** et **WhatsApp** (obligatoires) ;
- e-mail, adresse et notes (facultatifs) ;
- **Canal de rappel** : aucun, WhatsApp ou e-mail ;
- éventuellement un **mot de passe web** pour donner accès à l'espace client ;
- l'envoi de l'e-mail de bienvenue si une adresse e-mail et un mot de passe sont fournis.

Le numéro WhatsApp est recopié depuis le téléphone tant qu'il n'a pas été modifié à la main.

### 4.5 Commandes, retraits et impayés

- **Commandes** : recherchez par ticket, nom ou téléphone ; filtrez sur **Prêtes uniquement** ou **Impayées uniquement**. Un double-clic ouvre le détail.
- **Retraits** : scannez ou saisissez le ticket (`PRESS-2026-00012` ou simplement `12`), cliquez sur **Rechercher**, cochez les articles rendus, encaissez le reste puis validez.
- **Impayés** : liste des commandes avec un solde restant, pour les relances.

Le retrait peut être **partiel**. Un retrait avec solde impayé est refusé, sauf si le paramètre **Retrait avec solde** est activé dans **Paramètres → Commandes**.

### 4.6 Statuts d'une commande

Les statuts des articles sont : **Déposé**, **En traitement**, **Prêt**, puis **Partiellement retiré** et **Terminé** au fur et à mesure des retraits. Une commande peut être **annulée** par un manager ou un administrateur.

Dans le détail d'une commande, vous pouvez :

- passer un article ou tous les articles à **En traitement** ou **Prêt** ;
- **Encaisser** un paiement ;
- **Retrait** ;
- **Reçu PDF**, **Étiquettes**, **Ticket 80 mm**, **Envoyer par e-mail** ;
- **Rembourser** et **Annuler la commande** (manager ou administrateur) ;
- gérer les **Photos** de l'état au dépôt ;
- consulter les **Paiements**, les **Paiements en ligne** et les **Retraits**.

### 4.7 Assistant vocal (état actuel)

Dans cette version, **aucun bouton micro n'est présent dans le Desktop**. L'assistant vocal est exposé par l'API (`/api/assistant/*`) et par les outils locaux du dossier `tools/assistant`. Il produit un **brouillon** de dépôt que le caissier doit vérifier puis valider comme un dépôt normal : l'assistant ne crée jamais de commande, de paiement ni de retrait. Pour l'installer : `.\tools\assistant\install.ps1`, puis `.\tools\assistant\update-vocab.ps1`, puis `.\tools\assistant\start-ai.ps1`.

---

## 5. L'atelier

### 5.1 Principe du scan

Chaque article possède une étiquette dont le code dérive du ticket :

```text
PRESS-AAAA-NNNNN-II
```

- `AAAA` : année ;
- `NNNNN` : numéro du ticket ;
- `II` : rang de la ligne d'article (2 chiffres).

Une ligne de quantité supérieure à 1 produit une étiquette par pièce avec un suffixe : `PRESS-2026-00042-01-a`, `-b`, `-c`, etc.

**Chaque scan fait avancer la ligne d'une étape** : Déposé → En traitement → Prêt. Seule l'étiquette sans suffixe ou la pièce `-a` fait avancer la ligne ; les pièces `-b`, `-c`… sont refusées pour éviter de faire avancer trois fois la même ligne.

### 5.2 Écran Atelier

1. Scannez l'étiquette ou saisissez le code, puis validez.
2. Le statut de l'article avance d'une étape.
3. Le bouton **Annuler le dernier scan** recule d'une seule étape, uniquement si l'article est encore au statut obtenu par ce scan.
4. Un article **Prêt** ou **Retiré** est refusé.
5. Quand le dernier article passe à **Prêt**, la notification « Commande prête » et l'e-mail partent comme pour un changement manuel.

Chaque scan et chaque annulation sont inscrits dans le journal d'audit (`scan`, `scan-undo`).

### 5.3 Charge de l'atelier et date conseillée

L'écran affiche la **charge des 14 prochains jours** : nombre d'articles attendus par jour, commandes concernées, taux de charge et jours en surcharge. Un article est « attendu » le jour de la date prévue de sa commande tant qu'il n'est ni retiré ni annulé.

- La **capacité journalière** est un réglage (valeur par défaut : 60). Un jour est en surcharge quand ses articles dépassent strictement la capacité.
- La **date de retrait conseillée** est la première date, à partir d'aujourd'hui plus le délai le plus long du dépôt, où la charge reste dans la capacité. En express, la capacité n'est pas prise en compte.
- La capacité se règle dans **Paramètres → Commandes → Capacité journalière de l'atelier** (modifiable par un manager) ou depuis l'écran Atelier.

### 5.4 Étiquettes

Le bouton **Étiquettes** du détail de commande imprime une **planche A4 de 3 × 8 étiquettes** au format PDF.

---

## 6. La caisse

### 6.1 Écran Caisse

L'écran **Caisse** liste les paiements de la journée et permet de filtrer par ticket, référence ou client. Il affiche les totaux par mode de paiement : espèces, Mobile Money, carte, virement, autre.

### 6.2 Clôture de la journée (« Z de caisse »)

1. Cliquez sur **Clôturer la journée**.
2. Vérifiez la date et les montants attendus, calculés depuis les paiements et remboursements du jour.
3. Saisissez le **fond de caisse** (montant en caisse au début de la journée) et les **espèces comptées**.
4. L'écart affiché est : **espèces comptées − espèces attendues en caisse**, où les espèces attendues valent **fond de caisse + espèces nettes − dépenses payées avec les espèces du tiroir ce jour-là** (la fenêtre les rappelle en orange).
5. Si l'écart n'est pas nul, un **commentaire est obligatoire**.
6. Cliquez sur **Enregistrer la clôture**.

La clôture est d'abord enregistrée en **brouillon** ; elle peut être modifiée tant qu'elle n'est pas validée. Un manager ou un administrateur la **valide** ensuite : les montants attendus sont recalculés puis figés. Une clôture validée n'est plus modifiable.

### 6.3 Historique et PDF

L'historique des clôtures affiche les clôtures passées. Les boutons **PDF** et **Valider** permettent de télécharger le document et de valider une clôture (manager ou administrateur). Une seule clôture validée est possible par jour.

### 6.4 Dépenses

L'écran **Finances → Dépenses** enregistre ce que coûte le pressing : produits et consommables, électricité et eau, loyer, salaires, transport, entretien, etc.

1. Cliquez sur **Nouvelle dépense**, choisissez la date, la catégorie, le libellé, le montant, le mode de paiement et, si besoin, le fournisseur.
2. Laissez **Payée avec les espèces du tiroir-caisse** coché si l'argent a été pris dans la caisse : la dépense sera déduite des espèces attendues à la clôture du jour.
3. Les managers et administrateurs voient en haut **l'encaissé du mois, le dépensé et le résultat**, et la répartition par catégorie ; ils peuvent supprimer une dépense saisie par erreur.

Une sortie de caisse ne peut plus être ajoutée ni supprimée sur une journée dont la clôture est validée.

---

## 7. Paiement en ligne

### 7.1 Payer le solde sur le site

Le client peut payer le solde restant depuis son espace client avec les fournisseurs activés :

- **CamerPay** — Orange Money, MTN MoMo ;
- **SasPay** — Mobile Money et carte ;
- **Lien SasPay** — lien de paiement fixe.

Le montant demandé est toujours le **solde restant** de la commande. Un paiement récent encore en attente pour le même montant peut être réutilisé.

### 7.2 Paiement par QR code au comptoir

Depuis le détail d'une commande, le bouton **Paiement par QR code** permet de faire payer le client au comptoir :

1. Choisissez le fournisseur (CamerPay ou SasPay).
2. Cliquez sur **Afficher le QR code**.
3. Le client scanne le QR code avec son téléphone.
4. La fenêtre vérifie le paiement **toutes les 3 secondes** et affiche **En attente du paiement du client…**, puis **Paiement reçu**.
5. L'encaissement n'est créé qu'une seule fois, côté API.

Les statuts possibles sont : en attente, en cours, terminé, échoué, annulé, remboursé et montant insuffisant. En cas de **montant reçu inférieur** au montant demandé, le statut est « Montant insuffisant », aucun encaissement n'est créé et le personnel reçoit une alerte.

### 7.3 Lien SasPay et confirmation manuelle

Le fournisseur **Lien SasPay** utilise une adresse de paiement fixe (`SASPAY_PAYMENT_LINK_URL`). Le client saisit lui-même le montant et indique le numéro de ticket sur la page SasPay.

Ce lien **ne prévient pas l'application** : le personnel doit confirmer le paiement reçu depuis le détail de la commande.

1. Vérifiez dans votre tableau de bord SasPay que le paiement est bien arrivé.
2. Cliquez sur **Confirmer le paiement reçu**.
3. Recopiez la **référence SasPay** (3 à 100 caractères).
4. Cliquez sur **Confirmer**. Le paiement n'est enregistré qu'une seule fois.

Le bouton **QR du lien SasPay** affiche le QR code du lien fixe, avec le montant exact et le ticket à indiquer. Il peut être imprimé et posé au comptoir.

### 7.4 Relecture automatique

Sans webhook public, une relecture automatique des paiements en attente de moins de 24 heures a lieu **toutes les 2 minutes**. Le bouton **Vérifier le paiement en ligne** permet aussi de relire le statut immédiatement.

---

## 8. Relation client

### 8.1 Fiche client

L'écran **Clients** permet de rechercher un client (nom, téléphone ou e-mail), d'inclure les clients inactifs, de créer un client et d'ouvrir sa fiche. La fiche client regroupe :

- les informations du client ;
- ses **commandes** ;
- ses **paiements** ;
- son historique de **fidélité** ;
- les actions **Nouveau dépôt**, **Modifier**, **Accès web**, **Désactiver l'accès web** et **Ajuster les points**.

### 8.2 Accès web du client

Le bouton **Accès web** active ou réinitialise l'accès du client au site :

- saisissez un nouveau mot de passe (8 caractères minimum) ;
- cochez éventuellement l'envoi de l'e-mail de bienvenue, si le client a une adresse e-mail.

Le client se connecte ensuite avec son téléphone ou son e-mail.

### 8.3 Fidélité

Les points sont cumulés à chaque paiement et convertis en remise. Le programme se règle dans **Paramètres → Fidélité** :

- **Montant dépensé pour gagner 1 point** ;
- **Valeur d'un point à l'utilisation** ;
- activation ou désactivation du programme.

Un manager ou un administrateur peut ajuster manuellement les points depuis la fiche client (**Ajuster les points**) : nombre de points à ajouter ou à retirer, avec un **motif obligatoire**.

### 8.4 Rappels automatiques

Les rappels partent **toutes les 15 minutes, entre 8 h et 20 h**, uniquement pour les clients ayant choisi un canal (WhatsApp ou e-mail). Le choix du canal vaut consentement daté.

Si un **SMS de secours** est configuré (section 10.4), un rappel WhatsApp qui échoue, ou destiné à un client sans numéro
WhatsApp, part par SMS au téléphone du client. Le journal des rappels l'indique avec le canal « SMS (secours) ».

Types de rappels :

- commande prête ;
- commande non récupérée à J+3, J+7 et J+14 (un seul palier à la fois) ;
- solde restant quand la commande attend son retrait ;
- veille de l'échéance.

L'écran **Rappels** (manager ou administrateur) affiche l'historique des envois, permet de filtrer par type, canal et période, et de **Relancer le client**. Une relance manuelle exige le consentement du client et est journalisée.

### 8.5 Avis clients

Une demande d'avis part **une seule fois**, **2 heures après le retrait complet** d'une commande (au plus 48 heures plus tard), entre 8 h et 20 h, uniquement si le client a consenti. Le client répond via le lien `/avis?token=…`.

Le bouton **Avis clients** de l'écran Rappels affiche la note moyenne, le nombre d'avis et le détail des réponses.

### 8.6 Photos de l'état au dépôt

Depuis le détail d'une commande, le bouton **Photos** permet d'enregistrer l'état d'un article :

- ajout par sélection de fichiers ou glisser-déposer ;
- formats acceptés : JPEG, PNG, WEBP ;
- taille maximale : **5 Mo** par photo ;
- **10 photos maximum** par article ;
- légende facultative ;
- agrandissement et suppression (manager ou administrateur).

Les photos sont stockées dans le dossier défini par `PRESSING_PHOTOS_PATH`. Elles **ne sont pas incluses** dans les sauvegardes de la base : copiez ce dossier avec les sauvegardes.

---

## 8 bis. Offres professionnelles et services à domicile

### 8 bis.1 Linge au kilo

Dans **Tarifs**, modifiez (ou créez) une catégorie et activez **Facturer au kilo** : les prix saisis deviennent des
prix **au kilo**, et un **poids minimum facturé** peut être fixé (ex. 3 kg). Au **Nouveau dépôt**, le champ
**Poids pesé** s'active pour cette catégorie : saisissez le poids lu sur la balance (ex. 4,5) ; la quantité compte
alors les sacs. Le total est calculé sur le poids facturé (pesé, relevé au minimum) et arrondi au franc.

### 8 bis.2 Comptes entreprises (managers)

**Finances → Comptes entreprises** : créez le compte (raison sociale, remise négociée, délai de paiement, plafond
d'encours), puis rattachez les clients concernés depuis leur fiche (**Compte entreprise**). Au dépôt, l'option
**Déposer sur le compte** applique la remise et dispense de payer : le client retire ses articles sans régler.
En fin de période, **Facturer** émet la facture PDF groupée ; **Encaisser** enregistre le règlement (total ou
partiel), réparti sur les commandes et visible dans la caisse du jour.

### 8 bis.3 Porte-monnaie et forfaits

Sur la fiche client, **Porte-monnaie** : **Recharger** (l'argent reçu entre dans la caisse du jour ; un manager
peut offrir un bonus), puis payer une commande avec le mode **Porte-monnaie**. Les **forfaits** (« carnet de
10 chemises ») se créent dans **Administration → Forfaits prépayés** et se vendent depuis le porte-monnaie : les
articles couverts sont déduits automatiquement au dépôt (l'express reste dû) et restitués si la commande est annulée.

### 8 bis.4 Collecte et livraison

**Quotidien → Collectes et livraisons** :

- **Zones et livreurs** (managers) : quartiers desservis avec leurs frais, liste des livreurs.
- **Nouvelle collecte** : recherchez le client, choisissez le jour, le créneau (matin, après-midi, soir), la zone
  et le livreur. Pour une commande prête, utilisez le bouton **Livrer** de son détail.
- Les demandes faites sur le site (**Mon compte → Collecte à domicile**) arrivent dans **Demandes à confirmer** :
  double-cliquez pour les planifier.
- Le jour J : **Feuille de tournée** (PDF par livreur, avec les sommes à encaisser et une case de signature),
  **En route**, puis **Terminer** avec le nom de la personne qui a reçu et la somme encaissée. Une livraison
  terminée enregistre le retrait de la commande, comme au comptoir. **Échec** permet de replanifier.
- **Paramètres → Commandes → Collecte et livraison** : nombre de missions par créneau (0 = sans limite) et délai
  de réservation.

### 8 bis.5 Stock de consommables

**Finances → Stock** : un manager crée les articles suivis (**Nouvel article** : nom, catégorie, unité, seuil
d'alerte). Ensuite, tout le personnel enregistre :

- **Achat** : quantité et coût unitaire ; laissez **Enregistrer aussi la dépense** coché pour créer la dépense
  « Produits et consommables » (et cochez **Payé avec les espèces du tiroir** si l'argent sort de la caisse) ;
- **Consommer** (ou double-clic) : ce qui a été utilisé ; cochez **Perte ou casse** pour un produit abîmé ;
- **Inventaire** : la quantité réellement comptée remplace le stock théorique.

Un article au seuil passe **À racheter** et une notification « Stock bas » prévient le personnel. La colonne
**Reste env.** estime les jours de stock au rythme des 30 derniers jours.

### 8 bis.6 Factures normalisées

Sur le détail d'une commande, le bouton **Facture** produit une facture A4 conforme : raison sociale, NIU et RCCM du
pressing, client (ou compte entreprise) destinataire, lignes d'articles, total **TTC** ventilé en **HT** et **TVA**,
règlements, reste à payer et mentions légales. Le numéro (ex. **F-2026-000042**) est attribué à la première émission,
continu dans l'année et jamais réutilisé ; rééditer la facture redonne le même numéro. Une commande annulée n'est pas
facturable.

Réglages : **Paramètres → Boutique → Facturation**. Taux de TVA à 0 = prestataire non assujetti (la facture le
mentionne) ; les tarifs saisis restent des prix TTC.

### 8 bis.7 Articles non réclamés : avis et sortie

**Atelier → Vêtements non récupérés** liste les articles dont la date de retrait est dépassée. La colonne **Sortie**
indique où en est chaque article :

- **Avis à donner** : cliquez sur **Dernier avis** (message WhatsApp, e-mail ou SMS selon le choix du client, s'il a
  donné son accord) ou sur **Avis donné** si vous l'avez prévenu autrement (appel, visite, lettre : notez comment) ;
- **Dès le JJ/MM/AAAA** : le client a encore le temps de venir ;
- **Sortie possible** : le délai de garde (90 jours par défaut après la date prévue) et le délai après l'avis (15 jours
  par défaut) sont écoulés. Un manager clique sur **Sortie** : don (bénéficiaire obligatoire), vente (montant
  obligatoire) ou destruction, pour tout ou partie des pièces.

Une sortie est définitive. Elle apparaît dans le **Registre des sorties** (date, ticket, article, client, mode,
bénéficiaire, employé). Les deux délais se règlent dans **Paramètres → Commandes → Articles non réclamés**. Pensez à
les indiquer dans vos conditions de dépôt affichées au comptoir.

### 8 bis.8 Équipe et objectifs (managers)

**Administration → Équipe et objectifs** montre, pour le mois choisi, l'activité de chaque employé : dépôts
enregistrés, articles déposés, chiffre d'affaires de ses commandes, encaissements saisis (remboursements déduits),
retraits remis et panier moyen. Chaque opération compte pour l'employé connecté qui l'a saisie.

Double-cliquez sur un employé (ou **Objectifs**) pour fixer ses objectifs mensuels : nombre de dépôts et chiffre
d'affaires (0 = aucun objectif). La colonne **Avancement** compare le plus faible des deux à la part du mois écoulée :
**atteint**, **en bonne voie** ou **en retard**. Chaque employé peut consulter son propre avancement
(`/api/productivity/me`), jamais celui de ses collègues.

### 8 bis.9 Rapport du soir au gérant

Le propriétaire n'est pas toujours au comptoir : chaque soir, le serveur peut lui envoyer par e-mail le **bilan de la
journée**, lisible sur téléphone : recette nette par mode de paiement, dépôts (nombre, articles, montant), retraits,
commandes prêtes et en retard, impayés, dépenses du jour, stock à racheter, réclamations et livraisons.

Réglages : **Paramètres → Commandes → Rapport du soir** (administrateur) : activer, 1 à 5 destinataires, heure d'envoi
(20 h par défaut). Le rapport part une seule fois par jour, à partir de cette heure, si l'envoi des e-mails est configuré
(Paramètres → Intégrations). **Envoyer le bilan du jour maintenant** permet de vérifier la réception.

## 9. Espace client web

### 9.1 Connexion

Le client se connecte sur `http://localhost:5181` avec son **téléphone** ou son **e-mail** et son mot de passe. Les liens **Mot de passe oublié** et **Réinitialiser** permettent de définir un nouveau mot de passe.

### 9.2 Tableau de bord et commandes

Une fois connecté, le client peut :

- consulter son tableau de bord ;
- voir ses commandes et le détail d'une commande ;
- télécharger le **reçu PDF** ;
- consulter ses points de fidélité ;
- modifier son profil et son mot de passe ;
- payer le solde en ligne ;
- laisser un avis ;
- se désabonner des rappels ;
- contacter le pressing.

### 9.3 Suivi sans compte

La page **Suivi** permet de suivre une commande à partir de son ticket. La page **Payer** permet de payer le solde à partir d'un lien ou d'un QR code, sans créer de compte.

### 9.4 Consentement et désabonnement

Le client choisit son canal de rappel dans son profil : aucun, WhatsApp ou e-mail. Ce choix est enregistré avec une date et vaut consentement. La page **Désabonnement** permet de retirer ce consentement. Un client peut aussi répondre « STOP » au message WhatsApp.

---

## 10. Administration

### 10.0 Mise en service (assistant de première installation)

À la première connexion de l'administrateur sur une installation neuve, l'**assistant de mise en service** s'ouvre :

1. **Votre boutique** : nom commercial (obligatoire), raison sociale, adresse, ville, téléphone, e-mail ;
2. **Monnaie et fiscalité** : devise, taux de TVA (0 = non assujetti), NIU, RCCM ;
3. **Tarifs** : relever ou baisser tous les tarifs types d'un pourcentage (arrondi à la dizaine) ;
4. **Impression** : imprimante de tickets 80 mm installée sur le poste, format des reçus PDF ;
5. **Sécurité** : nouveau mot de passe administrateur (fortement conseillé si l'avertissement s'affiche).

**Plus tard** ferme l'assistant sans le reproposer. Il reste disponible dans **Paramètres → Boutique → Relancer
l'assistant de mise en service**. Une installation qui a déjà enregistré des dépôts ne le voit jamais s'ouvrir seul.

### 10.1 Personnel (administrateur uniquement)

L'écran **Personnel** permet de :

- créer un membre du personnel (**Créer le compte**) avec nom complet, identifiant, e-mail, rôle, mot de passe et confirmation ;
- modifier un compte (nom, identifiant, e-mail, rôle, **Compte actif**) ;
- réinitialiser un mot de passe (**Réinitialiser**) ;
- déverrouiller un compte bloqué ;
- réinitialiser la double authentification d'un manager (téléphone perdu).

Un utilisateur ne peut pas désactiver son propre compte ni retirer son propre rôle d'administrateur.

### 10.2 Paramètres

Les paramètres sont organisés en onglets :

| Onglet | Contenu |
| --- | --- |
| **Boutique** | nom commercial, raison sociale, adresse, ville, téléphone, WhatsApp, e-mail, devise, slogan, horaires, pied de page des reçus, **facturation** (TVA, NIU, RCCM, préfixe des numéros, mentions légales) |
| **Commandes** | délai par défaut, délai express, remise maximum, retrait avec solde, capacité journalière de l'atelier |
| **Fidélité** | activation, montant pour 1 point, valeur d'un point |
| **E-mails** | notifications, confirmation de dépôt, commande prête, reçu, e-mail de test, journal des envois et renvoi |
| **Reçus** | format du papier (A4, A5, ticket 80 mm), QR code, code-barres, imprimante ticket, tiroir-caisse, ticket de test |
| **Sécurité** | double authentification des managers, règle de verrouillage |
| **Sauvegardes** | sauvegarde manuelle, liste des sauvegardes, dossier |
| **Journal d'audit** | recherche dans les actions journalisées |
| **Messages de rappel** | objet et texte de chaque rappel (prête, non récupérée à 3/7/14 jours, solde, échéance), variables `{prenom}`, `{ticket}`, `{solde}`… avec aperçu et « Rétablir le texte d'origine » |
| **Serveur et webhooks** | mode du poste, adresses des webhooks CamerPay et SasPay |
| **Licence** | état (essai, active, échéance), code d'installation à transmettre au revendeur, import de la licence (fichier `.lic` ou clé collée), postes actifs et libération d'un poste |

### 10.3 Importer vos clients depuis Excel

Dans **Clients**, un manager ou un administrateur clique sur **Importer (Excel/CSV)** et choisit un fichier enregistré depuis Excel au format CSV (« CSV UTF-8 » ou « CSV (séparateur : point-virgule) »). La première ligne doit contenir les titres : **Prénom** (ou **Nom complet**) et **Téléphone** sont obligatoires ; **Nom**, **WhatsApp**, **E-mail**, **Adresse** ou **Quartier**, **Notes** sont facultatifs.

Le logiciel affiche d'abord une **simulation** (clients à créer, doublons ignorés, lignes en erreur avec leur motif), puis importe après confirmation. Les clients importés ne reçoivent pas de rappels tant qu'ils n'ont pas donné leur consentement.

### 10.3 bis Identité visuelle (logo et couleurs)

**Paramètres → Boutique → Identité visuelle** (administrateur) : **Choisir un logo…** (PNG ou JPEG, carré de préférence,
1 Mo au plus), **couleur principale** (boutons, accents, site, reçus) et **couleur sombre** (en-tête du site), avec un
sélecteur de couleur et un aperçu. Le logo et les couleurs s'appliquent aussitôt au Desktop, et sous deux minutes au
site client ; les reçus PDF et les tickets portent le nom et le logo de votre pressing.

### 10.4 Intégrations : paiements, e-mails, WhatsApp, SMS

**Paramètres → Intégrations** (administrateur) regroupe les comptes du pressing :

- **Paiements** : moyens proposés (camerpay, saspay, saspay-link, simulated), jeton et secret CamerPay, environnement,
  clé et secret SasPay, lien de paiement fixe, adresse publique de l'API ;
- **E-mails** : serveur SMTP, port, adresse d'envoi, mot de passe d'application, rappels automatiques ;
- **WhatsApp** : fournisseur (greenapi, meta, simulated), indicatif par défaut, identifiants GREEN-API ou Meta ;
- **SMS** : SMS de secours (none, simulated, http), adresse et clé de la passerelle de votre agrégateur, nom d'expéditeur
  (11 lettres ou chiffres) ;
- **Serveur** : tunnel ngrok et son jeton.

Les champs marqués 🔒 sont des secrets : ils ne sont jamais réaffichés ; laissez-les vides pour les conserver.
Cliquez sur **Enregistrer les intégrations**, puis **Redémarrer le serveur** (sur le poste serveur) pour les appliquer.
**WhatsApp de test**, **SMS de test** et **E-mail de test** vérifient la configuration en cours.

### 10.5 Commandes vocales

Appuyez sur **F9** (ou le bouton micro de l'en-tête), parlez, puis appuyez à nouveau sur **F9** (arrêt automatique
après 15 secondes). Exemples : « Ouvre les commandes », « Va dans la caisse », « Cherche Kamga », « Ouvre le ticket 42 »,
« Nouvelle dépense », « Nouveau client », « Actualise », « Aide ». Toute autre phrase (« deux chemises et un costume pour
Awa, express ») ouvre un **dépôt pré-rempli** à vérifier avant validation. La reconnaissance se fait sur le serveur,
sans Internet (assistant vocal local, édition Entreprise ou essai).

### 10.6 Licence

Le setup demande une **clé d'activation officielle** (clé d'essai de 30 jours ou licence achetée) : il affiche le
**code d'installation** de l'ordinateur, que vous transmettez à votre revendeur, puis vérifie la clé reçue avant
d'installer. Pour renouveler ou changer de licence ensuite :

1. **Paramètres → Licence** : copiez le **code d'installation** (forme `XXXX-XXXX-XXXX-XXXX`) et transmettez-le à votre revendeur.
2. Vous recevez un fichier `.lic` ou une clé texte : cliquez sur **Importer un fichier .lic…** ou copiez la clé puis **Coller la clé**.

Un bandeau prévient en fin d'essai, 30 jours avant l'échéance et pendant les 15 jours de grâce. Sans licence valide, le logiciel passe en **mode restreint** : vous consultez, encaissez et remettez les commandes en cours, mais vous n'enregistrez plus de nouveaux dépôts ni de nouveaux clients. Si le nombre de postes de votre édition est atteint, libérez un poste inutilisé dans la liste **Postes actifs**.

Les paramètres sont en **lecture seule pour les managers**, sauf la **capacité journalière de l'atelier**. Seuls les administrateurs peuvent modifier les autres valeurs.

### 10.3 Rapports

L'écran **Rapports** (manager ou administrateur) affiche les statistiques sur une période (30 derniers jours par défaut) et permet d'exporter un fichier **CSV**.

### 10.4 Promotions

L'écran **Promotions** (manager ou administrateur) permet de créer et gérer les codes promotionnels utilisés au dépôt.

---

## 11. Sécurité et sauvegardes

### 11.1 Journal d'audit

Toutes les opérations sensibles sont inscrites dans le **Journal d'audit** : scans, annulations de scan, ajouts et suppressions de photos, clôtures de caisse, rappels, changements de paramètres, gestion des comptes, activation ou désactivation de la 2FA, etc. Le journal est consultable par un administrateur.

### 11.2 Sauvegardes

- Une sauvegarde **automatique vérifiée** de la base est faite **une fois par jour**, à partir de l'heure définie par `BACKUP_HOUR` (22 h par défaut).
- Les sauvegardes automatiques sont conservées `BACKUP_RETENTION_DAYS` jours (30 par défaut).
- Une **copie secondaire** peut être faite sur un autre disque, une clé USB ou un dossier synchronisé (`BACKUP_COPY_PATH`).
- La **sauvegarde manuelle** reste disponible dans **Paramètres → Sauvegardes → Sauvegarder maintenant**.
- Les sauvegardes manuelles ne sont jamais supprimées automatiquement.
- Les **photos** ne sont pas dans la sauvegarde de la base : copiez le dossier des photos séparément.

### 11.3 Bonnes pratiques

- Laissez PostgreSQL écouter uniquement sur `127.0.0.1` ; ne partagez pas le dossier `pgsql-data` via un dossier réseau SMB.
- Placez les sauvegardes sur un support différent de la base ; les dossiers, eux, doivent rester sur un disque local.
- Ne communiquez jamais les secrets du `.env` (jetons de paiement, clés WhatsApp, mot de passe SMTP).
- En production : `ASPNETCORE_ENVIRONMENT=Production`, `PRESSING_SEED_DEMO=false`, mot de passe administrateur unique.

---

## 12. Dépannage

| Problème | Solution |
| --- | --- |
| « L'API ne répond pas encore » au démarrage | lire `logs\api.err.log` ; vérifier que le port 5180 n'est pas déjà pris (`.\scripts\stop.ps1`) |
| Compilation : fichier verrouillé par `Pressing.Api` ou `Pressing.Desktop` | une instance tourne encore : `.\scripts\stop.ps1` puis recompiler |
| Le site affiche « service momentanément indisponible » | l'API est arrêtée : relancer `start.ps1` ; les formulaires saisis sont conservés |
| `dotnet` introuvable ou « SDK not found » | installer le .NET SDK 10+ puis rouvrir le terminal |
| PowerShell refuse les scripts | `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned` |
| Les e-mails ne partent pas | vérifier `EMAIL_PROVIDER` ; en mode `simulated`, les messages sont visibles dans **Paramètres → E-mails** ; utiliser l'e-mail de test |
| Les rappels WhatsApp ne partent pas | vérifier `WHATSAPP_PROVIDER`, le consentement du client et, avec Meta, les modèles approuvés hors de la fenêtre de 24 h |
| Le QR code de paiement n'aboutit pas | vérifier `PAYMENT_PROVIDERS` et les identifiants du fournisseur ; sans webhook public, la relecture automatique fonctionne toutes les 2 minutes |
| Le bouton **Ticket 80 mm** ne fait rien | renseigner le nom exact de l'imprimante dans **Paramètres → Reçus → Imprimante ticket 80 mm** |
| Une clôture de caisse est refusée | une clôture validée existe déjà pour ce jour ; une clôture validée n'est plus modifiable |
| Un retrait avec solde est refusé | activer **Retrait avec solde** dans **Paramètres → Commandes** si la règle le permet |
| Un manager ne peut pas se connecter | vérifier la double authentification ; en cas de téléphone perdu, un administrateur réinitialise la 2FA depuis **Personnel** |
| Un compte est bloqué | 5 échecs = 15 minutes ; un administrateur peut déverrouiller depuis **Personnel** |

Pour les journaux : dossier `logs\` (`api.log`, `api.err.log`, `web.log`, `web.err.log`).

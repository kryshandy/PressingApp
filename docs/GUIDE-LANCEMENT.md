# Pressing Éclat : guide de lancement

Ce guide explique **comment mettre en service Pressing Éclat chez un pressing**, du setup à la première journée de
travail, puis comment gérer sa licence au quotidien. Il s'adresse à la personne qui installe (revendeur, technicien,
gérant du pressing).

- Pour vendre et produire les clés d'activation : [GUIDE-EDITEUR.md](GUIDE-EDITEUR.md).
- Pour comprendre le fonctionnement interne : [ARCHITECTURE.md](ARCHITECTURE.md).
- Pour l'utilisation détaillée de chaque écran : [GUIDE-UTILISATION.md](GUIDE-UTILISATION.md).

---

## 1. Ce qu'il faut avant de commencer

| Élément | Détail |
| --- | --- |
| **Un ordinateur serveur** | Windows 10 ou 11 (64 bits), 8 Go de mémoire conseillés, allumé pendant les heures d'ouverture. C'est lui qui garde la base de données. |
| **Les postes de caisse** (facultatif) | D'autres ordinateurs Windows sur le **même réseau** (Wi-Fi ou câble) que le serveur. |
| **Le setup** | `PressingEclat-Setup-<version>.exe` (≈ 140 Mo, tout est inclus : aucun .NET à installer). |
| **Une clé d'activation officielle** | Fichier `.lic` ou texte reçu du revendeur : clé d'essai (30 jours) ou licence achetée. |
| **Facultatif** | Imprimante de tickets 80 mm, douchette code-barres USB, tiroir-caisse ; comptes CamerPay / SasPay, messagerie SMTP, WhatsApp (GREEN-API ou Meta). |

> **Sans clé d'activation valide, le setup n'installe rien.** Commencez par obtenir le code d'installation (étape 2.3)
> et transmettez-le au revendeur si votre clé doit être liée à cet ordinateur.

## 2. Installer le serveur

1. Lancez `PressingEclat-Setup-<version>.exe` sur l'ordinateur serveur.
2. Lisez et **acceptez le contrat de licence**, choisissez le dossier d'installation.
3. **Rôle de cet ordinateur** : choisissez *Serveur du pressing*.
4. **Activation** : le setup affiche le **code d'installation** de l'ordinateur (forme `XXXX-XXXX-XXXX-XXXX`).
   - Si vous n'avez pas encore de clé, copiez ce code (sélectionnez-le, Ctrl+C) et envoyez-le au revendeur.
   - Collez la clé reçue, ou cliquez sur **Charger un fichier .lic…**, puis **Suivant**.
   - Le setup vérifie la signature de l'éditeur, l'échéance et que la clé correspond à cet ordinateur. En cas de refus,
     le message explique pourquoi (clé modifiée, expirée, révoquée ou destinée à un autre ordinateur).
5. **Configuration du serveur** :
   - si vous avez le fichier `.env` d'une installation existante, choisissez-le (les pages suivantes sont passées) ;
   - sinon, renseignez la **configuration avancée**, tout est facultatif et modifiable plus tard :
     - *Paiements* : moyens proposés (`camerpay`, `saspay`, `saspay-link`, `simulated`), jetons CamerPay et SasPay ;
     - *E-mails* : serveur SMTP, port, adresse et **mot de passe d'application** (pas le mot de passe habituel) ;
     - *WhatsApp* : fournisseur (`greenapi`, `meta` ou `simulated`), indicatif (237), identifiants GREEN-API.
6. Terminez l'installation et lancez **Pressing Éclat**.

L'installeur a déjà déployé le serveur PostgreSQL local (service Windows `PressingEclatPostgres`) et créé la base.
Au premier lancement, l'API applique les migrations puis démarre (port **5180**), le site client (port **5181**) et,
s'il est activé, le tunnel ngrok pour les paiements en ligne. L'écran de connexion apparaît ensuite.

**Premier compte** : `admin`, avec le mot de passe défini par l'installateur (`PRESSING_ADMIN_PASSWORD` dans le `.env`,
sinon `Admin@2026!`). **Changez-le immédiatement** dans *Mon compte*.

### Pare-feu Windows (si des postes de caisse se connectent)

Autorisez les ports 5180 (API) et 5181 (site) sur le serveur, en PowerShell **administrateur** :

```powershell
New-NetFirewallRule -DisplayName "Pressing Eclat API" -Direction Inbound -Protocol TCP -LocalPort 5180 -Action Allow
```

```powershell
New-NetFirewallRule -DisplayName "Pressing Eclat site" -Direction Inbound -Protocol TCP -LocalPort 5181 -Action Allow
```

## 3. Installer un poste de caisse

1. Lancez le même setup sur le poste.
2. **Rôle** : *Poste de caisse connecté au serveur* ; indiquez l'**adresse IP du serveur** (affichée sur le serveur dans
   *Paramètres → Serveur et webhooks*) et le port **5180**.
3. **Activation** : collez la même clé que le serveur (pour un poste, la clé est vérifiée mais n'a pas besoin d'être
   liée à cet ordinateur).
4. Lancez Pressing Éclat et connectez-vous.

Le nombre de postes est limité par l'édition (Essentiel : 1, Pro : 3, Entreprise : illimité). Au-delà, la connexion
d'un nouveau poste est refusée : un administrateur peut libérer un poste inutilisé (*Paramètres → Licence → Postes actifs*).

## 4. Personnaliser le pressing (première heure)

| À faire | Où |
| --- | --- |
| Nom, adresse, téléphone, horaires, slogan | Paramètres → Boutique |
| **Logo et couleurs du pressing** | Paramètres → Boutique → Identité visuelle |
| Tarifs (catégories × services, express) | Tarifs |
| Comptes des employés (caissier, manager) | Personnel |
| Clients existants (fichier Excel) | Clients → **Importer (Excel/CSV)** |
| Paiements, e-mails, WhatsApp | Paramètres → **Intégrations**, puis **Redémarrer le serveur** |
| Messages de rappel (votre ton) | Paramètres → Messages de rappel |
| Imprimante de tickets, format des reçus | Paramètres → Reçus |
| Sauvegardes (vérifier le dossier, faire un essai) | Paramètres → Sauvegardes |

Le logo et les couleurs s'appliquent aussitôt au Desktop, au site client (sous deux minutes) et aux reçus.

## 5. Gérer la licence au quotidien

### Où voir l'état de la licence

*Paramètres → Licence* (administrateur) affiche : l'édition, le titulaire, le numéro de licence, l'échéance, les postes
actifs et les fonctions incluses. Un **bandeau** apparaît dans la fenêtre principale :

| Situation | Ce qui se passe |
| --- | --- |
| Essai : 14 jours ou moins restants | Bandeau bleu « Version d'essai : N jours restants » |
| Licence active, échéance dans 30 jours ou moins | Bandeau orange « Pensez à la renouveler » |
| Licence échue depuis 15 jours ou moins (**grâce**) | Bandeau rouge, tout fonctionne encore |
| Au-delà (**mode restreint**) | Consultation, encaissements, retraits et clôture de caisse restent possibles ; **nouveaux dépôts et nouveaux clients bloqués** ; site client, paiements en ligne, WhatsApp et assistant désactivés |

Les données ne sont **jamais** bloquées ni supprimées : le pressing peut toujours rendre les vêtements de ses clients.

### Renouveler ou changer d'édition

1. *Paramètres → Licence* : copiez le **code d'installation** et transmettez-le au revendeur avec votre demande.
2. Vous recevez une nouvelle clé (fichier `.lic` ou texte).
3. Cliquez sur **Importer un fichier .lic…** ou copiez la clé puis **Coller la clé**. La nouvelle licence s'applique
   immédiatement, sans réinstallation.

### Changer d'ordinateur serveur

Le code d'installation change avec l'ordinateur (et si Windows est réinstallé). Demandez au revendeur une clé pour le
nouveau code, installez le setup sur le nouvel ordinateur, puis restaurez la dernière sauvegarde de la base (voir
README, section 7.2).

## 6. L'assistant vocal et les commandes vocales (édition Entreprise)

Les commandes vocales (F9 : « Ouvre les commandes », « Cherche Kamga »…) et le dépôt dicté utilisent des moteurs d'IA
**locaux** (Whisper pour la parole, un petit modèle de langage pour comprendre le dépôt). Ils **ne sont pas inclus dans
le setup** (≈ 1,5 Go de modèles) : ils s'installent une fois sur le **serveur**, depuis le dossier source du projet :

```powershell
.\tools\assistant\install.ps1
```

```powershell
.\tools\assistant\start-ai.ps1
```

Sans ces moteurs, le bouton micro indique que l'assistant n'est pas démarré ; tout le reste fonctionne normalement.

## 7. Où sont les fichiers

| Élément | Emplacement |
| --- | --- |
| Application | Dossier d'installation (par défaut `C:\Program Files\PressingEclat`) |
| Configuration du serveur (`.env`) | Dossier d'installation (conservé à la désinstallation) |
| Licence installée par le setup | `<dossier d'installation>\licence.lic` |
| Licence importée depuis l'application | `PRESSING_DATA_DIR` (`licence.lic`, prioritaire) |
| Base de données | serveur PostgreSQL local, service `PressingEclatPostgres` ; données dans `C:\ProgramData\PressingEclat\pgsql-data` |
| Sauvegardes | `PRESSING_BACKUP_PATH`, par défaut `C:\ProgramData\PressingEclat\Backups` |
| Logo de l'enseigne | `PRESSING_DATA_DIR\Branding` |
| Rôle du poste (`poste.json`) | `%LOCALAPPDATA%\PressingEclat\poste.json` |

## 8. Installation automatisée (parc de postes)

Le setup accepte une installation silencieuse :

```powershell
.\PressingEclat-Setup-3.1.0.exe /VERYSILENT /CLE="C:\cles\licence.lic" /ROLE=serveur
```

```powershell
.\PressingEclat-Setup-3.1.0.exe /VERYSILENT /CLE="C:\cles\licence.lic" /ROLE=client /SERVEUR=192.168.1.10 /PORT=5180
```

Code de retour `0` : installé ; autre valeur : refusé (clé invalide, par exemple). Ajoutez `/LOG="C:\setup.log"` pour un
journal.

## 9. Dépannage rapide

| Symptôme | Cause probable | Solution |
| --- | --- | --- |
| « Clé d'activation refusée : … autre installation » | Clé liée à un autre ordinateur | Envoyer le code affiché par le setup au revendeur |
| « … a expiré » ou « … révoquée » | Clé échue ou retirée par l'éditeur | Contacter le revendeur |
| Un poste ne se connecte pas | Pare-feu ou mauvaise adresse IP | Ouvrir les ports 5180/5181 ; vérifier l'IP du serveur |
| « Nombre de postes atteint » | Quota de l'édition | Libérer un poste (Paramètres → Licence) ou changer d'édition |
| Pas d'e-mail, pas de WhatsApp | Intégrations non configurées ou non appliquées | Paramètres → Intégrations → Enregistrer → Redémarrer le serveur → message de test |
| Les paiements en ligne restent « en attente » | Webhook inaccessible | Activer ngrok (Intégrations → Serveur) ou une adresse https publique |

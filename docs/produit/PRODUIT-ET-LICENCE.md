# Pressing Éclat : produit, offre et licence

Document de référence du **product owner** : ce que l'on vend, à qui, à quel prix, et comment la licence protège la revente.
Toute évolution de l'offre ou des règles de licence commence par une mise à jour de ce document.

---

## 1. Le produit en une phrase

**Pressing Éclat est le logiciel de caisse, d'atelier et de relation client des pressings d'Afrique francophone.**
Il fonctionne sans Internet au comptoir, encaisse en espèces comme en Mobile Money, prévient les clients par WhatsApp
et e-mail, et leur offre un site de suivi et de paiement à l'enseigne du pressing.

### Pour qui

| Cible | Situation typique | Ce qui le décide |
| --- | --- | --- |
| **Pressing de quartier** (1 comptoir, 2 à 4 employés) | Cahier, carnet de tickets, impayés oubliés | Ticket imprimé, rappels automatiques, caisse juste le soir |
| **Pressing établi** (2–3 comptoirs ou 1 comptoir + atelier) | Vêtements perdus, clients qui appellent « c'est prêt ? » | Étiquettes et suivi atelier, site de suivi, WhatsApp, paiement Mobile Money |
| **Réseau / blanchisserie industrielle** (plusieurs postes, hôtels, entreprises) | Volume, contrôle des employés, reporting | Postes illimités, double authentification des managers, rapports, assistant vocal |

### Promesse (proposition de valeur)

1. **Zéro vêtement perdu** : ticket et étiquette à code-barres, chaque article suivi du dépôt au retrait.
2. **Moins d'impayés** : relances WhatsApp/e-mail automatiques et paiement Mobile Money à distance (lien ou QR code).
3. **Une caisse juste chaque soir** : clôture de caisse, écarts expliqués, historique inviolable (journal d'audit).
4. **Des clients qui reviennent** : fidélité, promotions, enquête de satisfaction, site à l'enseigne du pressing.
5. **Pensé pour le terrain** : fonctionne hors ligne sur le réseau local, en français, en FCFA, avec Orange Money et MTN MoMo.

### Ce qui nous différencie

- **Local d'abord** : le serveur tourne dans la boutique ; une coupure Internet n'arrête pas la caisse.
- **Mobile Money natif** (CamerPay, SasPay, lien fixe, QR code) au lieu d'un module bancaire importé.
- **WhatsApp**, canal réellement utilisé par les clients, et non le SMS seul.
- **Assistant vocal IA local** (édition Entreprise) : on dicte le dépôt, l'écran se remplit. Aucune donnée ne part dans le cloud.
- **Marque blanche** : le site, les tickets et les messages portent le nom, le logo et les couleurs du pressing.

---

## 2. Les éditions

Les modules sont fixés **dans la licence signée** ; l'application active ou masque les fonctions en conséquence.

| Fonction | Essentiel | Pro | Entreprise |
| --- | :---: | :---: | :---: |
| Postes de travail (Desktop) | 1 | 3 | Illimité |
| Dépôts, tickets, étiquettes, atelier, retraits | ✔ | ✔ | ✔ |
| Clients, fidélité, promotions | ✔ | ✔ | ✔ |
| Caisse, clôture, impayés, rapports | ✔ | ✔ | ✔ |
| Rappels et confirmations par e-mail | ✔ | ✔ | ✔ |
| Sécurité (rôles, double authentification managers, audit) | ✔ | ✔ | ✔ |
| Sauvegardes automatiques | ✔ | ✔ | ✔ |
| **Site client** à l'enseigne (suivi, compte, avis) | — | ✔ | ✔ |
| **Paiements en ligne** Mobile Money (CamerPay, SasPay, lien, QR) | — | ✔ | ✔ |
| **WhatsApp** (rappels, confirmations) | — | ✔ | ✔ |
| **Assistant vocal IA** local | — | — | ✔ |
| Support | E-mail, 72 h ouvrées | WhatsApp, 24 h ouvrées | Prioritaire, 4 h ouvrées + visite d'installation |

> La sécurité n'est jamais une option payante : rôles, double authentification et audit sont dans toutes les éditions.

### Tarifs de lancement (indicatifs, à valider commercialement)

| Édition | Abonnement annuel | Licence perpétuelle* | Mise en service |
| --- | ---: | ---: | ---: |
| Essentiel | 120 000 FCFA / an | 290 000 FCFA | 25 000 FCFA |
| Pro | 240 000 FCFA / an | 590 000 FCFA | 50 000 FCFA |
| Entreprise | sur devis (à partir de 480 000 FCFA / an) | sur devis | incluse |

\* La licence perpétuelle inclut 12 mois de mises à jour et de support ; au-delà, maintenance annuelle à 20 % du prix.
Poste supplémentaire (Pro) : 40 000 FCFA / an. **Essai gratuit 30 jours**, toutes fonctions (édition Entreprise), sans carte.

### Activation à l'installation

Le setup **n'installe rien sans clé d'activation officielle** : il affiche le code d'installation de l'ordinateur,
vérifie la clé saisie (signature de l'éditeur, échéance, code d'installation pour le serveur) puis enregistre la licence
(`{dossier d'installation}\licence.lic`, lue par l'API). Un essai passe aussi par une clé : l'éditeur délivre une
**clé d'essai officielle** de 30 jours (`tools/licence emettre --essai`). Installation silencieuse : `/CLE=…`.

### Parcours de vente

1. **Découverte** : site vitrine (`marketing/`), démonstration de 20 minutes avec le jeu de données de démonstration.
2. **Essai** : installation via le setup, 30 jours en édition Entreprise, rappel dans l'application à J-7, J-3 et J-1.
3. **Achat** : le client communique son **code d'installation** (écran Paramètres → Licence) ; l'éditeur émet la licence.
4. **Activation** : le client importe le fichier `.lic` (ou colle la clé) ; aucune connexion Internet n'est nécessaire.
5. **Renouvellement** : alerte 30 jours avant l'échéance ; 15 jours de grâce ensuite ; puis mode restreint.

---

## 3. Licence : principe

### Format

Une licence est un texte signé, qu'on peut envoyer par fichier `.lic`, e-mail ou WhatsApp :

```
PRESSING-ECLAT-LICENCE-1
<charge utile JSON en base64url>.<signature ECDSA P-256 / SHA-256 en base64url>
```

Charge utile :

```json
{
  "id": "PE-2026-0042",
  "customer": "Pressing La Rosée SARL",
  "edition": "pro",
  "stations": 3,
  "modules": ["portal", "online-payments", "whatsapp"],
  "issuedAt": "2026-12-02",
  "expiresAt": "2027-12-31",
  "installation": "7KQ2-M9XD-4TPA-R3VW"
}
```

- `expiresAt` absent = licence perpétuelle. `installation` absent = licence non liée à une machine (déconseillé, réservé
  aux licences de démonstration).
- `modules` est dérivé de l'édition à l'émission ; il peut être enrichi (option vendue à part).

### Pourquoi la revente est contrôlée

| Tentative | Ce qui se passe |
| --- | --- |
| Modifier la licence (édition, date, postes) | La signature ne correspond plus : licence refusée. |
| Fabriquer une licence | Impossible sans la **clé privée**, qui n'existe que sur le poste de l'éditeur. |
| Copier la licence sur un autre serveur | Le **code d'installation** de l'autre machine est différent : licence refusée. |
| Revendre le setup à un autre pressing | Il démarre en essai 30 jours puis en mode restreint : il doit acheter sa licence. |
| Brancher plus de postes que prévu | La connexion d'un poste au-delà du quota est refusée (l'administrateur peut libérer un poste). |
| Réinitialiser l'essai en supprimant la base | Toutes les données sont perdues, et la date de début d'essai est aussi conservée hors de la base. |

### Code d'installation

`SHA-256("pressing-eclat|" + MachineGuid Windows + "|" + nom de la machine)`, réduit à 80 bits et affiché
`XXXX-XXXX-XXXX-XXXX` (alphabet sans caractères ambigus). Il ne révèle rien de la machine et change si Windows est
réinstallé : la licence est alors réémise gratuitement (procédure de support).

### États de licence et comportement

| État | Condition | Comportement |
| --- | --- | --- |
| `Trial` | Aucune licence, essai < 30 jours | Tout est actif ; bandeau « Essai : N jours restants ». |
| `Active` | Licence valide | Modules de l'édition ; alerte 30 jours avant l'échéance. |
| `Grace` | Échéance dépassée depuis ≤ 15 jours | Tout reste actif ; bandeau rouge « Renouvelez votre licence ». |
| `Restricted` | Essai terminé, licence expirée depuis > 15 jours, ou licence invalide | **Mode restreint** (ci-dessous). |

**Mode restreint** : consultation, retraits, encaissements des commandes existantes, clôture de caisse, sauvegardes et
export restent possibles. Bloqués : **nouveaux dépôts**, nouveaux clients, modules premium (site, paiements en ligne,
WhatsApp, assistant). Les données ne sont jamais verrouillées ni supprimées : on ne prend pas en otage les vêtements
des clients du pressing.

Un module absent de l'édition répond par **HTTP 402** avec un message lisible (« Fonction incluse dans l'édition Pro »).

### Postes

Chaque Desktop possède un identifiant de poste aléatoire (enregistré dans `poste.json`) envoyé à la connexion
(`X-Pressing-Station`). Le serveur retient les postes vus dans les 30 derniers jours ; au-delà du quota, la connexion
d'un **nouveau** poste est refusée. L'administrateur voit la liste des postes et peut en libérer un.

---

## 4. Outil d'émission (côté éditeur uniquement)

`tools/licence` (projet console, **jamais livré aux clients**) :

```powershell
dotnet run --project tools/licence -- cle            # crée la paire de clés (une seule fois)
dotnet run --project tools/licence -- emettre --client "Pressing La Rosée SARL" --edition pro --postes 3 `
    --expire 2027-12-31 --installation 7KQ2-M9XD-4TPA-R3VW --sortie PE-2026-0042.lic
dotnet run --project tools/licence -- verifier PE-2026-0042.lic
```

- La **clé privée** est enregistrée dans `%APPDATA%\PressingEclat-Editeur\licence-privee.pem`, hors du dépôt
  (`*.pem` est ignoré par Git). **La sauvegarder sur deux supports hors ligne** : la perdre empêche d'émettre de
  nouvelles licences compatibles ; la divulguer permet à n'importe qui d'en fabriquer.
- La **clé publique** est compilée dans `Pressing.Core` (`LicenseKeys.PublicKeyPem`).
- Chaque licence émise est ajoutée au registre `%APPDATA%\PressingEclat-Editeur\registre-licences.csv`.

### Superviser les licences (console éditeur)

```powershell
dotnet run --project tools/licence -- liste        # toutes les licences et leur état
dotnet run --project tools/licence -- stats        # éditions, à renouveler, expirées, essais convertis
dotnet run --project tools/licence -- tableau      # tableau de bord HTML (ouvert dans le navigateur)
dotnet run --project tools/licence -- renouveler PE-2026-0042 [--expire 2028-12-31] [--edition entreprise]
dotnet run --project tools/licence -- revoquer PE-2026-0042 --motif "Impayé"   # depuis la racine du dépôt
```

| Fichier (dans `%APPDATA%\PressingEclat-Editeur`) | Rôle |
| --- | --- |
| `licence-privee.pem` | Clé de signature : **secrète**, à sauvegarder hors ligne en deux exemplaires |
| `registre-licences.csv` | Toutes les licences émises (une ligne par émission ; la plus récente vaut pour un numéro) |
| `revocations.csv` | Licences révoquées, date et motif |
| `tableau-licences.html` | Tableau de bord généré par `tableau` |
| `licences\` | Copies des clés remises (conseillé : une par client) |

**Révocation** : `revoquer` inscrit la licence dans `revocations.csv` et, lancé depuis la racine du dépôt, dans
`src/Pressing.Core/Licensing/revocations.txt`, compilé dans l'application : la licence est refusée par **la version
suivante** (application et setup). Une installation qui ne se met jamais à jour n'est pas atteinte : c'est la limite du
modèle hors ligne (voir ci-dessous).

### Comment on fait habituellement (et où en est Pressing Éclat)

| Modèle | Principe | Ce que l'éditeur voit | Pour Pressing Éclat |
| --- | --- | --- | --- |
| **Clé signée hors ligne** (actuel) | La clé contient l'édition, l'échéance et l'ordinateur, signés par l'éditeur ; l'application vérifie seule | Ce qu'il a vendu (registre), pas l'usage réel | Adapté aux pressings sans Internet fiable ; aucun serveur à exploiter |
| **Activation en ligne** | À l'installation, l'application envoie clé + code d'installation à un serveur d'activation qui répond par une licence signée | Activations réelles par client, nombre de machines, version installée | Évolution v3.2 : un petit service web (ou un service du marché : Keygen, Cryptlex, LicenseSpring) |
| **Contrôle périodique** (« heartbeat ») | L'application vérifie sa licence en ligne tous les N jours, tolère une absence de réseau limitée (ex. 30 jours) | Usage, révocation et transfert immédiats | À combiner avec l'activation en ligne, en gardant le fonctionnement hors ligne |
| **Abonnement SaaS** | Le logiciel est hébergé ; l'accès s'arrête avec l'abonnement | Tout, en temps réel | Version hébergée multi-pressings (feuille de route, priorité 3) |

Recommandation : garder la clé signée (déjà en place, fonctionne hors ligne) et ajouter un **serveur d'activation**
léger quand le parc dépasse quelques dizaines de clients. Le format de licence actuel reste valable : le serveur
signe simplement les licences à la place de l'outil, enregistre chaque activation (client, code d'installation, date,
version) et publie la liste de révocation que l'application consulte quand Internet est disponible.

## 5. Limites assumées et évolutions

- Un logiciel .NET peut être décompilé et modifié par un attaquant déterminé : la licence protège contre la revente
  ordinaire, pas contre un piratage outillé. Mesures complémentaires possibles : obfuscation (ConfuserEx, Dotfuscator),
  signature Authenticode du setup, vérification en ligne périodique.
- **Évolution prévue (v3.1)** : serveur d'activation en ligne (révocation, transfert de licence en libre-service,
  facturation récurrente Mobile Money). Le format de licence actuel reste compatible : la vérification en ligne s'ajoute.

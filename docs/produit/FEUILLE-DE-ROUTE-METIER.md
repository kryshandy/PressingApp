# Pressing Éclat : couverture métier et feuille de route

Analyse **product owner** : ce que le logiciel couvre du métier de pressing, ce qui a été ajouté pour la version
commerciale, et ce qu'il reste à construire, classé par valeur pour le client et par effort.

## 1. Couverture actuelle (version 3.x)

| Activité du pressing | Couverture | Où |
| --- | --- | --- |
| Dépôt au comptoir (articles, services, express, livraison, remise, promo, fidélité, acompte) | ✅ Complet | Desktop › Nouveau dépôt |
| Dépôt dicté à la voix | ✅ Entreprise | Assistant vocal IA local |
| Ticket client, étiquettes code-barres, reçu PDF, impression thermique | ✅ | Desktop, API |
| Atelier : scan, statuts par article, charge prévisionnelle, photos (taches, défauts) | ✅ | Desktop › Atelier |
| Retrait (total ou partiel), solde, contrôle du solde au retrait | ✅ | Desktop › Retraits |
| Encaissement multi-moyens, remboursement, impayés | ✅ | Caisse, Impayés |
| Paiement Mobile Money à distance (CamerPay, SasPay, lien fixe, QR code) | ✅ Pro | Site, Desktop |
| Clôture de caisse quotidienne, écarts justifiés, PDF | ✅ | Caisse |
| **Dépenses et résultat du mois** | ✅ **Nouveau** | Finances › Dépenses |
| Clients, historique, fidélité, accès web | ✅ | Clients |
| **Import des clients depuis Excel / CSV** | ✅ **Nouveau** | Clients › Importer |
| Rappels automatiques e-mail et WhatsApp (prête, J3/J7/J14, solde, échéance) | ✅ | Rappels |
| **Messages de rappel personnalisables** | ✅ **Nouveau** | Paramètres › Messages de rappel |
| Site à l'enseigne : suivi, compte client, paiement, avis | ✅ Pro | Site web |
| Enquête de satisfaction | ✅ | Rapports, tableau de bord |
| Rapports, export CSV | ✅ | Rapports |
| Rôles, double authentification des managers, journal d'audit | ✅ | Personnel, Paramètres |
| Sauvegardes automatiques et vérifiées | ✅ | Paramètres › Sauvegardes |
| **Licence, éditions, essai, postes** | ✅ **Nouveau** | Paramètres › Licence |

## 2. Feuille de route proposée

Effort : S ≈ 1–3 jours, M ≈ 1–2 semaines, L ≈ 3–6 semaines (une personne).

### Priorité 1 : ce que les prospects demanderont en démonstration

| # | Fonction | Pourquoi | Édition | Effort |
| --- | --- | --- | --- | --- |
| 1 | ✅ **Tarification au kilo** (linge de maison, « machine ») : **livré** (prix au kilo, poids minimum, pesée au dépôt) | Très courant en Afrique | Toutes | M |
| 2 | ✅ **Comptes entreprises** (hôtels, restaurants, cliniques) : remise négociée, dépôts sur compte, **facture mensuelle groupée** : **livré** | Clients à fort volume, paiement à 30 jours | Pro | M |
| 3 | **Réclamations et incidents** (article abîmé, perdu, retard) : déclaration, photos, décision, geste commercial | Protège la réputation, trace les litiges | Toutes | S |
| 4 | ✅ **Tournées de collecte et livraison** : créneaux, livreur assigné, preuve de livraison (signature/photo), frais par zone : **livré** | La livraison est le premier argument des pressings qui grandissent | Pro | L |
| 5 | ✅ **Forfaits et abonnements prépayés** (ex. carnet de 10 costumes) avec solde client : **livré** (porte-monnaie + forfaits) | Trésorerie d'avance, fidélisation | Pro | M |

### Priorité 2 : pilotage et croissance

| # | Fonction | Pourquoi | Édition | Effort |
| --- | --- | --- | --- | --- |
| 6 | ✅ **Stock de consommables** (détergents, cintres, housses) relié aux dépenses, alerte de seuil : **livré** | Éviter les ruptures, connaître le coût par article | Pro | M |
| 7 | **Multi-boutiques** (un serveur, plusieurs comptoirs ou une franchise), rapports consolidés | Réseaux et franchises | Entreprise | L |
| 8 | ✅ **Articles non réclamés** : politique (ex. 90 jours), liste, mise en don ou vente, trace légale : **livré** | Libère l'espace, obligation d'information | Toutes | S |
| 9 | ✅ **Objectifs et productivité** par employé (articles traités, dépôts, ventes) : **livré** | Primes, management | Entreprise | S |
| 10 | ✅ **SMS** en secours de WhatsApp (Orange, MTN, agrégateur local) : **livré** (passerelle HTTP générique) | Clients sans smartphone | Pro | S |
| 11 | ✅ **Factures normalisées** (TVA, mentions légales, numérotation fiscale) : **livré** | Clients entreprises, conformité | Toutes | S |
| 12 | **Tableau de bord mobile** du gérant (lecture seule, PWA) ; en attendant : ✅ **rapport du soir par e-mail** livré | Le propriétaire n'est pas au comptoir | Pro | M |

### Priorité 3 : plateforme commerciale

| # | Fonction | Pourquoi | Effort |
| --- | --- | --- | --- |
| 13 | **Serveur d'activation en ligne** : révocation, transfert de licence, renouvellement payé en Mobile Money | Revente maîtrisée, encaissement récurrent | L |
| 14 | ✅ **Assistant de première installation** (nom, logo, tarifs types, imprimante, premier utilisateur) : **livré** | Mise en service en 15 minutes sans technicien | M |
| 15 | **Mises à jour automatiques** (canal stable, sauvegarde avant mise à jour) | Parc client à jour sans déplacement | M |
| 16 | **Signature Authenticode** du setup et des exécutables | Pas d'alerte Windows SmartScreen chez le client | S (+ certificat) |
| 17 | Version **hébergée (SaaS cloud)** multi-locataires | Pressings sans serveur sur place | L+ |

## 3. Indicateurs produit à suivre

- **Activation** : essais installés → licences achetées (objectif ≥ 25 % à 30 jours).
- **Usage** : dépôts par jour et par poste ; part des commandes avec rappel envoyé ; taux de paiement en ligne.
- **Rétention** : renouvellements annuels (objectif ≥ 85 %).
- **Valeur client** : baisse des impayés et des vêtements non réclamés après 3 mois d'utilisation.

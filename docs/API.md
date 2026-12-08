# Contrat de l'API — Pressing Éclat version 2.0.0

Ce document est **la référence** entre l'API (`src/Pressing.Api`), la bibliothèque cliente
(`src/Pressing.Client`), le site web (`src/Pressing.Web`) et l'application Desktop
(`src/Pressing.Desktop`). Toute nouvelle route doit y être ajoutée **dans la même PR**.

## Conventions

- Base publique : `http://localhost:5180` par défaut (variable `PRESSING_PUBLIC_API_URL`, utilisée par le Desktop et le site).
  L'adresse d'écoute du serveur est `PRESSING_API_URL` (`http://0.0.0.0:5180` par défaut) : derrière un reverse proxy,
  l'API peut écouter en HTTP interne alors que les clients appellent une URL HTTPS publique. Les deux variables ne sont
  pas interchangeables.
- JSON en camelCase, **énumérations sérialisées en texte** (`"WashAndIron"`, `"Ready"`…) via `JsonStringEnumConverter`.
- Dates : `DateTime` en heure locale du serveur, format ISO 8601. Elles peuvent comporter un décalage (`+01:00`) :
  les clients doivent les traiter comme de l'heure locale (ne pas convertir en UTC).
- IP des clients : derrière le site web ou un reverse proxy, `X-Forwarded-For` et `X-Forwarded-Proto` ne sont pris en
  compte que si l'appelant est de confiance (boucle locale, ou adresses listées dans `PRESSING_TRUSTED_PROXIES`).
  Un seul hop est accepté (`ForwardLimit = 1`) et `X-Real-IP` n'est pas lu. La limitation de débit (`429`) porte sur
  l'adresse corrigée ; `X-Forwarded-Proto` permet aussi de marquer le cookie `Secure` quand le public est en HTTPS.
- Connexions : 12 tentatives par minute et par adresse IP par défaut ; `PRESSING_AUTH_RATE_LIMIT` permet de configurer
  ce plafond.
- Authentification : `Authorization: Bearer <jwt>`. Le jeton contient la revendication `token_type` = `staff` ou `client`.
- Erreurs : `application/problem+json` (`ProblemDetails`) — le message lisible est dans `detail`
  (ou `message` pour les routes d'authentification / publiques).
  - `400` règle métier violée (`InvalidOperationException`, `ArgumentException`)
  - `401` non connecté · `403` rôle insuffisant · `404` introuvable · `409` conflit · `429` trop de requêtes.
- Politiques : `StaffOnly` (tout le personnel), `ManagerOrAdmin`, `AdminOnly`, `ClientOnly`.
- Tous les DTO sont dans `src/Pressing.Core/Dtos`.

## Découverte de l'API (anonyme)

| Méthode | Route | Paramètres / corps | Réponse | Statut | Authentification |
| --- | --- | --- | --- | --- | --- |
| GET | `/` | aucun / aucun | `{ name, version, documentation, health }` (voir ci-dessous) | `200 OK` | anonyme |
| GET | `/openapi/v1.json` | aucun / aucun | document OpenAPI au format JSON (`application/json`) | `200 OK` | anonyme |

`GET /` renvoie notamment :

```json
{
  "name": "Pressing Éclat API",
  "version": "2.0.0",
  "documentation": "/openapi/v1.json",
  "health": "/api/health"
}
```

Le chemin `/openapi/v1.json` est un chemin de contrat versionné : il ne doit pas être renommé lors d'un changement
de version du logiciel.

## Santé et public (anonyme)

| Méthode | Route | Corps / query | Réponse |
| --- | --- | --- | --- |
| GET | `/api/health` | | `HealthInfoDto` |
| GET | `/api/public/info` | | `{ shop: ShopInfo, categories: CategoryDto[], promotions: PromotionDto[], features: string[] }` |
| GET | `/api/public/catalog` | | `CategoryDto[]` |
| GET | `/api/public/tracking/{ticket}` | `?phone=` (obligatoire) | `TrackingDto` · 404 |
| POST | `/api/public/contact` | `{ name, email, phone?, message }` | `{ message }` |
| GET | `/api/public/unsubscribe` | `?token=` (lien des e-mails de rappel) | `{ active }` · 400 lien invalide ou expiré |
| GET | `/api/public/feedback` | `?token=` (lien d'avis, type `feedback`) | `FeedbackFormDto` (`ticketNumber`, `firstName`, `shopName`, `alreadyAnswered`, `note?`) · 400 lien invalide ou expiré |
| POST | `/api/public/feedback` | `{ token, note (1 à 5), comment? (≤ 1000 caractères) }` | `{ message }` · 400 note hors 1–5, commentaire trop long, lien invalide · 409 déjà répondu (une seule réponse par commande) |
| POST | `/api/public/unsubscribe` | `{ token }` | `{ message }` · 400 — passe le client en « aucun rappel » et date la révocation |
| GET | `/api/public/whatsapp/webhook` | `?hub.mode=subscribe&hub.verify_token&hub.challenge` (vérification Meta) | le `challenge` · 401 |
| POST | `/api/public/whatsapp/webhook` | notification Meta signée (`X-Hub-Signature-256`, `WHATSAPP_APP_SECRET`) | 200 · 401 signature invalide · 503 secret absent — « STOP » révoque le consentement WhatsApp |

Le lien de désinscription des e-mails ouvre la page **`/desabonnement?token=`** du site, qui appelle les deux routes
`unsubscribe`. Le jeton (`token_type = unsubscribe`, 180 jours) ne donne accès à aucune autre route.

Le lien d'enquête de satisfaction, envoyé 2 h après le retrait complet, ouvre la page **`/avis?token=`** du site, qui appelle
les deux routes `feedback`. Le jeton (`token_type = feedback`, 14 jours) désigne une commande et son client ; il est refusé
par toute autre route, y compris comme jeton de désabonnement. Les routes sont limitées en débit (30 requêtes/minute/IP).

## Authentification

| Méthode | Route | Politique | Corps | Réponse |
| --- | --- | --- | --- | --- |
| POST | `/api/auth/staff/login` | anonyme | `StaffLoginRequest` | `AuthResponse` · 401 `{message}` (identifiant inconnu et mot de passe faux : même message) · **423** `{message, lockedUntil}` compte verrouillé (5 échecs consécutifs = 15 min ; le message donne l'heure de déverrouillage) |
| POST | `/api/auth/staff/login/mfa` | anonyme, en-tête `Authorization: Bearer <jeton mfa-pending>` | `{ code }` (6 chiffres ou code de secours) | `AuthResponse` · 401 code faux/déjà utilisé/jeton expiré · 423 verrouillé |
| GET | `/api/auth/staff/2fa` | StaffOnly | | `{ enabled, recoveryCodesLeft, required, available }` |
| POST | `/api/auth/staff/2fa/setup` | StaffOnly (Manager) | | `{ secret, otpAuthUri, issuer, account }` · 400 pour un Admin ou un Caissier |
| POST | `/api/auth/staff/2fa/enable` | StaffOnly (Manager) | `{ code }` | `{ recoveryCodes[8] }` (affichés une seule fois) · 400 code faux |
| POST | `/api/auth/staff/2fa/disable` | StaffOnly (Manager) | `{ password, code }` | `MessageResponse` · 400 si l'exigence est active (seul l'administrateur peut alors la lever) |
| POST | `/api/auth/client/login` | anonyme | `ClientLoginRequest` (identifiant = téléphone ou e-mail) | `AuthResponse` · 401 |
| POST | `/api/auth/client/forgot` | anonyme | `ForgotPasswordRequest` | `MessageResponse` |
| POST | `/api/auth/client/reset` | anonyme | `ResetPasswordRequest` | `MessageResponse` |
| GET | `/api/auth/me` | connecté | | `{ type, staff? , client? }` |
| POST | `/api/auth/staff/change-password` | StaffOnly | `ChangeStaffPasswordRequest` | `MessageResponse` · 400 si le nouveau mot de passe a moins de 8 caractères, sans lettre ou sans chiffre |
| POST | `/api/auth/client/change-password` | ClientOnly | `ClientChangePasswordRequest` | `MessageResponse` |

## Clients (personnel)

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/clients` | StaffOnly | `?search&page=1&pageSize=25&includeInactive=false` | `PagedResult<ClientDto>` |
| GET | `/api/clients/lookup` | StaffOnly | `?search&take=20` | `ClientDto[]` |
| GET | `/api/clients/{id}` | StaffOnly | | `ClientDetailDto` · 404 |
| POST | `/api/clients` | StaffOnly | `CreateClientRequest` | `201 ClientDto` |
| PUT | `/api/clients/{id}` | StaffOnly | `UpdateClientRequest` | `ClientDto` |
| POST | `/api/clients/{id}/password` | StaffOnly | `SetClientPasswordRequest` | `ClientDto` |
| POST | `/api/clients/{id}/loyalty` | ManagerOrAdmin | `AdjustLoyaltyRequest { points, note }` | `ClientDto` |

`CreateClientRequest`, `UpdateClientRequest` et `UpdateProfileRequest` acceptent `notificationPreference`
(`None` · `WhatsApp` · `Email`). Choisir un canal date le consentement (`consentGivenAt`) ; revenir à `None` date la
révocation (`consentRevokedAt`). Un canal exige le numéro WhatsApp ou l'e-mail correspondant (400 sinon).

## Catalogue, tarifs et promotions

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/catalog` | StaffOnly | `?includeInactive=false` | `CategoryDto[]` |
| POST | `/api/catalog` | ManagerOrAdmin | `CreateCategoryRequest` | `201 CategoryDto` |
| PUT | `/api/catalog/{id}` | ManagerOrAdmin | `UpdateCategoryRequest` | `CategoryDto` |
| GET | `/api/promotions` | StaffOnly | `?includeInactive=true` | `PromotionDto[]` |
| POST | `/api/promotions` | ManagerOrAdmin | `CreatePromotionRequest` | `201 PromotionDto` |
| PUT | `/api/promotions/{id}` | ManagerOrAdmin | `UpdatePromotionRequest` | `PromotionDto` |
| POST | `/api/promotions/validate` | StaffOnly | `ValidatePromotionRequest` | `PromotionValidationDto` |

**Tarification au kilo** : `CategoryDto`, `CreateCategoryRequest` et `UpdateCategoryRequest` portent `pricingUnit`
(`Piece` par défaut, ou `Kilogram`) et `minimumKg` (0..100 ; ignoré à la pièce). Pour une catégorie `Kilogram`, les
prix des services sont des prix **au kilo**. En mise à jour, `pricingUnit` / `minimumKg` absents = valeurs conservées.

## Commandes (dépôts), statuts, paiements, retraits

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/orders` | StaffOnly | `?status&search&from&to&clientId&onlyReady&onlyOutstanding&includeCancelled=true&page=1&pageSize=30` | `PagedResult<OrderSummaryDto>` |
| GET | `/api/orders/ready` | StaffOnly | `?take=30` | `OrderSummaryDto[]` |
| GET | `/api/orders/outstanding` | StaffOnly | `?take=30` | `OrderSummaryDto[]` (impayés) |
| GET | `/api/orders/{id}` | StaffOnly | | `OrderDto` · 404 |
| GET | `/api/orders/ticket/{ticket}` | StaffOnly | | `OrderDto` · 404 |
| POST | `/api/orders/quote` | StaffOnly | `OrderQuoteRequest` | `OrderQuoteDto` |
| POST | `/api/orders` | StaffOnly | `CreateOrderRequest` | `201 OrderDto` |
| PUT | `/api/orders/{id}/items/{itemId}/status` | StaffOnly | `UpdateItemStatusRequest` — `status` ∈ `Deposited`, `InProgress`, `Ready` uniquement | `OrderDto` |
| PUT | `/api/orders/{id}/status` | StaffOnly | `UpdateItemStatusRequest` (tous les articles modifiables) — mêmes valeurs | `OrderDto` |
| POST | `/api/orders/{id}/payments` | StaffOnly | `AddPaymentRequest` | `PaymentDto` |
| POST | `/api/orders/{id}/refunds` | ManagerOrAdmin | `RefundRequest` | `PaymentDto` |
| POST | `/api/orders/{id}/pickup` | StaffOnly | `PickupRequest` (retrait total ou partiel + encaissement) | `OrderDto` |
| POST | `/api/orders/{id}/cancel` | ManagerOrAdmin | `CancelOrderRequest` | `OrderDto` |
| GET | `/api/orders/{id}/receipt` | StaffOnly | | `application/pdf` |
| GET | `/api/orders/{id}/invoice` | StaffOnly | | `application/pdf` : facture normalisée ; numéro `préfixe-AAAA-NNNNNN` attribué au premier appel, 400 si la commande est annulée |
| POST | `/api/orders/{id}/receipt/email` | StaffOnly | | `MessageResponse` |
| GET | `/api/payments` | StaffOnly | `?from&to&method&search&page=1&pageSize=50` | `PagedResult<PaymentDto>` (caisse) |

## Gestion des réclamations (personnel)

Toutes les routes nécessitent la politique `StaffOnly`.

| Méthode | Route | Corps / query | Réponse |
| --- | --- | --- | --- |
| GET | `/api/complaints` | `?status&orderId` | `ComplaintDto[]` |
| GET | `/api/complaints/{id}` | | `ComplaintDto` avec historique ; 404 si absent |
| POST | `/api/complaints` | `CreateComplaintRequest` | `201 ComplaintDto` |
| PUT | `/api/complaints/{id}` | `UpdateComplaintRequest` | `ComplaintDto` mis à jour |

Une réclamation est liée à une commande et peut cibler un article précis.
Son historique conserve les changements de statut, les commentaires et le personnel intervenant.

Types : `Stain`, `Damaged`, `Lost`, `Late`, `MissingItem`, `Other`.
Statuts : `New`, `InProgress`, `Resolved`, `Rejected`.
Une résolution est obligatoire pour passer au statut `Resolved`.
## Espace client (portail)

| Méthode | Route | Politique | Corps | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/portal/dashboard` | ClientOnly | | `PortalDashboardDto` |
| GET | `/api/portal/orders` | ClientOnly | | `OrderSummaryDto[]` |
| GET | `/api/portal/orders/{id}` | ClientOnly | | `OrderDto` · 404 (jamais la commande d'un autre client) |
| GET | `/api/portal/orders/{id}/receipt` | ClientOnly | | `application/pdf` |
| GET | `/api/portal/profile` | ClientOnly | | `ClientDto` |
| PUT | `/api/portal/profile` | ClientOnly | `UpdateProfileRequest` (`NotificationPreference` : `None`, `WhatsApp` ou `Email` ; le consentement est daté à l'enregistrement, 400 si l'e-mail ou le numéro WhatsApp manque) | `ClientDto` |
| GET | `/api/portal/loyalty` | ClientOnly | | `LoyaltyTransactionDto[]` |

## Tableau de bord, notifications, rapports

| Méthode | Route | Politique | Query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/dashboard` | StaffOnly | | `DashboardDto` |
| GET | `/api/notifications` | StaffOnly | `?take=20` | `NotificationDto[]` |
| GET | `/api/notifications/unread-count` | StaffOnly | | `{ count }` |
| POST | `/api/notifications/{id}/read` | StaffOnly | | `204` |
| POST | `/api/notifications/read-all` | StaffOnly | | `204` |
| GET | `/api/reports` | ManagerOrAdmin | `?from&to` (défaut : 30 derniers jours) | `ReportDto` |
| GET | `/api/reports/export` | ManagerOrAdmin | `?from&to` | `text/csv` |

## Clôture de caisse

« Z de caisse » journalier : les montants attendus sont calculés depuis les paiements et remboursements du jour
(net par mode : espèces, Mobile Money, carte, virement, autre). Espèces attendues en caisse = fond de caisse + espèces
nettes − **dépenses payées avec les espèces du tiroir** ce jour-là (`cashExpenses`) ; **écart = espèces comptées − espèces attendues en caisse**. Un écart non nul impose un commentaire.
Une seule clôture validée par jour (index unique) ; une clôture validée n'est plus modifiable (400) ; création,
modification et validation sont écrites dans le journal d'audit.

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/cash-closings/preview` | StaffOnly | `?date=` (défaut : aujourd'hui) | `CashClosingPreviewDto` (rien n'est enregistré) |
| POST | `/api/cash-closings` | StaffOnly | `CashClosingRequest` (`date`, `openingFloat`, `countedCash`, `comment`) | `201 CashClosingDto` (brouillon) · 400 si la caisse du jour est déjà clôturée |
| PUT | `/api/cash-closings/{id}` | StaffOnly | `CashClosingRequest` | `CashClosingDto` (brouillon uniquement) · 400 si validée |
| POST | `/api/cash-closings/{id}/validate` | ManagerOrAdmin | | `CashClosingDto` (attendus recalculés puis figés) · 403 pour un caissier |
| GET | `/api/cash-closings` | ManagerOrAdmin | `?from&to` (défaut : 90 derniers jours) | `CashClosingDto[]` |
| GET | `/api/cash-closings/{id}` | StaffOnly | | `CashClosingDto` · 404 |
| GET | `/api/cash-closings/{id}/pdf` | StaffOnly | | `application/pdf` |

## Dépenses

Dépenses du pressing par catégorie (liste fermée : `GET /api/expenses/categories`). Une dépense en espèces marquée
`fromTill` (payée avec le tiroir) est déduite des espèces attendues à la clôture du jour ; elle ne peut plus être ajoutée
ni supprimée une fois la caisse du jour validée (400). Création et suppression sont écrites dans le journal d'audit.

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/expenses/categories` | StaffOnly | | `string[]` |
| GET | `/api/expenses` | StaffOnly | `?from&to` (défaut : 30 derniers jours, 400 jours au plus) | `ExpenseDto[]` (plus récentes d'abord) |
| POST | `/api/expenses` | StaffOnly | `CreateExpenseRequest` (`date`, `category`, `label`, `amount`, `method`, `fromTill`, `supplier`) | `201 ExpenseDto` · 400 (futur, catégorie inconnue, montant ≤ 0, caisse validée) |
| DELETE | `/api/expenses/{id}` | ManagerOrAdmin | | `204` · 400 si caisse validée · 403 · 404 |
| GET | `/api/expenses/summary` | ManagerOrAdmin | `?from&to` (défaut : mois en cours) | `ExpenseSummaryDto` : `revenue` (paiements nets), `expenses`, `result`, `byCategory[]` |

## Comptes entreprises et factures groupées

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/corporate-accounts` | StaffOnly | `?includeInactive=false` | `CorporateAccountDto[]` (encours, non facturé, échu) |
| GET | `/api/corporate-accounts/{id}` | StaffOnly | | `CorporateAccountDto` · 404 |
| POST | `/api/corporate-accounts` | ManagerOrAdmin + licence opérationnelle | `SaveCorporateAccountRequest` | `201 CorporateAccountDto` |
| PUT | `/api/corporate-accounts/{id}` | ManagerOrAdmin | `SaveCorporateAccountRequest` | `CorporateAccountDto` |
| GET | `/api/corporate-accounts/{id}/statement` | ManagerOrAdmin | | `CorporateStatementDto` (factures, dépôts à facturer, clients) |
| PUT | `/api/corporate-accounts/clients/{clientId}` | ManagerOrAdmin | `SetClientCorporateAccountRequest` (`corporateAccountId` null = détacher) | `ClientDto` |
| POST | `/api/corporate-accounts/{id}/invoices` | ManagerOrAdmin + licence opérationnelle | `CreateCorporateInvoiceRequest` | `201 CorporateInvoiceDto` |
| GET | `/api/corporate-invoices/{id}` | StaffOnly | | `CorporateInvoiceDto` |
| GET | `/api/corporate-invoices/{id}/pdf` | StaffOnly | | `application/pdf` (A4) |
| POST | `/api/corporate-invoices/{id}/payments` | StaffOnly | `PayCorporateInvoiceRequest` | `CorporateInvoiceDto` |
| POST | `/api/corporate-invoices/{id}/cancel` | ManagerOrAdmin | | `CorporateInvoiceDto` |

Règles :
- `CreateOrderRequest.chargeToAccount = true` (et `OrderQuoteRequest.chargeToAccount`) : le client doit être rattaché
  à un compte **actif**. La remise négociée (`discountPercent`, 0..50 %) est calculée sur le montant brut (articles +
  express + livraison), arrondie à l'unité, et appliquée **avant** remise manuelle, promotion et fidélité
  (`OrderDto.accountDiscount`, `OrderQuoteDto.accountDiscount`).
- Plafond (`creditLimit` > 0) : encours du compte + (total − acompte) ≤ plafond, sinon 400 « Plafond … dépassé ».
- Un dépôt sur compte se retire **sans** régler le solde (quel que soit `Orders.AllowPickupWithBalance`).
- Facture : dépôts sur compte de la période, non annulés, non facturés et non soldés ; numéro `FAC-AAAA-NNNN`
  continu par année ; échéance = émission + `paymentTermsDays`. Le reste à payer se lit sur les commandes : un
  paiement au comptoir d'une commande facturée réduit aussi la facture.
- Règlement : réparti de la commande la plus ancienne à la plus récente via des encaissements ordinaires
  (`Payment`, référence = numéro de facture par défaut) : caisse, clôture et rapports restent cohérents.
- Annulation de facture refusée après un règlement ; annulation d'une commande facturée refusée tant que la facture
  n'est pas annulée.

## Porte-monnaie prépayé et forfaits

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/clients/{clientId}/wallet` | StaffOnly | | `WalletDto` (solde, 100 derniers mouvements, forfaits) |
| POST | `/api/clients/{clientId}/wallet/top-up` | StaffOnly + licence opérationnelle | `WalletTopUpRequest` (`bonus` > 0 : manager) | `WalletDto` |
| POST | `/api/clients/{clientId}/wallet/withdraw` | ManagerOrAdmin | `WalletWithdrawRequest` | `WalletDto` |
| POST | `/api/clients/{clientId}/wallet/adjust` | ManagerOrAdmin | `WalletAdjustRequest` (montant signé, motif obligatoire) | `WalletDto` |
| POST | `/api/clients/{clientId}/packages` | StaffOnly + licence opérationnelle | `SellPackageRequest` | `WalletDto` |
| POST | `/api/client-packages/{id}/cancel` | ManagerOrAdmin | `CancelClientPackageRequest` | `WalletDto` |
| GET | `/api/prepaid-packages` | StaffOnly | `?includeInactive=false` | `PrepaidPackageDto[]` |
| POST | `/api/prepaid-packages` | ManagerOrAdmin + licence opérationnelle | `SavePrepaidPackageRequest` | `201 PrepaidPackageDto` |
| PUT | `/api/prepaid-packages/{id}` | ManagerOrAdmin | `SavePrepaidPackageRequest` | `PrepaidPackageDto` |
| GET | `/api/portal/wallet` | ClientOnly | | `WalletDto` du client connecté |

Règles :
- `PaymentMethod.Wallet` (« Porte-monnaie ») : accepté partout où l'on encaisse une commande (acompte, paiement,
  retrait) ; débite le solde (400 « Solde du porte-monnaie insuffisant » sinon). Un remboursement par ce mode
  recrédite le solde (annulation comprise). Refusé pour une recharge, une vente de forfait, une dépense ou une
  facture d'entreprise.
- Clôture de caisse : recharges et retraits, ventes et remboursements de forfaits entrent dans les montants attendus
  du jour selon leur mode ; un paiement de commande par porte-monnaie n'est pas compté (ce n'est pas de l'argent reçu).
- Forfait : N articles d'une catégorie **à la pièce** et d'un service, valable `validityDays`. Au dépôt
  (`CreateOrderRequest.usePackages`, `true` par défaut), les articles correspondants sont couverts par les forfaits
  actifs du client (échéance la plus proche d'abord) : `OrderDto.packageDiscount` = prix de base couvert, l'express
  reste dû ; `OrderQuoteDto.packageUses` détaille la couverture. Ordre des remises : forfait → compte entreprise →
  remise manuelle → promotion → fidélité. Une commande annulée restitue les articles à ses forfaits.
- Annulation d'un forfait : remboursement ≤ prix × restants ÷ total, en argent ou sur le porte-monnaie.

## Collecte et livraison

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/deliveries` | StaffOnly | `?from&to&status&courierId&clientId` (jour courant par défaut) | `DeliveryMissionDto[]` |
| GET | `/api/deliveries/requests` | StaffOnly | | demandes « à confirmer » du site |
| GET | `/api/deliveries/slots` | StaffOnly | `?from&days=7` | `DeliverySlotDto[]` (capacité, réservées, disponible) |
| GET | `/api/deliveries/{id}` | StaffOnly | | `DeliveryMissionDto` |
| POST | `/api/deliveries` | StaffOnly + licence opérationnelle | `CreateDeliveryRequest` | `201 DeliveryMissionDto` (planifiée) |
| PUT | `/api/deliveries/{id}` | StaffOnly | `UpdateDeliveryRequest` | `DeliveryMissionDto` |
| POST | `/api/deliveries/{id}/start` · `/complete` · `/fail` · `/cancel` | StaffOnly | — · `CompleteDeliveryRequest` · `DeliveryReasonRequest` | `DeliveryMissionDto` |
| GET | `/api/deliveries/run-sheet` | StaffOnly | `?date&courierId` | `application/pdf` (feuille de tournée) |
| GET/POST/PUT | `/api/deliveries/zones[/{id}]` | lecture StaffOnly, écriture ManagerOrAdmin | `SaveDeliveryZoneRequest` | `DeliveryZoneDto` |
| GET/POST/PUT | `/api/deliveries/couriers[/{id}]` | lecture StaffOnly, écriture ManagerOrAdmin | `SaveCourierRequest` | `CourierDto` |
| GET | `/api/portal/deliveries` · `/options` | ClientOnly (site client) | | ses missions · `PortalDeliveryOptionsDto` |
| POST | `/api/portal/deliveries` · `/{id}/cancel` | ClientOnly (site client) | `PortalDeliveryRequest` | `DeliveryMissionDto` (« à confirmer ») |

Règles :
- Statuts : `Requested` (site) → `Scheduled` → `OnTheWay` (livreur attribué obligatoire) → `Done` ; ou `Failed` (replanifiable), `Cancelled`.
- Créneaux `Morning` / `Afternoon` / `Evening` ; capacité par créneau et par jour : paramètre `Delivery.SlotCapacity` (10 par défaut,
  0 = sans limite) ; réservation au plus `Delivery.BookingDays` jours à l'avance (30) ; un créneau du jour terminé est refusé.
- Livraison : commande du client, non retirée ni annulée, une seule livraison ouverte par commande. À la clôture, les articles prêts
  sont retirés et la somme encaissée est enregistrée via le retrait habituel (mêmes règles de solde qu'au comptoir).
- Collecte : pas de commande ni d'encaissement ; le dépôt se crée ensuite au comptoir. Frais de zone indicatifs (ceux de la commande font foi).
- Site client : 3 demandes ouvertes au plus ; annulation possible tant que la mission est « à confirmer » ou « planifiée ».

## Rapport de fin de journée

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/reports/daily` | ManagerOrAdmin | `?date=aaaa-mm-jj` (aujourd'hui) | `DailyReportDto` |
| POST | `/api/reports/daily/send` | ManagerOrAdmin | `{ date, to }` (`to` vide = destinataires des paramètres) | `{ date, recipients }` |

Envoi automatique par la tâche de fond (toutes les 10 minutes) : une fois par jour, après `DailyReport.Hour`, si
`DailyReport.Enabled` et des destinataires valides (`DailyReport.Recipients`). La date du dernier envoi est conservée
dans `DailyReport.LastSent`. `DAILY_REPORT_SCHEDULER_ENABLED=false` coupe la tâche (tests).

## Articles non réclamés

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/unclaimed` | StaffOnly | `?take=200` | `UnclaimedItemDto[]` (`noticeSentAt`, `disposableFrom`, `canDispose`, `disposalBlocker`) |
| GET | `/api/unclaimed/policy` | StaffOnly | | `{ disposalDays, noticeDays }` |
| POST | `/api/unclaimed/orders/{orderId}/notice` | StaffOnly | `{ manual, note }` | `UnclaimedNoticeResultDto` (`channel`, `disposableFrom`) |
| POST | `/api/unclaimed/items/{itemId}/dispose` | ManagerOrAdmin | `{ quantity, method, amount, recipient, note }` | `UnclaimedDisposalDto` |
| GET | `/api/unclaimed/disposals` | ManagerOrAdmin | `?from&to` (90 derniers jours) | `UnclaimedDisposalDto[]` |

Sortie possible seulement si le délai de garde (`Unclaimed.DisposalDays` après la date prévue) **et** le délai après le
dernier avis (`Unclaimed.NoticeDays`) sont écoulés. Avis par message : consentement du client exigé ; avis manuel : note
obligatoire. `method` : `Donated` (bénéficiaire obligatoire), `Sold` (montant > 0), `Destroyed`. Une pièce sortie n'est
plus à retirer ; la commande passe « Terminée » quand plus rien n'est à remettre.

## Mise en service (assistant de première installation)

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/setup/status` | AdminOnly | | `SetupStatusDto` (`completed`, `hasActivity`, `shouldPrompt`, `defaultAdminPassword`, `categoryCount`) |
| POST | `/api/setup/complete` | AdminOnly | `{ settings: { clé: valeur }, priceAdjustmentPercent }` | `CompleteSetupResponse` (`status`, `pricesUpdated`) |
| POST | `/api/setup/skip` | AdminOnly | | `SetupStatusDto` |

`shouldPrompt` = assistant non terminé **et** aucun dépôt réel enregistré (les données de démonstration ne comptent pas).
Les réglages suivent les règles de `PUT /api/settings` ; les clés `Setup.*` sont ignorées. Ajustement des tarifs : de −50 % à
+200 %, prix et suppléments express arrondis à la dizaine ; tout est enregistré dans une seule transaction.

## Productivité et objectifs par employé

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/productivity` | ManagerOrAdmin | `?month=aaaa-MM` (mois en cours) | `ProductivityReportDto` (`staff[]`, totaux, `expectedProgress`) |
| GET | `/api/productivity/me` | StaffOnly | `?month=aaaa-MM` | `StaffProductivityDto` de l'employé connecté |
| PUT | `/api/productivity/staff/{id}/objectives` | ManagerOrAdmin | `{ monthlyOrderTarget, monthlySalesTarget }` | `StaffProductivityDto` |

Attribution : dépôts = commandes non annulées créées par l'employé (`CreatedByStaffId`) ; encaissements = paiements qu'il a
saisis, remboursements déduits ; retraits = remises qu'il a enregistrées. Objectif à 0 = aucun objectif (`progress` null).

## Stock de consommables

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/stock/categories` | StaffOnly | | `string[]` |
| GET | `/api/stock` | StaffOnly | `?includeInactive=false` | `StockItemDto[]` (`isLow`, `value`, `daysLeft`) |
| GET | `/api/stock/summary` | StaffOnly | | `StockSummaryDto` |
| GET | `/api/stock/movements` | StaffOnly | `?itemId&from&to` (30 derniers jours) | `StockMovementDto[]` (500 au plus) |
| POST | `/api/stock` | ManagerOrAdmin + licence opérationnelle | `SaveStockItemRequest` | `201 StockItemDto` |
| PUT | `/api/stock/{id}` | ManagerOrAdmin | `SaveStockItemRequest` | `StockItemDto` |
| POST | `/api/stock/{id}/movements` | StaffOnly | `StockMovementRequest` | `StockItemDto` |

Règles : achat (+), consommation et perte (−), inventaire (`quantity` = stock compté). Une sortie ne rend jamais le stock
négatif (400). Un achat avec `createExpense = true` crée la dépense « Produits et consommables » (quantité × coût) dans la
même transaction, sortie de caisse comprise si `expenseFromTill` (refusée sur une caisse validée). Passage sous le seuil
d'alerte → notification « Stock bas » au personnel.

## Import de clients (CSV / Excel)

| Méthode | Route | Politique | Corps | Réponse |
| --- | --- | --- | --- | --- |
| POST | `/api/clients/import` | ManagerOrAdmin + licence active | `ImportClientsRequest` (`csv`, `dryRun`) | `ClientImportResultDto` : `created`, `duplicates`, `errors`, `lines[]` (`line`, `name`, `status` ok/duplicate/error, `message`) |

Séparateur `;`, `,` ou tabulation détecté ; colonnes reconnues par leur titre (français ou anglais) : Prénom (ou Nom
complet) et Téléphone obligatoires ; Nom, WhatsApp, E-mail, Adresse/Quartier, Notes facultatifs. 5 000 lignes et 2 Mo au
plus. Doublons (même téléphone ou e-mail, en base ou dans le fichier) ignorés. `dryRun: true` n'écrit rien. Les clients
importés n'ont pas donné leur consentement : aucun rappel ne leur est envoyé tant qu'ils ne l'ont pas donné.

## Licence

Voir `docs/produit/PRODUIT-ET-LICENCE.md`. Un module absent de la licence répond **402** (`Licence requise`) ; en mode
restreint, la création de commandes, de clients et l'import répondent 402 (consultation, encaissement et retrait restent
possibles). Une licence illisible, falsifiée ou destinée à une autre installation répond **400** (`Licence refusée`).

| Méthode | Route | Politique | Corps | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/license` | StaffOnly | | `LicenseStatusDto` : `state` (trial/active/grace/restricted), `editionLabel`, `customer`, `licenseId`, `expiresAt`, `daysLeft`, `maxStations` (0 = illimité), `usedStations`, `features[]`, `installationCode`, `canCreate`, `message`, `problem` |
| GET | `/api/public/features` | Anonyme | | `{ portal, onlinePayments, operational }` (aucune donnée de licence) |
| POST | `/api/admin/license` | AdminOnly | `{ "license": "PRESSING-ECLAT-LICENCE-1 …" }` | `LicenseStatusDto` · 400 |
| GET | `/api/admin/license/stations` | AdminOnly | | `LicenseStationDto[]` (`id`, `name`, `lastSeen`) |
| DELETE | `/api/admin/license/stations/{id}` | AdminOnly | | `204` · 404 |

Modules contrôlés : `portal` (portail `/api/portal/*`, connexion et mot de passe client, suivi public),
`online-payments` (démarrage d'un paiement en ligne ; webhooks, vérification et confirmation des paiements en cours
restent ouverts), `whatsapp` (envois), `assistant` (`transcribe`, `interpret`). Quota de postes : le Desktop envoie
`X-Pressing-Station` (identifiant aléatoire du poste) et `X-Pressing-Station-Name` à la connexion ; un nouveau poste
au-delà du quota (postes vus depuis 30 jours) reçoit 402.

Les messages de rappel sont des paramètres (`Messages.<type>.Subject` / `Messages.<type>.Body`) modifiables par
`PUT /api/settings` ; variables autorisées `{prenom}`, `{nom}`, `{ticket}`, `{solde}`, `{total}`, `{jours}`,
`{echeance}`, `{boutique}`, `{telephone}`, `{horaires}` (variable inconnue, accolade ouverte ou texte vide : 400).

## Identité visuelle (marque blanche)

| Méthode | Route | Politique | Corps | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/public/branding` | Anonyme | | `{ name, slogan, palette: { primary, hover, pressed, onPrimary, primaryText, secondary }, logoVersion }` |
| GET | `/api/public/branding/logo` | Anonyme | | image PNG/JPEG (cache 24 h, ETag) · 404 sans logo |
| PUT | `/api/admin/branding/logo` | AdminOnly | corps brut de l'image (PNG ou JPEG, 1 Mo au plus, type vérifié par signature) | `{ logoVersion }` · 400 |
| DELETE | `/api/admin/branding/logo` | AdminOnly | | `204` |

Couleurs : paramètres `Brand.PrimaryColor` et `Brand.SecondaryColor` (`PUT /api/settings`, format `#RRGGBB`, normalisé).

## Intégrations (administrateur)

Réglages des agrégateurs de paiement, des e-mails, de WhatsApp et du tunnel, écrits dans le `.env` du serveur
(`EnvFile.ResolveWritablePath` : `PRESSING_ENV_FILE`, sinon le `.env` chargé au démarrage). Liste fermée
(`IntegrationCatalog`) ; effet au redémarrage de l'API.

| Méthode | Route | Politique | Corps | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/admin/integrations` | AdminOnly | | `IntegrationsDto` : `envFile`, `restartRequired`, `settings[]` (`key`, `group`, `label`, `help`, `secret`, `options`, `multiple`, `value` — **null pour un secret** —, `isSet`) |
| PUT | `/api/admin/integrations` | AdminOnly | `{ values: { CLE: valeur }, clear: [CLE…] }` (secret vide = inchangé) | `IntegrationsDto` · 400 (réglage inconnu, valeur hors liste, port, adresse, retour à la ligne) |
| POST | `/api/admin/integrations/test-whatsapp` | AdminOnly | `{ to }` | `{ success, simulated, provider, error }` (transport en cours) |
| POST | `/api/admin/integrations/test-sms` | AdminOnly | `{ to }` | `{ success, simulated, provider, error }` ; 400 si `SMS_PROVIDER=none` |

L'audit enregistre les **noms** des réglages modifiés, jamais leurs valeurs.

## Serveur et webhooks (administrateur)

| Méthode | Route | Politique | Réponse |
| --- | --- | --- | --- |
| GET | `/api/admin/server-info` | AdminOnly | `ServerInfoDto` : `webhookBaseUrl`, `webhookSource`, `isPublicHttps` et `webhooks[]` (`provider`, `url` : adresse complète à déclarer chez CamerPay et SasPay) · 401 · 403 |

Adresse de base des webhooks : `PRESSING_PUBLIC_WEBHOOK_URL` si elle est définie (le Desktop en mode serveur y place
l'adresse https du tunnel ngrok, qui change à chaque lancement), sinon `PRESSING_PUBLIC_API_URL`. Elle sert à l'URL de
rappel envoyée à CamerPay (`merchant_callback_url`) et à toute future URL de webhook.

## Rappels clients (responsable / administrateur)

Les rappels automatiques (WhatsApp / e-mail) ne partent qu'avec un consentement daté et non révoqué. Ces routes
exposent leur journal et permettent une relance manuelle. Méthodes du client : `PressingApiClient.Reminders.cs`.

| Méthode | Route | Politique | Query / corps | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/reminders` | ManagerOrAdmin | `?page&pageSize&type&channel&from&to` — `type` : `ready`, `uncollected-j3`, `uncollected-j7`, `uncollected-j14`, `unpaid-balance`, `due-tomorrow`, `manual`, `feedback` ; `channel` : `whatsapp` ou `email` ; `from`/`to` inclusifs | `PagedResult<ReminderLogDto>` (ticket, client, type, canal, date, succès, erreur), du plus récent au plus ancien |
| POST | `/api/reminders/orders/{orderId}/send` | ManagerOrAdmin | | `ReminderLogDto` · 400 sans consentement (« … n'a pas consenti aux rappels … »), commande terminée/annulée, coordonnée du canal manquante ou échec d'envoi · 404 commande inconnue — journalisé (`manual`) et audité (`reminder-send`) |

### Double authentification (TOTP) et verrouillage

- **Rôle concerné : Manager uniquement.** Administrateurs et caissiers n'ont pas de double authentification.
- Réglage `Security.RequireManagerTwoFactor` (Paramètres → Sécurité, AdminOnly, **activé par défaut**, audité `2fa-require` /
  `2fa-unrequire`). Activé : un manager ayant la 2FA reçoit, après un mot de passe correct, un jeton intermédiaire
  (`AuthResponse.mfaRequired = true`, `token_type = mfa-pending`, 5 minutes, sans rôle) à compléter par
  `POST /api/auth/staff/login/mfa`. Le jeton intermédiaire est refusé par `TokenRevalidation` pour toute autre route (401).
  Un manager qui n'a pas encore la 2FA se connecte normalement et reçoit `twoFactorSetupRequired = true` : le Desktop lui impose
  l'activation (QR code, premier code, codes de secours) avant d'ouvrir l'application. Désactivé : connexion par mot de passe seul.
- TOTP RFC 6238 : HMAC-SHA1, 30 s, 6 chiffres, fenêtre ±1 pas, un même code ne sert qu'une fois à la connexion. URI
  `otpauth://totp/Pressing%20%C3%89clat:<identifiant>?secret=…&issuer=Pressing%20%C3%89clat`. Le secret est chiffré (ASP.NET
  Core Data Protection, clés dans `dataprotection-keys/` à côté de la base) ; les 8 codes de secours sont stockés hachés (SHA-256)
  et à usage unique.
- Les échecs de code comptent comme des échecs de connexion (5 = verrouillage de 15 minutes).
- Audit : `lockout`, `unlock`, `2fa-enable`, `2fa-disable`, `2fa-reset`, `2fa-require`, `2fa-unrequire`.

## Satisfaction (responsable / administrateur)

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/feedback` | ManagerOrAdmin | `?page=1&pageSize=25&days` (`days` : moyenne et nombre limités aux N derniers jours) | `FeedbackPageDto` : `items[]` (ticket, client, note, commentaire, date), `total`, `average`, `count` |

Une demande d'avis part une seule fois (journal `ReminderLogs`, type `feedback`), 2 h après le retrait complet d'une commande
(statut `Completed`, au plus 48 h plus tard), entre 8 h et 20 h, uniquement si le client a consenti (WhatsApp ou e-mail).

## Administration

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/staff` | AdminOnly | | `StaffUserDto[]` |
| POST | `/api/staff` | AdminOnly | `CreateStaffRequest` | `201 StaffUserDto` |
| PUT | `/api/staff/{id}` | AdminOnly | `UpdateStaffRequest` | `StaffUserDto` |
| POST | `/api/staff/{id}/password` | AdminOnly | `StaffPasswordRequest` | `MessageResponse` · 400 politique de mot de passe (8 caractères, une lettre, un chiffre) |
| POST | `/api/staff/{id}/unlock` | AdminOnly | | `MessageResponse` — remet les échecs à zéro, audité (`unlock`) |
| POST | `/api/staff/{id}/two-factor/reset` | AdminOnly | | `MessageResponse` — efface secret et codes de secours, audité (`2fa-reset`) |
| GET | `/api/settings` | ManagerOrAdmin | | `SettingsDto` |
| PUT | `/api/settings` | AdminOnly | `UpdateSettingsRequest` | `SettingsDto` |
| POST | `/api/settings/backup` | AdminOnly | | `BackupResultDto` |
| GET | `/api/settings/backups` | AdminOnly | | `BackupResultDto[]` |
| GET | `/api/emails` | ManagerOrAdmin | `?page=1&pageSize=30&status` | `PagedResult<EmailMessageDto>` |
| POST | `/api/emails/test` | ManagerOrAdmin | `TestEmailRequest` | `EmailMessageDto` |
| POST | `/api/emails/{id}/retry` | ManagerOrAdmin | | `EmailMessageDto` |
| GET | `/api/audit` | AdminOnly | `?page=1&pageSize=50&search` | `PagedResult<AuditLogDto>` |

## Assistant vocal (v3 — lot M1/M2)

> **Statut : routes implémentées (T2.3), contrat figé (T2.1).** Les DTO sont dans `src/Pressing.Core/Dtos/AssistantDtos.cs`.
> Principe non négociable : **l'IA ne touche jamais la base**. Ces routes ne créent aucune commande, aucun paiement,
> aucun retrait : elles renvoient un **brouillon** que le caissier vérifie, puis valide par les routes existantes
> (`POST /api/orders`, retraits, paiements, statuts).

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/assistant/status` | StaffOnly | | `AssistantStatusDto` (activé ? moteurs prêts ? seuil de confiance, message) — répond même si l'assistant est désactivé |
| POST | `/api/assistant/transcribe` | StaffOnly | Corps **brut** `audio/wav`, **2 Mo maximum** | `AssistantTranscriptionDto` — l'audio n'est jamais stocké |
| POST | `/api/assistant/interpret` | StaffOnly | `AssistantInterpretRequest` (`text`, 1000 caractères maximum) | `OrderDraftDto` |

Codes de réponse :

| Code | Cas |
| --- | --- |
| `200` | Succès. |
| `400` | Fichier de plus de 2 Mo, vide ou qui n'est pas un WAV (en-tête `RIFF`/`WAVE`) ; texte vide ou de plus de 1000 caractères. |
| `401` / `403` | Pas de jeton / jeton non « personnel » (un client du portail reçoit `403`). |
| `429` | Plus de 30 requêtes par minute et par utilisateur (limitation de débit). |
| `503` | Assistant désactivé (`ASSISTANT_ENABLED=false`), moteurs non installés ou arrêtés : « L'assistant vocal n'est pas démarré ». |

Chaque appel aboutissant est journalisé (`AuditService.LogAsync("assistant", …)`) avec le **texte** uniquement, jamais l'audio.
Réglages : `ASSISTANT_ENABLED` (défaut `true`) et `ASSISTANT_CONFIDENCE_THRESHOLD` (défaut `0.6`), voir `.env.example`.

### Contrat d'intention (sortie du modèle de langage → `AssistantIntentDto`)

JSON en **snake_case**, produit sous contrainte de grammaire par le membre 1 ; un champ inconnu vaut `null` et n'est
jamais inventé.

```json
{
  "intent": "create_order | register_pickup | add_payment | update_item_status | find_order | unknown",
  "client": { "name": "Ngo Marie" | null, "phone": "699112233" | null },
  "items": [ { "category": "Chemise", "service": "Lavage + repassage", "quantity": 3, "express": false } ],
  "ticket": "PRESS-2026-00142" | null,
  "amount": 5000 | null, "payment_method": "cash | mobile_money | card | transfer" | null,
  "deposit": 5000 | null, "pickup_date": "2026-12-02" | null,
  "item_status": "in_progress | ready" | null,
  "confidence": 0.0-1.0, "transcript": "texte reconnu"
}
```

| Champ | Règle |
| --- | --- |
| `intent` | Une des 6 valeurs ci-dessus ; toute autre valeur est traitée comme `unknown`. |
| `items[].category` / `service` | Texte libre entendu (« costard »). **Le backend** le rapproche du catalogue (synonymes, fautes) ; il refuse ce qui est absent du catalogue et le signale en avertissement au lieu de deviner. |
| `payment_method` | `transfer` correspond à `BankTransfer`. Valeur inconnue → champ ignoré et surligné. |
| `item_status` | `in_progress` ou `ready` uniquement (`PickedUp` passe par le retrait, `Cancelled` par l'annulation). |
| `pickup_date` | Jour calendaire `AAAA-MM-JJ`, déjà résolu par le modèle (« mardi » → date). |
| `confidence` | En dessous de **0,6** (réglable), ou si `intent` = `unknown` : `target` = `NotUnderstood`, le Desktop affiche « je n'ai pas compris » et la transcription. |

### Brouillon validé (`OrderDraftDto`, réponse de `/api/assistant/interpret`)

JSON camelCase habituel de l'API, énumérations en texte. Le brouillon n'est **jamais enregistré**.

| Champ | Rôle |
| --- | --- |
| `intent`, `confidence`, `transcript` | Repris de l'intention ; la transcription est affichée à l'écran. |
| `target` | Écran à ouvrir pré-rempli : `NotUnderstood`, `NewOrder`, `Pickup`, `Payment`, `UpdateStatus`, `FindOrder`. |
| `client` | `clientId` si retrouvé (téléphone normalisé, puis nom approché) ; `isNew` = `true` si inconnu (création proposée) ; `candidates` = homonymes à départager. |
| `items[]` | `categoryId`, `serviceType`, prix du catalogue ; `categoryId` / `serviceType` à `null` si introuvables ; `isUncertain` = surlignage orange. |
| `orderId`, `ticket`, `balance` | Commande retrouvée par son ticket (retrait, paiement, statut, recherche). |
| `paymentAmount`, `paymentMethod`, `depositAmount`, `dueDate`, `itemStatus` | Valeurs dictées, après contrôle (montant supérieur au solde, etc.). |
| `quote` | `OrderQuoteDto` calculé par `CatalogService` pour les articles reconnus. |
| `uncertainFields` | Noms stables des champs à surligner en orange : `client`, `items[0].category`, `items[0].service`, `ticket`, `amount`, `paymentMethod`, `deposit`, `dueDate`, `itemStatus`. |
| `warnings` | Messages lisibles en français (« Client inconnu : création proposée »). |

## Atelier (étiquettes QR et scan)

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/orders/{id}/labels` | StaffOnly | | `application/pdf` (planche A4, 3 × 8 étiquettes) · 404 |
| POST | `/api/workshop/scan` | StaffOnly | `WorkshopScanRequest` — `code` | `WorkshopScanResultDto` · 400 (code illisible, article déjà prêt / retiré / annulé, pièce secondaire) · 404 (ticket ou article inconnu) |
| POST | `/api/workshop/undo` | StaffOnly | `WorkshopUndoRequest` — `code`, `fromStatus` (statut obtenu par le scan à annuler) | `WorkshopScanResultDto` · 400 si l'article n'est plus à `fromStatus` ou est déjà `Deposited` |
| GET | `/api/workshop/load` | StaffOnly | `?days=14` (1 à 60) | `WorkshopLoadDto` — un `WorkshopLoadDayDto` par jour (aujourd'hui compris : `items`, `orders`, `loadRate`, `overloaded`, `byService`), `dailyCapacity`, `overdueItems`, `overdueOrders`, `totalsByService` · 400 si `days` hors limites |
| POST | `/api/workshop/suggest-due-date` | StaffOnly | `WorkshopSuggestDueDateRequest` — `items` (`categoryId`, `serviceType`, `quantity`), `isExpress` | `WorkshopDueDateSuggestionDto` — `suggestedDate`, `earliestDate`, `leadDays`, `skippedDays`, `capacityRespected`, `explanation` · 400 (aucun article, quantité ≤ 0, tarif inactif) |
| PUT | `/api/workshop/capacity` | ManagerOrAdmin | `WorkshopCapacityDto` — `dailyCapacity` (1 à 10 000) | `WorkshopCapacityDto` · 400 si invalide |

**Charge de l'atelier** (calculée à la volée, aucune colonne ni migration) : un article est « attendu » le jour de la date prévue
de sa commande (`Order.DueDate`) tant qu'il n'est ni retiré ni annulé et que la commande n'est pas annulée ; on compte les pièces
restantes (quantité − déjà retirées). Un article est « en retard » si cette date est dépassée et qu'il est encore « Déposé » ou
« En traitement ». La capacité est le réglage `Workshop.DailyCapacity` (défaut 60, `PUT /api/settings` ou `PUT /api/workshop/capacity`) :
un jour est en surcharge quand ses articles dépassent strictement la capacité. La date conseillée est la première date ≥ aujourd'hui + le
délai catalogue le plus long du dépôt (`CategoryPrice.EstimatedDays`, sinon `Orders.DefaultProcessingDays`) où `charge + articles du dépôt ≤ capacité`
(un jour vide est toujours accepté) ; en express : `Orders.ExpressProcessingDays`, capacité ignorée.
| GET | `/api/orders/{id}/receipt/escpos` | StaffOnly | | `application/octet-stream` : octets ESC/POS du ticket 80 mm (48 colonnes, CP858, QR natif `GS ( k`, coupe `GS V`, tiroir `ESC p` si réglé) · 404 |
| GET | `/api/printing/ticket-printer` | StaffOnly | | `TicketPrinterSettingsDto` — `printerName`, `enabled`, `openCashDrawer` (lisible par tout le personnel) |

L'impression elle-même est faite par le Desktop (winspool, type RAW) sur l'imprimante nommée dans le réglage
`Printer.TicketName` (vide = désactivée) ; `Printer.OpenCashDrawer` (`true`/`false`) ajoute l'impulsion d'ouverture du
tiroir-caisse. Ces deux réglages se modifient par `PUT /api/settings` (ManagerOrAdmin), sans migration (table `AppSettings`).

**Format du code d'étiquette** (dérivé du ticket, aucune colonne en base) : `PRESS-AAAA-NNNNN-II` = ticket + rang de la
ligne d'article (2 chiffres, lignes triées par identifiant). Une ligne de quantité > 1 produit une étiquette par pièce
avec un suffixe en minuscules : `PRESS-2026-00042-01-a`, `-b`, `-c` (puis `-aa` après `-z`). Décodage :
`ItemCodes.TryParseItemCode` (Core) ; casse, espaces et tirets typographiques tolérés.

Règles du scan : chaque scan fait avancer **la ligne** d'une étape (Déposé → En traitement → Prêt) via
`OrderService.UpdateItemStatusAsync` ; quand le dernier article passe à « Prêt », la notification « Commande prête » et
l'e-mail partent comme pour un changement manuel. Le statut étant porté par la ligne, seule l'étiquette sans suffixe ou
la pièce `-a` fait avancer ; les pièces `-b`, `-c`… sont refusées sans changement (évite d'avancer trois fois une même ligne).
Un article « Prêt » ou « Retiré » est refusé (400). L'annulation recule d'**une seule** étape et n'agit que si l'article est
toujours au statut `fromStatus` ; un retour en arrière ne retire pas l'e-mail « prête » déjà mis en file.
Chaque scan et chaque annulation est inscrit dans le journal d'audit (`scan`, `scan-undo`).

## Photos des articles au dépôt

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| POST | `/api/orders/{orderId}/items/{itemId}/photos` | StaffOnly | `multipart/form-data` : `file` (JPEG, PNG ou WEBP), `caption` (facultatif, 200 caractères) | `201` `ItemPhotoDto` · 400 (format refusé, plus de 5 Mo, fichier vide, 10 photos déjà présentes, légende trop longue) · 404 (article inconnu ou d'une autre commande) |
| GET | `/api/orders/{orderId}/items/{itemId}/photos` | StaffOnly | | `ItemPhotoDto[]` (ordre d'ajout) · 404 |
| GET | `/api/orders/{orderId}/photos` | StaffOnly | | `ItemPhotoDto[]` de toute la commande · 404 |
| GET | `/api/photos/{id}` | StaffOnly | | octets de l'image (`image/jpeg`, `image/png` ou `image/webp`, `X-Content-Type-Options: nosniff`) · 404 |
| DELETE | `/api/photos/{id}` | ManagerOrAdmin | | `204` (ligne et fichier supprimés) · 404 |
| GET | `/api/portal/orders/{orderId}/photos` | ClientOnly | | `ItemPhotoDto[]` · 404 si la commande n'est pas celle du client |
| GET | `/api/portal/photos/{id}` | ClientOnly | | octets de l'image · 404 si la photo n'appartient pas à une commande du client |

`ItemPhotoDto` : `id`, `orderId`, `orderItemId`, `contentType`, `sizeBytes`, `caption`, `takenByName`, `createdAt`. `OrderItemDto.photoCount` donne le
nombre de photos d'un article. Le format est reconnu par la **signature des octets** (JPEG `FF D8 FF`, PNG, WEBP), jamais par l'extension ni
l'en-tête envoyé ; les fichiers sont stockés dans `PRESSING_PHOTOS_PATH` sous un nom généré (32 caractères hexadécimaux + extension), le nom fourni
n'est jamais conservé ni utilisé dans un chemin. Les images sont stockées telles quelles (aucune bibliothèque de redimensionnement côté API) : les clients
calculent leurs miniatures. Ajout et suppression sont inscrits dans le journal d'audit (`photo-add`, `photo-delete`). Le reçu PDF indique « N photo(s) de
l'état au dépôt » sous chaque article concerné (jamais les images).

## Paiement du solde en ligne (CamerPay)

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| GET | `/api/portal/payments/config` | ClientOnly | | `OnlinePaymentConfigDto` — `enabled`, `provider` (`simulated` ou `camerpay`) ; le site masque le bouton si `enabled` est faux |
| POST | `/api/portal/orders/{id}/pay` | ClientOnly | `StartOnlinePaymentRequest` (facultatif) — `method` (`orange_money`, `mtn_momo`, `stripe`, `paypal` ; vide = le payeur choisit sur la page de l'agrégateur), `payerPhone` | `{ payUrl, id, status }` · 404 (commande d'un autre client) · 400 (solde nul, commande annulée, mode inconnu, refus de l'agrégateur : message français) · 503 (paiement non configuré). Un paiement récent encore en attente pour le même montant est **réutilisé** (même `id`) |
| GET | `/api/portal/payments/{id}` | ClientOnly | `?refresh=true` (défaut : relit le statut chez l'agrégateur si le paiement n'est pas définitif, au plus toutes les 2 s) | `OnlinePaymentDto` · 404 (paiement d'un autre client) |
| POST | `/api/public/payments/camerpay/webhook` | anonyme, signé, limité en débit (`webhook`, 120/min) | formulaire `application/x-www-form-urlencoded` : `uuid`, `invoice_id`, `status`, `amount`, `signature` (ou en-tête `X-CamerPay-Signature`) | `200 OK` (texte) · 401 (signature fausse ou absente) · 503 (`CAMERPAY_WEBHOOK_SECRET` non configuré) · 400 (corps non formulaire) |
| GET | `/api/online-payments` | ManagerOrAdmin | `?status=&page=&pageSize=` | `PagedResult<OnlinePaymentDto>` |
| GET | `/api/orders/{orderId}/online-payments` | StaffOnly | | `OnlinePaymentDto[]` (détail de commande du Desktop) |
| POST | `/api/online-payments/{id}/check` | StaffOnly | | `OnlinePaymentDto` — relit le statut chez l'agrégateur et applique le résultat · 404 |

### Plusieurs fournisseurs, SasPay, lien SasPay et QR « payer le solde »

`PAYMENT_PROVIDERS` (ex. `camerpay,saspay,saspay-link`) active plusieurs fournisseurs ; `GET /api/portal/payments/config` renvoie en plus
`providers` : `[{ id, label, description, manualConfirmation }]` (« CamerPay — Orange Money / MTN », « SasPay — Mobile Money / carte »,
« Lien SasPay ») et `simulated`. `StartOnlinePaymentRequest` accepte `provider` (vide = le premier fournisseur actif ; 400 si inconnu ou inactif).
`OnlinePaymentDto` porte `provider`, `providerLabel` et `needsManualConfirmation` (lien SasPay en attente).

| Méthode | Route | Politique | Corps / query | Réponse |
| --- | --- | --- | --- | --- |
| POST | `/api/public/payments/saspay/webhook` | anonyme, signé, limité en débit (`webhook`) | corps JSON brut `{ "event", "data" }` ; en-têtes `X-Webhook-Signature` (HMAC-SHA256 hexadécimal minuscule de `{X-Webhook-Timestamp}.{corps brut}`), `X-Webhook-Timestamp` (secondes Unix, écart maximal 300 s), `X-Webhook-Event` | `200 OK` (texte) · 401 (signature fausse, absente ou horodatage périmé) · 503 (`SASPAY_WEBHOOK_SECRET` vide) · 413. Un webhook valide **ne crédite rien par lui-même** : il déclenche la relecture du statut chez SasPay |
| GET | `/api/online-payments/config` | StaffOnly | | `OnlinePaymentConfigDto` avec `paymentLinkUrl` (adresse du lien SasPay fixe, réservée au personnel) |
| POST | `/api/orders/{orderId}/online-payments` | StaffOnly | `StartOnlinePaymentRequest` (`provider`) | `{ payUrl, id, status }` — paiement du solde pour le client de la commande (QR code du Desktop ; audit) · 404 · 400 |
| POST | `/api/online-payments/{id}/confirm` | ManagerOrAdmin | `{ "reference": "…" }` (référence SasPay, 3 à 100 caractères) | `OnlinePaymentDto` — confirme un paiement par **lien SasPay** et crée l'encaissement **une seule fois** (audit) · 400 (déjà confirmé, référence déjà utilisée, paiement automatique) · 401 · 403 |
| GET | `/api/portal/orders/{id}/pay-link` | ClientOnly | | `{ url }` — adresse stable du QR (`PRESSING_WEB_URL/payer/{jeton}`), `null` si rien à payer |
| GET | `/api/public/pay` | anonyme (`tracking`) | `?token=` jeton « pay » | `PayLinkInfoDto` — `ticketNumber`, `balance`, `currency`, `canPay`, `message`, `providers`, `simulated` · 400 (jeton invalide, expiré ou d'un autre type) |
| POST | `/api/public/pay` | anonyme (`tracking`) | `{ token, provider }` | `{ payUrl, id, status }` — le paiement est créé ici, pas à l'ouverture de la page ; l'adresse de retour est `/payer/retour/{id}?t=…` |
| GET | `/api/public/pay/payments/{id}` | anonyme (`tracking`) | `?token=` | `PayLinkPaymentDto` · 404 (paiement d'une autre commande) |

Le **jeton « pay »** (JWT signé, 30 jours, `token_type = pay`, une commande et son client) est refusé par toutes les routes authentifiées
(401) et par les autres routes publiques à jeton (400) ; seuls les jetons `pay` ouvrent `/api/public/pay`. Le reçu PDF d'une commande avec
solde porte un QR « Scannez pour payer le solde » vers cette adresse.

`OnlinePaymentDto` : `id`, `orderId`, `ticketNumber`, `clientId`, `clientName`, `amount`, `invoiceId` (identifiant marchand, ex. `PRESS-2026-00012-P01`),
`transactionUuid`, `status` (`Pending`, `Processing`, `Completed`, `Failed`, `Cancelled`, `Refunded`, `AmountMismatch`), `statusLabel`, `payUrl`, `method`,
`failureReason`, `paymentId` (lien vers le `Payment` créé), `createdAt`, `updatedAt`, `completedAt`, `isFinal`.

**Règles** : le montant demandé est toujours le solde restant de la commande. Le `Payment` (mode Mobile Money, référence = `transaction_uuid`,
note « Paiement en ligne … », encaissé par « Paiement en ligne ») n'est créé **qu'une seule fois**, à la confirmation `completed`, quelle qu'en soit la source
(webhook, page de retour, tâche de fond toutes les 2 min, bouton du Desktop) : verrou de processus, statut relu sous verrou, lien unique `OnlinePayment.PaymentId`.
Un `failed` suivi d'un `completed` (reprise) est encaissé une fois ; un `failed` tardif ne défait rien. Montant reçu inférieur au montant demandé : statut
`AmountMismatch`, aucun encaissement, notification d'alerte au personnel. Statut distant `refunded` : statut `Refunded` et alerte (le remboursement en caisse reste manuel).
Signature du webhook : HMAC-SHA256 hexadécimal minuscule de `uuid|invoice_id|status|amount` (montant tel que reçu, ex. `10000.00`), secret `CAMERPAY_WEBHOOK_SECRET`,
comparaison à temps constant. Sans webhook public (poste local), la réconciliation par relecture `GET /payment/{uuid}/status` suffit.

## Règles métier clés (implémentées dans `Pressing.Core/Services`)

- Ticket unique généré à la création d'une commande.
- Prix repris de la grille tarifaire (catégorie × type de service) ; supplément express par ligne.
- **Au kilo** : `CreateOrderItemRequest.weightKg` est obligatoire (0,01..500 kg) pour une catégorie `Kilogram` et
  refusé pour une catégorie à la pièce. Poids facturé = poids pesé arrondi au centième, relevé au `minimumKg` ;
  montant de la ligne = (prix au kilo + express au kilo) × poids facturé, arrondi à l'unité monétaire. `quantity`
  compte alors les sacs ou les pièces (retrait partiel). `OrderItemDto` expose `weightKg`, `billedWeightKg` et
  `lineTotal` ; calcul unique dans `LinePricing`.
- Total = sous-total + express + livraison − remise − promotion − fidélité.
- `PaidAmount` = somme des paiements − remboursements ; solde = `Total − PaidAmount`.
- Statut de commande déduit des statuts des articles (Déposé → En traitement → Prêt → Partiellement retiré → Terminé).
- Retrait partiel possible ; retrait avec solde impayé refusé sauf si le paramètre `Orders.AllowPickupWithBalance` vaut `true`.
- Changement de statut manuel : seuls `Deposited`, `InProgress` et `Ready` sont acceptés (`PickedUp` passe par le retrait,
  `Cancelled` par l'annulation → 400 « Utilisez le retrait ou l'annulation pour ce statut. »). Un article retiré (même
  partiellement) ou annulé ne peut plus être modifié (400) ; la route « tous les articles » les ignore. Le retour
  `Ready` → `InProgress` reste possible tant que rien n'a été retiré.
- Retrait : les lignes `PickupRequest.Items` portant le même `orderItemId` sont additionnées ; chaque quantité doit être > 0 et le total ne peut dépasser le restant.
- Annulation : un remboursement est généré par mode de paiement d'origine (net des remboursements déjà faits) ; le code promotionnel utilisé est libéré (`UsedCount` − 1).
- Téléphones : forme canonique ivoirienne (chiffres uniquement, sans `00` ni `225` devant un numéro à 10 chiffres) ;
  « +225 05 55 66 77 88 », « 00225 0555667788 » et « 05 55 66 77 88 » désignent le même client.
- Limites de saisie (400) : quantité 1..1000, prix unitaire, frais de livraison, remise, acompte, paiements et remboursements 0..10 000 000 (paiements/remboursements > 0).
  La remise manuelle ne peut pas dépasser le montant restant après promotion.
- Tickets : comparaison insensible à la casse et aux espaces de bordure.
- Toutes les opérations sensibles sont journalisées dans `AuditLogs`.

## Intégration de l'assistant vocal (Membre 1 → Membre 2)

Aucune route d'assistant n'est définie ici : l'API et l'UI définitives appartiennent au **Membre 2**. Cette section
décrit uniquement les points d'entrée déjà disponibles dans `Pressing.Core/Assistant/`, afin d'éviter un second
contrat JSON concurrent.

- `ISpeechToText.TranscribeAsync(Stream wav, CancellationToken)` — WAV 16 kHz mono PCM 16 bits en mémoire ; renvoie
  `SpeechTranscription` (`Text`, `DurationSeconds`, `Rms`, `SilenceDetected`). Les silences et les formats invalides
  sont rejetés avant tout appel réseau ; 20 secondes maximum. `IsReadyAsync(CancellationToken)` interroge `/health`.
- `IIntentExtractor.ExtractAsync(string texte, CatalogHints catalog, CancellationToken)` — renvoie
  `IntentExtraction` (`RawJson`, `Payload`, `Warnings`). Le catalogue est fourni par l'appelant (lecture seule,
  par exemple `GET /api/public/catalog`) : le moteur n'accède jamais à la base de données. `IsReadyAsync(CancellationToken)`
  interroge également `/health`.
- Façade M2 (aucune route ajoutée ici) : `IM2SpeechToText.TranscribeAsync(Stream wav, CancellationToken)` renvoie
  `Task<string>`, et `IM2IntentExtractor.ExtractAsync(string text, AssistantCatalogHints hints, CancellationToken)`
  renvoie `Task<AssistantIntentDto>`. Le DTO officiel est dans `Pressing.Core.Dtos` et porte exactement les mêmes
  noms JSON snake_case. `AssistantClientFactory.CreateM2SpeechToText()` et `CreateM2IntentExtractor()` exposent ces
  façades. `M2SpeechToTextAdapter` et `M2IntentExtractorAdapter` permettent de consommer ces façades dans le pipeline M1
  sans dupliquer les types internes. `AssistantUnavailableException` dérive de `AssistantException` et est traitée
  comme `EngineUnavailable` par `LocalAssistantPipeline`.
- `AssistantCatalogHints(Categories, Services)` est la forme réduite demandée par M2. Pour les dates relatives et les
  synonymes, le pipeline M1 complet doit recevoir `CatalogHints(Categories, Services, ReferenceDate)` avec des
  `CatalogTerm` : la façade M2 ne doit pas être utilisée pour contourner ces garde-fous.
- `LocalAssistantPipeline.ProcessAsync(Stream wav, CatalogHints catalog, CancellationToken)` — chaîne les deux étapes et
  renvoie `PipelineResult` (`Ok`, `NotUnderstood`, `Silence`, `EngineUnavailable`, `InvalidAudio`).
- `AssistantClientFactory.CreatePipeline()` construit les clients HTTP avec les variables `ASSISTANT_*` documentées
  dans `.env.example`. Les URL sont forcées en boucle locale.
- `tools/assistant/consultation.ps1 -Texte "..."` (ou `-Wav`) illustre T1.6 : intention `find_order` lue à l'écran, sans accès à la base ni création de commande ; le résultat reste un brouillon à confirmer.
- `AssistantMessages.EngineNotStarted` contient exactement « L'assistant vocal n'est pas démarré ».

Contrat de sortie figé : `IntentPayload` dans `AssistantContracts.cs` et son miroir officiel
`AssistantIntentDto` dans `Pressing.Core.Dtos`, reliés par un mapping explicite (`ToDto` / `FromDto`).

```json
{
  "intent": "create_order | register_pickup | add_payment | update_item_status | find_order | unknown",
  "client": { "name": "Ngo Marie" | null, "phone": "699112233" | null },
  "items": [{ "category": "Chemise", "service": "Lavage + repassage", "quantity": 3, "express": false }],
  "ticket": "PRESS-2026-00142" | null,
  "amount": 5000 | null,
  "payment_method": "cash | mobile_money | card | transfer" | null,
  "deposit": 5000 | null,
  "pickup_date": "2026-12-02" | null,
  "item_status": "in_progress | ready" | null,
  "confidence": 0.0,
  "transcript": "texte reconnu"
}
```

Règles que le Membre 2 doit conserver : champ inconnu = `null` (aucune valeur métier par défaut), confiance < `0,6`
ou `unknown` ⇒ « je n'ai pas compris » + transcription, catégories/services validés contre le catalogue, et surtout
**aucune opération métier déclenchée directement** : le JSON est un brouillon à confirmer, à enregistrer via les
routes existantes (`POST /api/orders`, `/api/orders/{id}/payments`, `/api/orders/{id}/status`, ...).

`tools/assistant/RESULTATS.md` distingue les mesures réellement exécutées : banc live synthétique de 150 appels
(150/150 intentions, 85/85 articles, 0 erreur, p95 11,886 s), recalcul hors ligne et trois phrases TTS. Aucun WER
réel n'est publié : `eval/dataset.jsonl` n'est qu'un modèle ignoré par Git (150 lignes `R001`–`R150`) et `bench.ps1`
s'arrête tant que les 150 WAV et les consentements explicites ne sont pas fournis, sans écrire de résultat simulé.
Sur un poste neuf, `.\tools\assistant\start-ai.ps1 -Install` installe puis lance les deux moteurs en une seule
commande. Les seuils attendus restent ≥ 90 % d'intentions exactes, ≥ 85 % d'articles exacts et p95 < 5 s.

# Vitrine commerciale de Pressing Éclat

Site de présentation du produit (une page, sans dépendance) et brochure PDF, construits avec de **vraies captures**
du logiciel (données de démonstration).

| Fichier | Rôle |
| --- | --- |
| `index.html` | Vitrine : promesses, visite guidée, mise en service, éditions et tarifs, FAQ, contact |
| `config.js` | **Vos coordonnées commerciales** (WhatsApp, téléphone, e-mail, lien de téléchargement de l'essai) |
| `assets/captures/` | Captures réelles du Desktop |
| `Pressing-Eclat-Brochure.pdf` | Brochure A4 à envoyer aux prospects |
| `generer-brochure.ps1` | Régénère la brochure (Microsoft Edge) |

## Avant de publier

1. Renseignez `config.js` (un champ vide n'est pas affiché ; sans aucun contact, la section « Démonstration » ne
   montre aucun bouton).
2. Régénérez la brochure : `.\marketing\generer-brochure.ps1`.
3. Publiez le dossier `marketing/` sur n'importe quel hébergement statique (GitHub Pages, Netlify, Cloudflare Pages,
   hébergement de votre nom de domaine). Aucun serveur ni base de données n'est nécessaire.

Les tarifs affichés reprennent `docs/produit/PRODUIT-ET-LICENCE.md` : modifiez les deux ensemble.

## Mettre à jour les captures

```powershell
dotnet build PressingApp.sln -c Release
.\scripts\ci-selftest.ps1 -Port 5297 -Captures .\artifacts\captures
```

L'autotest lance une API jetable avec des données de démonstration (jamais vos données) et enregistre une capture de
chaque écran ; copiez les meilleures dans `marketing/assets/captures/` sous le même nom.

## Aperçu local

```powershell
python -m http.server 5199 --directory marketing
```

puis ouvrez http://localhost:5199.

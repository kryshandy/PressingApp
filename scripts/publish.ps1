<#
.SYNOPSIS
  Publie Pressing Éclat en Release dans dist\<version>\PressingEclat\ : un dossier prêt à copier, et son archive zip.
.DESCRIPTION
  Produit, pour Windows 64 bits (win-x64) :
    dist\<version>\PressingEclat\PressingEclat.exe    le Desktop (un seul fichier) : au lancement il demande si le poste
                                                      EST le serveur (il démarre alors l'API, le site et ngrok) ou se
                                                      connecte à un serveur
    dist\<version>\PressingEclat\api\                 l'API (Pressing.Api.exe)
    dist\<version>\PressingEclat\web\                 le site client (Pressing.Web.exe)
    dist\<version>\PressingEclat\scripts\             install-service.ps1 (services Windows, installation avancée)
    dist\<version>\PressingEclat\.env.example, README.md, GUIDE-UTILISATION.md, LISEZMOI-INSTALLATION.txt
    dist\<version>\PressingEclat-<version>-win-x64.zip
  Le fichier .env réel n'est JAMAIS copié : seul .env.example est livré (il ne contient aucun secret).
  ngrok.exe n'est pas inclus (licence) : LISEZMOI-INSTALLATION.txt explique où le télécharger.

  Choix par défaut : publication AUTONOME (self-contained) : le runtime .NET est embarqué, aucun prérequis sur les
  postes. Avec -DependantDuFramework, la livraison est bien plus petite mais exige « ASP.NET Core Runtime 10 » (serveur)
  et « .NET Desktop Runtime 10 » (postes) ; LISEZMOI-INSTALLATION.txt donne alors les commandes winget.
.PARAMETER Version
  Numéro de version du dossier de sortie. Défaut : <Version> de Directory.Build.props.
.PARAMETER Sortie
  Dossier racine de sortie (défaut : dist, ignoré par Git).
.PARAMETER AutonomeComplet
  Conservé pour compatibilité : la publication autonome est désormais le comportement par défaut.
.PARAMETER DependantDuFramework
  Publie sans embarquer le runtime .NET (livraison petite, runtimes à installer).
.PARAMETER SansTests
  Ne lance pas les tests avant la publication.
.PARAMETER SansZip
  Ne crée pas l'archive zip.
.PARAMETER Installeur
  Exige la création de l'installeur Inno Setup (PressingEclat-Setup-<version>.exe) : échoue si ISCC.exe est introuvable.
  Sans cette option, l'installeur est créé automatiquement si ISCC.exe est trouvé (PATH ou dossiers d'installation).
.PARAMETER SansInstalleur
  Ne crée pas l'installeur, même si Inno Setup est installé.
.EXAMPLE
  .\scripts\publish.ps1
  .\scripts\publish.ps1 -DependantDuFramework
  .\scripts\publish.ps1 -WhatIf     # affiche ce qui serait fait, sans rien publier
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$Version,
    [string]$Sortie = 'dist',
    [switch]$AutonomeComplet,
    [switch]$DependantDuFramework,
    [switch]$SansTests,
    [switch]$SansZip,
    [switch]$Installeur,
    [switch]$SansInstalleur
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not $Version) {
    [xml]$props = Get-Content (Join-Path $root 'Directory.Build.props') -Encoding UTF8
    $Version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
}
if (-not $Version) { throw "Version introuvable : passez -Version." }
if ($AutonomeComplet -and $DependantDuFramework) { throw "-AutonomeComplet et -DependantDuFramework sont incompatibles." }

$autonome = -not $DependantDuFramework
$racine = if ([System.IO.Path]::IsPathRooted($Sortie)) { $Sortie } else { Join-Path $root $Sortie }
$versionDossier = Join-Path $racine $Version
$cible = Join-Path $versionDossier 'PressingEclat'
$zip = Join-Path $versionDossier "PressingEclat-$Version-win-x64.zip"
$mode = if ($autonome) { 'autonome (self-contained)' } else { 'dépendant du framework' }
$selfContained = if ($autonome) { 'true' } else { 'false' }

$projets = @(
    @{ Nom = 'api'; Projet = 'src/Pressing.Api/Pressing.Api.csproj' },
    @{ Nom = 'web'; Projet = 'src/Pressing.Web/Pressing.Web.csproj' }
)
$projetDesktop = 'src/Pressing.Desktop/Pressing.Desktop.csproj'

Write-Host "==> Publication Pressing Éclat $Version ($mode, win-x64)" -ForegroundColor Cyan
Write-Host "    Dossier de sortie : $cible"

if (-not $PSCmdlet.ShouldProcess($cible, "Publier le Desktop (PressingEclat.exe), l'API et le site")) {
    foreach ($p in $projets) { Write-Host ("    [simulation] dotnet publish {0} -> {1}" -f $p.Projet, (Join-Path $cible $p.Nom)) }
    Write-Host ("    [simulation] dotnet publish {0} (un seul fichier) -> {1}" -f $projetDesktop, (Join-Path $cible 'PressingEclat.exe'))
    Write-Host "    [simulation] copie de .env.example, README.md, scripts\install-service.ps1 et LISEZMOI-INSTALLATION.txt"
    if (-not $SansZip) { Write-Host "    [simulation] archive $zip" }
    return
}

if (-not $SansTests) {
    Write-Host "==> Tests" -ForegroundColor Cyan
    dotnet test PressingApp.sln -c Release
    if ($LASTEXITCODE -ne 0) { throw "Des tests ont échoué : publication annulée (ou utilisez -SansTests)." }
}

if (Test-Path $versionDossier) { Remove-Item -Recurse -Force $versionDossier }
New-Item -ItemType Directory -Force $cible | Out-Null

foreach ($p in $projets) {
    $dossier = Join-Path $cible $p.Nom
    Write-Host "==> $($p.Nom)" -ForegroundColor Cyan
    dotnet publish $p.Projet -c Release -r win-x64 --self-contained $selfContained -o $dossier -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw "La publication de $($p.Nom) a échoué." }
}

# Desktop : un seul exe (les bibliothèques natives sont extraites au premier lancement), renommé PressingEclat.exe.
Write-Host "==> desktop (PressingEclat.exe)" -ForegroundColor Cyan
$temporaire = Join-Path $versionDossier '_desktop-tmp'
$optionsDesktop = @('-c', 'Release', '-r', 'win-x64', '--self-contained', $selfContained, '-o', $temporaire,
    '-p:DebugType=None', '-p:DebugSymbols=false')
if ($autonome) {
    $optionsDesktop += @('-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true')
}
dotnet publish $projetDesktop @optionsDesktop
if ($LASTEXITCODE -ne 0) { throw "La publication du Desktop a échoué." }
if ($autonome) {
    Copy-Item (Join-Path $temporaire 'Pressing.Desktop.exe') (Join-Path $cible 'PressingEclat.exe')
} else {
    # Dépendant du framework : l'exe a besoin de ses DLL ; elles restent à côté, dans le même dossier.
    Copy-Item (Join-Path $temporaire '*') $cible -Recurse -Force
    Rename-Item (Join-Path $cible 'Pressing.Desktop.exe') 'PressingEclat.exe'
}
Remove-Item -Recurse -Force $temporaire

Write-Host "==> Fichiers d'accompagnement" -ForegroundColor Cyan
# Seul .env.example (modèle sans secret) est livré : le fichier .env réel n'est jamais copié.
Copy-Item (Join-Path $root '.env.example') (Join-Path $cible '.env.example')
Copy-Item (Join-Path $root 'README.md') (Join-Path $cible 'README.md')
Copy-Item (Join-Path $root 'docs\GUIDE-UTILISATION.md') (Join-Path $cible 'GUIDE-UTILISATION.md')
# Guide de lancement pour l'installateur (le guide du créateur, réservé à l'éditeur, n'est jamais livré).
Copy-Item (Join-Path $root 'docs\GUIDE-LANCEMENT.md') (Join-Path $cible 'GUIDE-LANCEMENT.md')
New-Item -ItemType Directory -Force (Join-Path $cible 'scripts') | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'install-service.ps1') (Join-Path $cible 'scripts\install-service.ps1')

$prerequis = if ($autonome) {
@"
Cette livraison est AUTONOME : le runtime .NET est inclus. Aucun prérequis (ni .NET, ni ASP.NET Core).
"@
} else {
@"
Cette livraison est DÉPENDANTE DU FRAMEWORK : installez une fois (Invite de commandes ou PowerShell) :
  - sur le serveur (API et site)  : winget install Microsoft.DotNet.AspNetCore.10   (ASP.NET Core Runtime 10)
  - sur chaque poste              : winget install Microsoft.DotNet.DesktopRuntime.10 (.NET Desktop Runtime 10)
Sans accès à winget : téléchargez « ASP.NET Core Runtime 10 » / « .NET Desktop Runtime 10 »
(Windows x64) sur https://dotnet.microsoft.com/download/dotnet/10.0
"@
}

$lisezMoi = @"
PRESSING ÉCLAT — INSTALLATION (version $Version)
==================================================

Contenu de l'archive : PressingEclat-Setup-$Version.exe (installeur), le dossier portable PressingEclat\ et ce fichier.
Contenu du dossier PressingEclat\
  PressingEclat.exe  l'application Windows du personnel (à lancer sur TOUS les postes)
  api\                l'API (base de données, e-mails, sauvegardes) : lancée par PressingEclat.exe sur le serveur
  web\                le site web des clients : lancé par PressingEclat.exe sur le serveur
  scripts\            install-service.ps1 : installation avancée en services Windows (facultatif)
  .env.example, README.md

PRÉREQUIS
$prerequis

1. LE POSTE SERVEUR (un seul ordinateur, allumé pendant les heures d'ouverture)
  1. Installez : lancez PressingEclat-Setup-$Version.exe (installation pour l'utilisateur courant ou pour tous, au choix),
     ou copiez le dossier portable PressingEclat\ du zip, par exemple dans C:\PressingEclat\.
  2. Fichier .env du serveur (clés CamerPay, SasPay, WhatsApp, e-mails, mot de passe administrateur). Il n'est JAMAIS
     dans le setup ni dans le zip. Trois façons de le fournir, sur le poste SERVEUR uniquement :
       - dans le setup, page « Fichier de configuration du serveur » : choisissez votre .env (par exemple sur une clé USB) ;
       - au premier lancement en mode serveur, si aucun .env n'est trouvé, l'application propose « Importer un fichier .env »
         (ou « Continuer avec la configuration par défaut » : paiements, WhatsApp et e-mails simulés) ;
       - à la main : copiez .env.example en .env, dans le même dossier que PressingEclat.exe, puis complétez-le.
     Un .env déjà présent n'est jamais écrasé (une mise à jour conserve la configuration) ni supprimé à la désinstallation.
     Il reste modifiable à la main ; Paramètres, « Serveur et webhooks » affiche son emplacement. Vérifiez au minimum :
       PRESSING_ADMIN_PASSWORD   un mot de passe long et unique (lu une seule fois, à la création de la base)
       PRESSING_SEED_DEMO=false  pas de données de démonstration en production
       BACKUP_COPY_PATH          un second disque ou une clé USB pour la copie des sauvegardes
     Le fichier .env contient des secrets (clés CamerPay, SasPay, WhatsApp...) : ne le copiez pas ailleurs, ne l'envoyez
     jamais par e-mail ni sur GitHub.
  3. Pare-feu : ouvrez les ports 5180 (API) et 5181 (site) pour les autres postes. PowerShell EN ADMINISTRATEUR :
         New-NetFirewallRule -DisplayName "Pressing API"  -Direction Inbound -Protocol TCP -LocalPort 5180 -Action Allow -Profile Private
         New-NetFirewallRule -DisplayName "Pressing Site" -Direction Inbound -Protocol TCP -LocalPort 5181 -Action Allow -Profile Private
  4. Lancez PressingEclat.exe. Au premier lancement, la fenêtre « Configuration du poste » demande le rôle du poste :
     choisissez « Ce poste est le serveur du pressing ». L'application démarre alors, sans fenêtre, l'API puis le site
     (journaux dans le dossier logs\), attend qu'ils répondent, puis affiche la connexion
     (compte admin créé au premier démarrage : voir README.md).
  5. À la fermeture, l'application demande « Arrêter aussi le serveur ? » : Oui arrête l'API, le site et ngrok lancés par
     elle ; Non les laisse tourner pour les autres postes. Elle n'arrête jamais un processus qu'elle n'a pas lancé.
  Adresse du poste serveur pour les autres postes : son adresse IP (commande « ipconfig », ligne « Adresse IPv4 »).
  Le serveur doit garder la même adresse : réservez-la dans le routeur.

2. LES AUTRES POSTES (comptoir)
  Un poste client n'a JAMAIS besoin de fichier .env : seulement l'adresse du serveur, enregistrée par l'application.
  1. Installez avec le setup (laissez vide la page « Fichier de configuration du serveur »), ou copiez PressingEclat.exe seul
     sur le poste (les dossiers api\ et web\ n'y sont pas nécessaires).
  2. Lancez-le. Dans « Configuration du poste », choisissez « Se connecter au serveur », saisissez l'adresse IP (ou le nom)
     du poste serveur et le port (5180), cliquez « Tester la connexion » (message vert attendu), puis « Enregistrer ».
  3. Pour changer plus tard : écran de connexion, lien « Changer de serveur ».
  Le choix est enregistré dans %LOCALAPPDATA%\PressingEclat\poste.json.
  Ordre de priorité de l'adresse de l'API : 1. PRESSING_PUBLIC_API_URL du fichier .env (à côté de l'exe) ;
  2. le choix « Configuration du poste » ; 3. http://localhost:5180.

3. RECEVOIR LES WEBHOOKS DE PAIEMENT AVEC NGROK (facultatif, sur le poste serveur)
  CamerPay et SasPay préviennent l'application d'un paiement en appelant une adresse https PUBLIQUE. Sans cela, l'application
  vérifie quand même les paiements en relisant leur statut (toutes les 2 minutes et à l'ouverture de la page de retour).
  1. Téléchargez ngrok pour Windows : https://ngrok.com/download (ngrok.exe n'est pas inclus dans ce dossier : licence).
     Placez ngrok.exe à côté de PressingEclat.exe, ou installez-le pour qu'il soit dans le PATH.
  2. Créez un compte ngrok gratuit et enregistrez votre jeton (une seule fois) :
         ngrok config add-authtoken <votre-jeton>
     (ou renseignez NGROK_AUTHTOKEN dans le .env).
  3. Dans le .env : NGROK_ENABLED=true. Relancez PressingEclat.exe : il démarre ngrok, lit l'adresse publique (qui change à
     chaque lancement), puis démarre l'API avec cette adresse : l'adresse de rappel envoyée à CamerPay l'utilise
     automatiquement (variable PRESSING_PUBLIC_WEBHOOK_URL, calculée par l'application).
  4. Desktop, Paramètres, « Serveur et webhooks » : l'adresse complète de chaque webhook (CamerPay et SasPay) avec un
     bouton « Copier » : collez-les dans les tableaux de bord CamerPay et SasPay (elles changent à chaque lancement de ngrok
     avec le plan gratuit ; un domaine fixe ngrok évite de les redéclarer).
  Si ngrok est absent ou échoue, l'application fonctionne quand même : un avertissement s'affiche sur l'écran de connexion.

4. INSTALLATION EN SERVICES WINDOWS (facultatif, serveur sans session ouverte)
  PowerShell EN ADMINISTRATEUR dans ce dossier :
         Set-ExecutionPolicy -Scope Process Bypass
         .\scripts\install-service.ps1
  Les services « PressingEclatApi » et « PressingEclatWeb » démarrent avec Windows ; le Desktop détecte alors qu'ils tournent
  déjà et ne les arrête jamais. (ngrok n'est lancé que par le Desktop : le mode services n'a pas de tunnel automatique.)
  Désinstallation : .\scripts\install-service.ps1 -Desinstaller (la base et les sauvegardes sont conservées).

SAUVEGARDES ET RESTAURATION
  Une sauvegarde vérifiée est créée chaque jour (BACKUP_HOUR, 22 h par défaut) dans le dossier de sauvegarde,
  conservée 30 jours (BACKUP_RETENTION_DAYS) et copiée dans BACKUP_COPY_PATH si renseigné.
  Pour restaurer : fermez PressingEclat.exe en arrêtant le serveur, remplacez pressing.db par la sauvegarde choisie,
  supprimez pressing.db-wal et pressing.db-shm, puis relancez (détails : README.md, section 7).

MISE À JOUR
  Sauvegardez (Desktop, Paramètres, Sauvegardes), fermez l'application en arrêtant le serveur, remplacez PressingEclat.exe et
  les dossiers api\ et web\ par ceux de la nouvelle version (le fichier .env et la base ne changent pas), relancez. Les
  migrations de la base s'appliquent seules au démarrage, après une sauvegarde automatique « avant-migration ».

EN CAS DE PROBLÈME
  Journaux du serveur : dossier logs\ (api.log, web.log, ngrok.log) ; journal du Desktop : %LOCALAPPDATA%\PressingEclat\desktop.log.
"@
# Fichier texte en UTF-8 avec BOM et fins de ligne Windows : lisible tel quel dans le Bloc-notes.
$lisezMoi = ($lisezMoi -replace "`r`n", "`n") -replace "`n", "`r`n"
[System.IO.File]::WriteAllText((Join-Path $cible 'LISEZMOI-INSTALLATION.txt'), $lisezMoi, (New-Object System.Text.UTF8Encoding($true)))

# Garde-fou : aucun fichier .env réel (ni aucune clé secrète) ne doit se retrouver dans la livraison.
$interdits = @(Get-ChildItem $cible -Recurse -Force -File | Where-Object { $_.Name -in @('.env', '.env.local', 'jwt.key') -or $_.Extension -in @('.db', '.db-wal', '.db-shm') })
if ($interdits.Count -gt 0) { throw "Fichier sensible dans la livraison : $($interdits[0].FullName)" }

# Installeur Inno Setup (facultatif) : le setup ne contient que le dossier publié (donc jamais de .env).
$setup = Join-Path $versionDossier "PressingEclat-Setup-$Version.exe"
$iscc = $null
if (-not $SansInstalleur) {
    $candidats = @(
        (Get-Command ISCC.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    ) | Where-Object { $_ -and (Test-Path $_) }
    $iscc = $candidats | Select-Object -First 1
    if (-not $iscc -and $Installeur) { throw "Inno Setup (ISCC.exe) est introuvable : installez-le (https://jrsoftware.org/isdl.php) ou retirez -Installeur." }
}
if ($iscc) {
    Write-Host "==> Installeur Inno Setup" -ForegroundColor Cyan
    & $iscc "/DAppVersion=$Version" "/DSourceDir=$cible" "/DOutputDir=$versionDossier" "/Q" (Join-Path $root 'installer\PressingEclat.iss')
    if ($LASTEXITCODE -ne 0) { throw "La compilation de l'installeur a échoué." }
} elseif (-not $SansInstalleur) {
    Write-Host "    Inno Setup introuvable : installeur non créé (voir LISEZMOI / README, section Déploiement)." -ForegroundColor Yellow
}

if (-not $SansZip) {
    # Archive finale : setup (si créé), dossier portable PressingEclat\ et LISEZMOI à la racine.
    Write-Host "==> Archive zip" -ForegroundColor Cyan
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path $zip) { Remove-Item -Force $zip }
    # Entrées écrites une à une avec des « / » (Windows PowerShell 5.1 écrirait des « \ », non standard).
    $archive = [System.IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        $prefixe = $cible.TrimEnd('\') + '\'
        foreach ($fichier in Get-ChildItem $cible -Recurse -File -Force) {
            $nom = 'PressingEclat/' + $fichier.FullName.Substring($prefixe.Length).Replace('\', '/')
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $fichier.FullName, $nom, [System.IO.Compression.CompressionLevel]::Optimal)
        }
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $cible 'LISEZMOI-INSTALLATION.txt'), 'LISEZMOI-INSTALLATION.txt')
        if (Test-Path $setup) {
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $setup, (Split-Path $setup -Leaf), [System.IO.Compression.CompressionLevel]::NoCompression)
        }
    } finally { $archive.Dispose() }
}

$octets = (Get-ChildItem $cible -Recurse -File | Measure-Object -Property Length -Sum).Sum
Write-Host ""
Write-Host ("Publication terminée : {0} ({1:N1} Mo, {2})" -f $cible, ($octets / 1MB), $mode) -ForegroundColor Green
foreach ($p in $projets) {
    $taille = (Get-ChildItem (Join-Path $cible $p.Nom) -Recurse -File | Measure-Object -Property Length -Sum).Sum
    Write-Host ("  {0,-8} {1,8:N1} Mo" -f $p.Nom, ($taille / 1MB))
}
$exe = Get-Item (Join-Path $cible 'PressingEclat.exe')
Write-Host ("  {0,-8} {1,8:N1} Mo (PressingEclat.exe)" -f 'desktop', ($exe.Length / 1MB))
if (Test-Path $setup) { Write-Host ("  setup    {0,8:N1} Mo ({1})" -f ((Get-Item $setup).Length / 1MB), $setup) }
if (-not $SansZip) { Write-Host ("  zip      {0,8:N1} Mo ({1})" -f ((Get-Item $zip).Length / 1MB), $zip) }

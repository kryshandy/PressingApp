<#
.SYNOPSIS
  Installe et démarre le serveur PostgreSQL embarqué de Pressing Éclat, puis crée la base applicative.
.DESCRIPTION
  Appelé par l'installeur (et par install-service.ps1) pour qu'aucune base externe ne soit nécessaire :
    - initialise un cluster PostgreSQL dans -DataDir (initdb, authentification SCRAM, écoute 127.0.0.1 uniquement) ;
    - enregistre le service Windows -ServiceName (démarrage automatique) et le démarre ;
    - crée la base -DbName si elle manque ;
    - renseigne le fichier .env (PRESSING_DB_HOST/PORT/NAME/USER/PASSWORD, PRESSING_DATA_DIR) sans écraser
      les autres réglages. Un .env déjà configuré est conservé : le mot de passe PostgreSQL existant est réutilisé.
  À lancer EN ADMINISTRATEUR. Les données restent dans -DataDir, jamais supprimées par une mise à jour.
.PARAMETER InstallDir
  Dossier d'installation contenant pgsql\bin (défaut : parent de scripts\).
.PARAMETER DataDir
  Dossier des données PostgreSQL (défaut : C:\ProgramData\PressingEclat\pgsql-data).
.PARAMETER AppDataDir
  Dossier local de l'application (jwt.key, clés de protection, photos, licence) écrit dans PRESSING_DATA_DIR
  (défaut : C:\ProgramData\PressingEclat).
.PARAMETER EnvFile
  Fichier .env à renseigner (défaut : <InstallDir>\.env).
.PARAMETER Port
  Port d'écoute (défaut : celui du .env, sinon 5432 ou le premier port libre suivant).
.PARAMETER ServiceName
  Nom du service Windows (défaut : PressingEclatPostgres).
.EXAMPLE
  .\scripts\init-postgres.ps1 -InstallDir "C:\Program Files\PressingEclat"
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Split-Path -Parent $PSScriptRoot),
    [string]$DataDir = (Join-Path $env:ProgramData 'PressingEclat\pgsql-data'),
    [string]$AppDataDir = (Join-Path $env:ProgramData 'PressingEclat'),
    [string]$EnvFile,
    [int]$Port = 0,
    [string]$ServiceName = 'PressingEclatPostgres',
    [string]$DbName = 'pressing',
    [string]$DbUser = 'pressing'
)

$ErrorActionPreference = 'Stop'

if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Ce script doit être lancé en administrateur (installation d'un service Windows)."
}
if ($DbName -notmatch '^[A-Za-z0-9_]+$' -or $DbUser -notmatch '^[A-Za-z0-9_]+$') {
    throw "Nom de base ou d'utilisateur invalide."
}

$InstallDir = [IO.Path]::GetFullPath($InstallDir)
$DataDir = [IO.Path]::GetFullPath($DataDir)
$AppDataDir = [IO.Path]::GetFullPath($AppDataDir)
if (-not $EnvFile) { $EnvFile = Join-Path $InstallDir '.env' }
$bin = Join-Path $InstallDir 'pgsql\bin'
$pgCtl = Join-Path $bin 'pg_ctl.exe'
$initdb = Join-Path $bin 'initdb.exe'
$psql = Join-Path $bin 'psql.exe'
$createdb = Join-Path $bin 'createdb.exe'
$pgIsReady = Join-Path $bin 'pg_isready.exe'

if (-not (Test-Path $initdb)) {
    throw "Serveur PostgreSQL embarqué introuvable : $bin. Réinstallez Pressing Éclat (composant serveur)."
}

function Read-Env {
    param([string]$Path)
    $values = @{}
    if (Test-Path $Path) {
        foreach ($line in [IO.File]::ReadAllLines($Path)) {
            $clean = $line.Trim()
            if ($clean.Length -eq 0 -or $clean.StartsWith('#')) { continue }
            $index = $clean.IndexOf('=')
            if ($index -gt 0) {
                $values[$clean.Substring(0, $index).Trim()] = $clean.Substring($index + 1).Trim()
            }
        }
    }
    return $values
}

function Set-EnvValues {
    param([string]$Path, [hashtable]$Values, [string[]]$RemoveKeys = @())
    $lines = [System.Collections.Generic.List[string]]::new()
    if (Test-Path $Path) {
        foreach ($line in [IO.File]::ReadAllLines($Path)) { $lines.Add($line) }
    } else {
        $lines.Add('# Configuration du serveur Pressing Éclat. Modifiable dans Paramètres → Intégrations.')
    }

    foreach ($key in @($RemoveKeys)) {
        for ($i = $lines.Count - 1; $i -ge 0; $i--) {
            if ($lines[$i] -match ('^\s*' + [regex]::Escape($key) + '\s*=')) { $lines.RemoveAt($i) }
        }
    }

    foreach ($key in $Values.Keys) {
        for ($i = $lines.Count - 1; $i -ge 0; $i--) {
            if ($lines[$i] -match ('^\s*' + [regex]::Escape($key) + '\s*=')) { $lines.RemoveAt($i) }
        }
        $lines.Add("$key=$($Values[$key])")
    }

    $directory = Split-Path -Parent $Path
    if ($directory -and -not (Test-Path $directory)) { New-Item -ItemType Directory -Force $directory | Out-Null }
    [IO.File]::WriteAllLines($Path, $lines, (New-Object System.Text.UTF8Encoding($false)))
}

function New-Password {
    $bytes = New-Object byte[] 24
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    return [Convert]::ToBase64String($bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=')
}

function Test-PortFree {
    param([int]$Candidate)
    $listener = $null
    try {
        $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, $Candidate)
        $listener.Start()
        return $true
    } catch {
        return $false
    } finally {
        if ($listener) { $listener.Stop() }
    }
}

function Set-PostgresConfig {
    param([string]$DataDirectory, [int]$ListenPort)
    $file = Join-Path $DataDirectory 'postgresql.conf'
    $lines = @([IO.File]::ReadAllLines($file) | Where-Object {
        $_ -notmatch '^\s*listen_addresses\s*=' -and
        $_ -notmatch '^\s*port\s*=' -and
        $_ -notmatch '^\s*password_encryption\s*='
    })
    $lines += "listen_addresses = '127.0.0.1'"
    $lines += "port = $ListenPort"
    $lines += "password_encryption = 'scram-sha-256'"
    [IO.File]::WriteAllLines($file, $lines, (New-Object System.Text.UTF8Encoding($false)))
}

$envValues = Read-Env -Path $EnvFile
if ($envValues['PRESSING_DB_CONNECTION']) {
    Write-Host "Connexion PostgreSQL fournie dans le .env (PRESSING_DB_CONNECTION) : installation du serveur embarqué ignorée."
    exit 0
}

$password = $envValues['PRESSING_DB_PASSWORD']
$initialized = Test-Path (Join-Path $DataDir 'PG_VERSION')

if ($initialized -and [string]::IsNullOrWhiteSpace($password)) {
    throw "Le cluster PostgreSQL existe déjà ($DataDir) mais PRESSING_DB_PASSWORD manque dans $EnvFile. Restaurez le .env d'origine avant de relancer."
}

if ([string]::IsNullOrWhiteSpace($password)) { $password = New-Password }

if ($Port -le 0) {
    if ($initialized) {
        # Cluster déjà créé : conserver le port inscrit dans postgresql.conf (le .env peut être absent).
        $configured = Select-String -Path (Join-Path $DataDir 'postgresql.conf') -Pattern '^\s*port\s*=\s*(\d+)' |
            Select-Object -First 1
        if ($configured) { $Port = [int]$configured.Matches[0].Groups[1].Value }
        elseif ($envValues['PRESSING_DB_PORT'] -match '^\d+$') { $Port = [int]$envValues['PRESSING_DB_PORT'] }
    }
    if ($Port -le 0) {
        # Nouveau cluster : réutiliser le port demandé seulement s'il est libre (un autre serveur peut déjà
        # occuper 5432), sinon prendre le premier port libre à partir de 5432.
        $candidate = 0
        if ($envValues['PRESSING_DB_PORT'] -match '^\d+$') { $candidate = [int]$envValues['PRESSING_DB_PORT'] }
        if ($candidate -gt 0 -and (Test-PortFree -Candidate $candidate)) {
            $Port = $candidate
        } else {
            $Port = 5432
            while (-not (Test-PortFree -Candidate $Port) -and $Port -lt 5450) { $Port++ }
        }
    }
}

if (-not $initialized) {
    Write-Host "Initialisation du cluster PostgreSQL dans $DataDir..."
    New-Item -ItemType Directory -Force $DataDir | Out-Null
    $pwFile = Join-Path ([IO.Path]::GetTempPath()) ('pressing-pg-' + [guid]::NewGuid().ToString('N') + '.txt')
    [IO.File]::WriteAllText($pwFile, $password, (New-Object System.Text.ASCIIEncoding))
    try {
        & $initdb -D $DataDir -U $DbUser --pwfile=$pwFile -A scram-sha-256 -E UTF8 --locale=C
        if ($LASTEXITCODE -ne 0) { throw "initdb a échoué (code $LASTEXITCODE)." }
    } finally {
        Remove-Item $pwFile -Force -ErrorAction SilentlyContinue
    }

    # Le service Windows tourne sous le compte LocalSystem : il doit pouvoir lire/écrire le cluster
    # même si initdb a posé des droits restrictifs pour l'administrateur qui l'a créé.
    & icacls.exe $DataDir /grant '*S-1-5-18:(OI)(CI)F' /T /C /Q | Out-Null
}

Set-PostgresConfig -DataDirectory $DataDir -ListenPort $Port

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if (-not $service) {
    Write-Host "Enregistrement du service Windows $ServiceName (démarrage automatique)..."
    & $pgCtl register -N $ServiceName -D $DataDir -S auto
    if ($LASTEXITCODE -ne 0) { throw "Enregistrement du service PostgreSQL impossible (code $LASTEXITCODE)." }
    & sc.exe description $ServiceName "Serveur PostgreSQL embarqué de Pressing Éclat (écoute 127.0.0.1)." | Out-Null
    & sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/5000/restart/30000 | Out-Null
}

$service = Get-Service -Name $ServiceName
if ($service.Status -eq 'Running') {
    Restart-Service -Name $ServiceName -Force
} else {
    Start-Service -Name $ServiceName
}

Write-Host "Attente du serveur PostgreSQL sur 127.0.0.1:$Port..."
$ready = $false
for ($i = 0; $i -lt 60; $i++) {
    & $pgIsReady -h 127.0.0.1 -p $Port -U $DbUser -q | Out-Null
    if ($LASTEXITCODE -eq 0) { $ready = $true; break }
    Start-Sleep -Milliseconds 500
}
if (-not $ready) { throw "Le serveur PostgreSQL ne répond pas sur le port $Port (voir le journal des événements Windows, service $ServiceName)." }

$env:PGPASSWORD = $password
try {
    $exists = & $psql -h 127.0.0.1 -p $Port -U $DbUser -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = '$DbName'"
    if (($exists | Out-String).Trim() -ne '1') {
        Write-Host "Création de la base $DbName..."
        & $createdb -h 127.0.0.1 -p $Port -U $DbUser -E UTF8 $DbName
        if ($LASTEXITCODE -ne 0) { throw "Création de la base $DbName impossible (code $LASTEXITCODE)." }
    }
} finally {
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
}

$dataRoot = $AppDataDir
Set-EnvValues -Path $EnvFile -RemoveKeys @('PRESSING_DB_PATH') -Values @{
    'PRESSING_DB_HOST'     = '127.0.0.1'
    'PRESSING_DB_PORT'     = "$Port"
    'PRESSING_DB_NAME'     = $DbName
    'PRESSING_DB_USER'     = $DbUser
    'PRESSING_DB_PASSWORD' = $password
    'PRESSING_DATA_DIR'    = $dataRoot
    'PRESSING_BACKUP_PATH' = (Join-Path $dataRoot 'Backups')
}

New-Item -ItemType Directory -Force $dataRoot | Out-Null
New-Item -ItemType Directory -Force (Join-Path $dataRoot 'Backups') | Out-Null
Write-Host "PostgreSQL embarqué prêt : service $ServiceName, base $DbName sur 127.0.0.1:$Port."
exit 0

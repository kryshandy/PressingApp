<#
.SYNOPSIS
  Arrête et désenregistre le service PostgreSQL embarqué de Pressing Éclat (sans supprimer les données).
.DESCRIPTION
  Appelé par l'installeur à la désinstallation, avant la suppression du dossier d'installation, car le service
  pointe vers pgsql\bin. Le dossier de données (C:\ProgramData\PressingEclat\pgsql-data) et les sauvegardes sont
  CONSERVÉS : une réinstallation retrouve la base intacte. Utilisez -SupprimerDonnees pour tout effacer.
.PARAMETER InstallDir
  Dossier d'installation contenant pgsql\bin (défaut : parent de scripts\).
.PARAMETER DataDir
  Dossier des données PostgreSQL (défaut : C:\ProgramData\PressingEclat\pgsql-data).
.PARAMETER ServiceName
  Nom du service Windows (défaut : PressingEclatPostgres).
.PARAMETER SupprimerDonnees
  Supprime aussi le dossier des données PostgreSQL.
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Split-Path -Parent $PSScriptRoot),
    [string]$DataDir = (Join-Path $env:ProgramData 'PressingEclat\pgsql-data'),
    [string]$ServiceName = 'PressingEclatPostgres',
    [switch]$SupprimerDonnees
)

$ErrorActionPreference = 'Stop'
$InstallDir = [IO.Path]::GetFullPath($InstallDir)
$DataDir = [IO.Path]::GetFullPath($DataDir)
$pgCtl = Join-Path $InstallDir 'pgsql\bin\pg_ctl.exe'

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($service) {
    try {
        if ($service.Status -ne 'Stopped') { Stop-Service -Name $ServiceName -Force }
    } catch {
        Write-Warning "Arrêt du service $ServiceName impossible : $($_.Exception.Message)"
    }

    if (Test-Path $pgCtl) {
        & $pgCtl unregister -N $ServiceName 2>$null
    }
    if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
        # Repli si pg_ctl ne peut plus lire le dossier de données (dossier déplacé).
        & sc.exe delete $ServiceName | Out-Null
    }
    Write-Host "Service PostgreSQL $ServiceName désinstallé."
}

if ($SupprimerDonnees -and (Test-Path $DataDir)) {
    Remove-Item -Recurse -Force $DataDir
    Write-Host "Données PostgreSQL supprimées : $DataDir"
} else {
    Write-Host "Données PostgreSQL conservées : $DataDir"
}

exit 0

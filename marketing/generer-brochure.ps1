<#
.SYNOPSIS
  Génère la brochure PDF (A4) de la vitrine avec Microsoft Edge, sans serveur.
.DESCRIPTION
  Renseignez d'abord vos coordonnées dans marketing\config.js, puis lancez :
    .\marketing\generer-brochure.ps1
  Le fichier marketing\Pressing-Eclat-Brochure.pdf est (re)créé.
#>
$ErrorActionPreference = 'Stop'
$edge = @(
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw "Microsoft Edge est introuvable : imprimez index.html en PDF depuis un navigateur (Ctrl+P, A4, arrière-plans activés)." }

$page = Join-Path $PSScriptRoot 'index.html'
$sortie = Join-Path $PSScriptRoot 'Pressing-Eclat-Brochure.pdf'
$url = ([System.Uri]$page).AbsoluteUri
& $edge --headless=new --disable-gpu --no-pdf-header-footer --virtual-time-budget=5000 --allow-file-access-from-files "--print-to-pdf=$sortie" $url | Out-Null
Start-Sleep -Milliseconds 500
if (-not (Test-Path $sortie)) { throw "La brochure n'a pas été créée." }
Write-Host ("Brochure créée : {0} ({1:N0} Ko)" -f $sortie, ((Get-Item $sortie).Length / 1KB)) -ForegroundColor Green

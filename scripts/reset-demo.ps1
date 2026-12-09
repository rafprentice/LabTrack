<#
  LabTrack - start over with only the demo data (Windows / PowerShell)

  Replaces your local database (LabTrack\app.db) with a fresh one that has the Admin plus the demo
  data: 2 organizations, 6 students, 3 laboratories, 10 equipment items and about 30 borrow requests.
  A copy of the old database is kept in LabTrack\backups first. GitHub is not affected.

  Stop the app first (Ctrl + C in its terminal). Then, from the repository folder:
    powershell -ExecutionPolicy Bypass -File .\scripts\reset-demo.ps1

  It starts the app when it's done. Demo accounts use the password Demo@12345.
#>
param(
    [switch]$Yes   # skip the question
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repoRoot "LabTrack"
if (-not (Test-Path (Join-Path $project "LabTrack.csproj"))) {
    Write-Host "ERROR: LabTrack project not found. Run this from your LabTrack repository folder." -ForegroundColor Red
    exit 1
}
$db = Join-Path $project "app.db"

Write-Host ""
Write-Host "LabTrack: start over with the demo data" -ForegroundColor Cyan
Write-Host "  Everything in your local database (LabTrack\app.db) is replaced: accounts you made,"
Write-Host "  requests, labs and equipment. A backup copy is kept in LabTrack\backups. GitHub is not affected."
Write-Host ""
if (-not $Yes) {
    $answer = Read-Host "Continue? (y/n)"
    if ($answer -notmatch '^(y|yes)$') { Write-Host "Nothing changed."; exit 0 }
}

# The app keeps the database open while it runs, so it must be stopped first.
if (Test-Path -LiteralPath $db) {
    try {
        $stream = [System.IO.File]::Open($db, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        $stream.Close()
    } catch {
        Write-Host "ERROR: LabTrack is still running (the database is in use)." -ForegroundColor Red
        Write-Host "       Stop it with Ctrl + C in the terminal where it runs, then run this again." -ForegroundColor Red
        exit 1
    }
}

$files = @(@("app.db", "app.db-shm", "app.db-wal") | ForEach-Object { Join-Path $project $_ } | Where-Object { Test-Path -LiteralPath $_ })
if ($files.Count -gt 0) {
    $backupDir = Join-Path $project "backups"
    New-Item -ItemType Directory -Path $backupDir -Force | Out-Null
    $stamp = Get-Date -Format "yyyyMMdd-HHmmss"
    foreach ($file in $files) {
        $name = (Split-Path $file -Leaf) -replace '^app\.db', "app-$stamp.db"
        Copy-Item -LiteralPath $file -Destination (Join-Path $backupDir $name)
    }
    foreach ($file in $files) { Remove-Item -LiteralPath $file -Force }
    Write-Host "   Old database saved as LabTrack\backups\app-$stamp.db" -ForegroundColor DarkGray
} else {
    Write-Host "   No database yet, nothing to back up." -ForegroundColor DarkGray
}

Write-Host "   Starting LabTrack with the demo data (the first start takes a little longer)..." -ForegroundColor DarkGray
& (Join-Path $PSScriptRoot "run.ps1") -Demo

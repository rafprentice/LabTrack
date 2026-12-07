<#
  LabTrack - run the app (Windows / PowerShell)

  From the repository folder, in the VS Code terminal:
    .\scripts\run.ps1

  If Windows blocks the script, run it like this instead:
    powershell -ExecutionPolicy Bypass -File .\scripts\run.ps1

  Load demo accounts, labs, equipment and borrow requests (first time only):
    powershell -ExecutionPolicy Bypass -File .\scripts\run.ps1 -Demo

  Stop the app with Ctrl + C.
#>
param(
    [switch]$Demo
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repoRoot "LabTrack"

if (-not (Test-Path (Join-Path $project "LabTrack.csproj"))) {
    Write-Host "ERROR: LabTrack project not found. Run setup first." -ForegroundColor Red
    exit 1
}

# Restore the repo's tools (dotnet-ef) - needed once per computer, harmless after that.
Push-Location $repoRoot
try {
    & dotnet tool restore
    if ($LASTEXITCODE -ne 0) { Write-Host "ERROR: 'dotnet tool restore' failed." -ForegroundColor Red; exit 1 }
}
finally { Pop-Location }

# Read the app's address from the launch profile so everyone in the group uses the same port.
$launch = Get-Content (Join-Path $project "Properties/launchSettings.json") -Raw | ConvertFrom-Json
$url = $launch.profiles.http.applicationUrl

Write-Host ""
Write-Host "LabTrack is starting..." -ForegroundColor Cyan
Write-Host "  Open:         $url/Admin/Dashboard   (Ctrl + click)"
Write-Host "  Admin login:  admin@labtrack.local  /  Admin@12345"
if ($Demo) {
    Write-Host "  Demo data:    ON (loads once). Demo accounts use the password Demo@12345" -ForegroundColor Yellow
}
Write-Host "  Stop:         Ctrl + C"
Write-Host ""

# Run from inside the project folder so the SQLite file (app.db) is created there.
Push-Location $project
try {
    if ($Demo) { $env:SeedDemoData = "true" }
    & dotnet run --launch-profile http
}
finally {
    Remove-Item Env:\SeedDemoData -ErrorAction SilentlyContinue
    Pop-Location
}

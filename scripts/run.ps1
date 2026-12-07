<#
  LabTrack - run the app (Windows / PowerShell)

  From the repository folder, in the VS Code terminal:
    .\scripts\run.ps1

  If Windows blocks the script, run it like this instead:
    powershell -ExecutionPolicy Bypass -File .\scripts\run.ps1

  Stop the app with Ctrl + C.
#>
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
Write-Host "  Stop:         Ctrl + C"
Write-Host ""

# Run from inside the project folder so the SQLite file (app.db) is created there.
Push-Location $project
try {
    & dotnet run --launch-profile http
}
finally { Pop-Location }

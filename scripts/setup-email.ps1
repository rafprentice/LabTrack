<#
  LabTrack - turn on email copies of notifications through Gmail (Windows / PowerShell)

  Saves the Gmail address and its App Password in .NET user secrets: a file in your Windows
  user profile, OUTSIDE the repository, so they never go to GitHub. The password is typed
  hidden and is not saved in the terminal history.

  Before you run it: the Gmail account needs 2-Step Verification and an App Password
  (Google Account > Security > 2-Step Verification > App passwords). See docs/SHOULD-FEATURES.md.

  From the repository folder, in the VS Code terminal:
    powershell -ExecutionPolicy Bypass -File .\scripts\setup-email.ps1        (turn email on)
    powershell -ExecutionPolicy Bypass -File .\scripts\setup-email.ps1 -Off   (turn email off)
#>
param(
    [switch]$Off
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repoRoot "LabTrack"
if (-not (Test-Path (Join-Path $project "LabTrack.csproj"))) {
    Write-Host "ERROR: LabTrack project not found. Run this from your LabTrack repository folder." -ForegroundColor Red
    exit 1
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host "ERROR: .NET SDK not found." -ForegroundColor Red
    exit 1
}

function Set-Secret([string]$Key, [string]$Value) {
    & dotnet user-secrets set $Key $Value --project $project | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Host "ERROR: couldn't save $Key in user secrets." -ForegroundColor Red
        exit 1
    }
}

if ($Off) {
    Set-Secret "Email:Enabled" "false"
    Write-Host "Email is off. The bell still works. Restart the app if it's running." -ForegroundColor Green
    exit 0
}

Write-Host ""
Write-Host "LabTrack email setup (Gmail)" -ForegroundColor Cyan
Write-Host "  The address and App Password are saved in your user secrets, not in the project."
Write-Host ""

$user = (Read-Host "Gmail address that sends LabTrack's emails (e.g. uc.labtrack@gmail.com)").Trim()
if ($user -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') {
    Write-Host "ERROR: '$user' doesn't look like an email address. Run the script again." -ForegroundColor Red
    exit 1
}

$secure = Read-Host "Its 16-letter App Password (not the normal Gmail password; typing is hidden)" -AsSecureString
$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
try { $pass = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
$pass = $pass -replace '\s', ''   # Google shows it as "abcd efgh ijkl mnop"
if ($pass.Length -ne 16) {
    Write-Host "ERROR: a Gmail App Password has 16 letters (spaces don't matter). You typed $($pass.Length). Run the script again." -ForegroundColor Red
    exit 1
}

Set-Secret "Email:UserName" $user
Set-Secret "Email:Password" $pass
Set-Secret "Email:Enabled" "true"
$pass = $null

Write-Host ""
Write-Host "Saved. Email is on for this computer." -ForegroundColor Green
Write-Host "  1. Run (or restart) the app:  powershell -ExecutionPolicy Bypass -File .\scripts\run.ps1"
Write-Host "  2. Log in as the Admin > Settings > Email > Send test email"
Write-Host "  Turn it off later:  powershell -ExecutionPolicy Bypass -File .\scripts\setup-email.ps1 -Off"
Write-Host ""

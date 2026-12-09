#!/usr/bin/env bash
# LabTrack - turn on email copies of notifications through Gmail (macOS / Linux)
#
# Saves the Gmail address and its App Password in .NET user secrets (in your home folder,
# OUTSIDE the repository, so they never go to GitHub). The password is typed hidden.
# The Gmail account needs 2-Step Verification and an App Password: see docs/SHOULD-FEATURES.md.
#
#   bash scripts/setup-email.sh        turn email on
#   bash scripts/setup-email.sh --off  turn email off
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$REPO_ROOT/LabTrack"
[ -f "$PROJECT/LabTrack.csproj" ] || { echo "ERROR: LabTrack project not found. Run this from your LabTrack repository folder." >&2; exit 1; }
command -v dotnet >/dev/null 2>&1 || { echo "ERROR: .NET SDK not found." >&2; exit 1; }

set_secret() {
  dotnet user-secrets set "$1" "$2" --project "$PROJECT" >/dev/null || { echo "ERROR: couldn't save $1 in user secrets." >&2; exit 1; }
}

if [ "${1:-}" = "--off" ]; then
  set_secret "Email:Enabled" "false"
  echo "Email is off. The bell still works. Restart the app if it's running."
  exit 0
fi

echo
echo "LabTrack email setup (Gmail)"
echo "  The address and App Password are saved in your user secrets, not in the project."
echo
read -r -p "Gmail address that sends LabTrack's emails (e.g. uc.labtrack@gmail.com): " USER_NAME
USER_NAME="$(echo "$USER_NAME" | xargs)"
if ! [[ "$USER_NAME" =~ ^[^@[:space:]]+@[^@[:space:]]+\.[^@[:space:]]+$ ]]; then
  echo "ERROR: '$USER_NAME' doesn't look like an email address. Run the script again." >&2; exit 1
fi
read -r -s -p "Its 16-letter App Password (not the normal Gmail password; typing is hidden): " PASS; echo
PASS="${PASS//[[:space:]]/}"
if [ "${#PASS}" -ne 16 ]; then
  echo "ERROR: a Gmail App Password has 16 letters (spaces don't matter). You typed ${#PASS}. Run the script again." >&2; exit 1
fi

set_secret "Email:UserName" "$USER_NAME"
set_secret "Email:Password" "$PASS"
set_secret "Email:Enabled" "true"
unset PASS

echo
echo "Saved. Email is on for this computer."
echo "  1. Run (or restart) the app:  bash scripts/run.sh"
echo "  2. Log in as the Admin > Settings > Email > Send test email"
echo "  Turn it off later:  bash scripts/setup-email.sh --off"

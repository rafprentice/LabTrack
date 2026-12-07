#!/usr/bin/env bash
# LabTrack - run the app (macOS / Linux)
#
# From the repository folder, in the VS Code terminal:
#   ./scripts/run.sh          (or:  bash scripts/run.sh)
#
# Load demo accounts, labs, equipment and borrow requests (first time only):
#   ./scripts/run.sh --demo
#
# Stop the app with Ctrl + C.

set -euo pipefail

DEMO=0
[[ "${1:-}" == "--demo" ]] && DEMO=1

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$REPO_ROOT/LabTrack"

if [[ ! -f "$PROJECT/LabTrack.csproj" ]]; then
  echo "ERROR: LabTrack project not found. Run setup first." >&2
  exit 1
fi

# Restore the repo's tools (dotnet-ef) - needed once per computer, harmless after that.
(cd "$REPO_ROOT" && dotnet tool restore)

# Read the app's address from the launch profile so everyone in the group uses the same port.
URL="$(grep -o '"applicationUrl": *"http://[^"]*"' "$PROJECT/Properties/launchSettings.json" | head -1 | sed -E 's/.*"(http:[^"]*)"/\1/')"

echo
echo "LabTrack is starting..."
echo "  Open:         $URL/Admin/Dashboard"
echo "  Admin login:  admin@labtrack.local  /  Admin@12345"
[[ $DEMO -eq 1 ]] && echo "  Demo data:    ON (loads once). Demo accounts use the password Demo@12345"
echo "  Stop:         Ctrl + C"
echo

# Run from inside the project folder so the SQLite file (app.db) is created there.
cd "$PROJECT"
if [[ $DEMO -eq 1 ]]; then
  SeedDemoData=true exec dotnet run --launch-profile http
fi
exec dotnet run --launch-profile http

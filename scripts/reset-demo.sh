#!/usr/bin/env bash
# LabTrack - start over with only the demo data (macOS / Linux)
#
# Replaces your local database (LabTrack/app.db) with a fresh one that has the Admin plus the demo data.
# A copy of the old database is kept in LabTrack/backups first. GitHub is not affected.
# Stop the app first (Ctrl + C in its terminal), then from the repository folder:
#   bash scripts/reset-demo.sh
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$REPO_ROOT/LabTrack"
[ -f "$PROJECT/LabTrack.csproj" ] || { echo "ERROR: LabTrack project not found. Run this from your LabTrack repository folder." >&2; exit 1; }

echo
echo "LabTrack: start over with the demo data"
echo "  Everything in your local database (LabTrack/app.db) is replaced: accounts you made,"
echo "  requests, labs and equipment. A backup copy is kept in LabTrack/backups. GitHub is not affected."
echo "  Stop the app first (Ctrl + C in its terminal)."
echo
if [ "${1:-}" != "--yes" ]; then
  read -r -p "Continue? (y/n) " ANSWER
  [[ "$ANSWER" =~ ^([yY]|[yY][eE][sS])$ ]] || { echo "Nothing changed."; exit 0; }
fi

STAMP="$(date +%Y%m%d-%H%M%S)"
FOUND=0
for f in app.db app.db-shm app.db-wal; do
  if [ -f "$PROJECT/$f" ]; then
    mkdir -p "$PROJECT/backups"
    cp "$PROJECT/$f" "$PROJECT/backups/${f/app.db/app-$STAMP.db}"
    FOUND=1
  fi
done
if [ "$FOUND" = 1 ]; then
  rm -f "$PROJECT/app.db" "$PROJECT/app.db-shm" "$PROJECT/app.db-wal"
  echo "   Old database saved as LabTrack/backups/app-$STAMP.db"
else
  echo "   No database yet, nothing to back up."
fi

echo "   Starting LabTrack with the demo data (the first start takes a little longer)..."
exec bash "$REPO_ROOT/scripts/run.sh" --demo

#!/usr/bin/env bash
# Gemeinsame Helfer für die Skripte unter tools/ und deploy/. Laufen in Linux (WSL Ubuntu).
#
# Liegt das Repo unter Windows (/mnt/c/...), baut .NET in einer Linux-Kopie unter
# ~/.cache/kickbase-assistant: Windows' Smart App Control blockt dort selbst gebaute DLLs, und
# Builds direkt auf /mnt/c sind sehr langsam. Liegt das Repo in Linux, wird direkt dort gebaut.

set -euo pipefail

REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CACHE="${KB_CACHE:-$HOME/.cache/kickbase-assistant}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export PATH="$PATH:$HOME/.dotnet/tools"

on_windows_drive() { [[ "$REPO" == /mnt/* ]]; }

step() { printf '\n== %s\n' "$*"; }
fail() { printf 'Fehler: %s\n' "$*" >&2; exit 1; }

# Verzeichnis, in dem das Backend gebaut wird (Kopie oder das Repo selbst).
backend_dir() {
  if on_windows_drive; then
    mkdir -p "$CACHE/backend"
    # Nur Quelltexte übernehmen; bin/obj bleiben in Linux, das spart den Restore.
    rsync -a --delete --exclude bin --exclude obj --exclude publish "$REPO/backend/" "$CACHE/backend/"
    echo "$CACHE/backend"
  else
    echo "$REPO/backend"
  fi
}

# npm/npx für ein Frontend-Projekt (frontend oder mobile). Liegt das Repo unter Windows, laufen
# die Befehle mit dem Windows-Node, weil node_modules dort Windows-Binärdateien enthält.
npm_in() {
  local project="$1"
  shift
  if on_windows_drive; then
    command -v powershell.exe >/dev/null || fail "powershell.exe nicht gefunden"
    local dir
    dir="$(wslpath -w "$REPO/$project")"
    powershell.exe -NoProfile -Command "Set-Location '$dir'; $*; exit \$LASTEXITCODE" 2>&1 | tr -d '\r'
  else
    command -v node >/dev/null || fail "Node.js fehlt in Linux - siehe CLAUDE.md, Abschnitt 'Arbeiten in WSL'"
    (cd "$REPO/$project" && { [ -d node_modules ] || npm ci --no-audit --no-fund; } && eval "$*") 2>&1
  fi
}

ensure_dotnet_ef() {
  dotnet ef --version >/dev/null 2>&1 || dotnet tool install -g dotnet-ef --version '10.*' >/dev/null
}

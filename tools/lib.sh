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

# Postgres-Zugang für die Api-Tests: ein Konto, das Datenbanken und Rollen anlegen darf. Die Tests
# legen sich eine eigene Datenbank an und löschen sie wieder; ohne Postgres werden sie übersprungen.
prepare_test_database() {
  command -v psql >/dev/null || { echo "Postgres fehlt - Datenbank-Tests werden übersprungen"; return 0; }
  sudo service postgresql start >/dev/null 2>&1 || true
  if sudo -u postgres psql -qAtX -v ON_ERROR_STOP=1 >/dev/null 2>&1 <<'SQL'
DO $$ BEGIN
  IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'kbtest') THEN CREATE ROLE kbtest; END IF;
  ALTER ROLE kbtest LOGIN CREATEDB CREATEROLE PASSWORD 'kbtest';
END $$;
SQL
  then
    export KB_TEST_DATABASE="Host=localhost;Port=5432;Username=kbtest;Password=kbtest"
  else
    echo "Testkonto in Postgres ließ sich nicht anlegen - Datenbank-Tests werden übersprungen"
  fi
}

ensure_dotnet_ef() {
  dotnet ef --version >/dev/null 2>&1 || dotnet tool install -g dotnet-ef --version '10.*' >/dev/null
}

# Zugang zum Server aus deploy/deploy.local.env, für die Skripte unter deploy/. Danach gibt es
# ssh_server <Befehl>, $scp_cmd und local_path <Datei>.
load_server_config() {
  local config="$REPO/deploy/deploy.local.env"
  [ -f "$config" ] || fail "deploy/deploy.local.env fehlt - Vorlage: deploy/deploy.local.env.example"
  # shellcheck source=/dev/null
  source "$config"
  : "${DEPLOY_SSH_HOST:?in deploy.local.env setzen}" "${DEPLOY_PUBLIC_URL:?in deploy.local.env setzen}" "${DEPLOY_WEB_DIR:?in deploy.local.env setzen}"

  # Liegt das Repo unter Windows und hat WSL keinen eigenen SSH-Schlüssel, nehmen wir Windows'
  # OpenSSH mit dessen ~/.ssh (lokale Dateien dann als Windows-Pfad).
  if on_windows_drive && [ ! -f "$HOME/.ssh/config" ] && command -v ssh.exe >/dev/null; then
    ssh_cmd=ssh.exe scp_cmd=scp.exe
    local_path() { wslpath -w "$1"; }
  else
    ssh_cmd=ssh scp_cmd=scp
    local_path() { echo "$1"; }
  fi
  ssh_server() { "$ssh_cmd" -o BatchMode=yes "$DEPLOY_SSH_HOST" "$@"; }
}

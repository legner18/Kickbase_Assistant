#!/usr/bin/env bash
# Läuft auf dem Server als root (von deploy/deploy.sh per ssh aufgerufen, nicht von Hand).
#
#   server.sh last-migration              letzte angewendete Migration ausgeben
#   server.sh apply <web-dir> <base-path> Dateien aus /root/kb-deploy einspielen
#
# apply: Sicherung (Programm, Web-App, Konfiguration, Datenbank) nach
# /opt/kickbaseassistant-backup-<Zeit>, Dienste stoppen, migrate.sql einspielen (falls vorhanden),
# Api und Worker ersetzen, fehlende Konfiguration ergänzen, Dienste starten, Web-App ersetzen.

set -euo pipefail

IN=/root/kb-deploy
APP=/opt/kickbaseassistant
ETC=/etc/kickbaseassistant
API_ENV="$ETC/kickbaseassistant-api.env"
WORKER_ENV="$ETC/kickbaseassistant-worker.env"

connection() {
  local cs
  cs=$(grep -h '^ConnectionStrings__Default=' "$API_ENV" | cut -d= -f2- | sed 's/^"//; s/"$//')
  field() { echo "$cs" | tr ';' '\n' | grep -i "^$1=" | head -1 | cut -d= -f2- || true; }
  export PGPASSWORD PGHOST PGPORT PGUSER PGDATABASE
  PGPASSWORD="$(field Password)"
  PGHOST="$(field Host)"
  PGPORT="$(field Port)"
  PGPORT="${PGPORT:-5432}"
  PGUSER="$(field Username)"
  PGDATABASE="$(field Database)"
}

case "${1:-}" in
  last-migration)
    connection
    psql -qAtX -c 'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1 DESC LIMIT 1;'
    ;;

  apply)
    web="${2:?Web-Verzeichnis fehlt}"
    base="${3:?Basis-Pfad fehlt}"
    [ -d "$web" ] || { echo "Web-Verzeichnis fehlt" >&2; exit 1; }
    backup="/opt/kickbaseassistant-backup-$(date +%Y%m%d-%H%M%S)"

    echo "== Sicherung nach $backup"
    mkdir -p "$backup" && chmod 700 "$backup"
    cp -a "$APP/api" "$APP/worker" "$API_ENV" "$WORKER_ENV" "$backup/"
    tar -C "$web" -czf "$backup/frontend.tgz" .
    connection
    sudo -u postgres pg_dump -Fc "$PGDATABASE" > "$backup/database.dump"
    chmod 600 "$backup"/*.env "$backup/database.dump"
    du -sh "$backup" | cut -f1

    echo "== Dienste stoppen"
    systemctl stop kickbaseassistant-worker kickbaseassistant-api

    if [ -s "$IN/migrate.sql" ]; then
      echo "== Migrationen"
      sed -i '1s/^\xEF\xBB\xBF//' "$IN/migrate.sql"
      connection
      psql -qX -v ON_ERROR_STOP=1 -f "$IN/migrate.sql"
      psql -qAtX -c 'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1 DESC LIMIT 1;'
    fi

    echo "== Api und Worker"
    rm -rf "$IN/backend" && mkdir -p "$IN/backend"
    tar -xzf "$IN/backend.tgz" -C "$IN/backend"
    rsync -a "$IN/backend/api/" "$APP/api/"
    rsync -a "$IN/backend/worker/" "$APP/worker/"
    chown -R kickbaseassistant:kickbaseassistant "$APP/api" "$APP/worker"

    echo "== Konfiguration"
    # Schlüssel für die Kickbase-Passwörter: einmal erzeugen, in beiden Dateien gleich, nie ausgeben.
    key=$(grep -h '^Accounts__EncryptionKey=' "$API_ENV" "$WORKER_ENV" | head -1 | cut -d= -f2- || true)
    [ -n "$key" ] || key=$(openssl rand -base64 32)
    for f in "$API_ENV" "$WORKER_ENV"; do
      grep -q '^Accounts__EncryptionKey=' "$f" || { printf 'Accounts__EncryptionKey=%s\n' "$key" >> "$f"; echo "  Schlüssel in $(basename "$f") eingetragen"; }
    done
    unset key
    grep -q '^Auth__CookiePath=' "$API_ENV" || { printf 'Auth__CookiePath=%s\n' "$base" >> "$API_ENV"; echo "  Cookie-Pfad gesetzt"; }

    echo "== Dienste starten"
    systemctl start kickbaseassistant-api kickbaseassistant-worker
    sleep 10
    systemctl is-active kickbaseassistant-api kickbaseassistant-worker

    echo "== Web-App"
    rm -rf "$IN/frontend" && mkdir -p "$IN/frontend"
    tar -xzf "$IN/frontend.tgz" -C "$IN/frontend"
    rsync -a --chown="$(stat -c '%U:%G' "$web")" "$IN/frontend/" "$web/"

    echo "== Log seit dem Start"
    journalctl -u kickbaseassistant-api -u kickbaseassistant-worker --since "-1min" --no-pager -o cat |
      grep -E 'fail:|crit:|Exception' | sort | uniq -c | head -10 || true

    rm -rf "$IN"
    echo "Sicherung: $backup"
    ;;

  *)
    sed -n '2,9p' "$0"
    exit 1
    ;;
esac

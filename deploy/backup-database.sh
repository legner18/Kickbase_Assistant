#!/usr/bin/env bash
# Tägliche Sicherung der Datenbank. Läuft auf dem Server als root über den Timer
# kickbaseassistant-backup.timer, den deploy/server.sh einrichtet.
#
#   backup-database.sh            sichern, prüfen, alte Sicherungen entfernen
#   backup-database.sh latest     Pfad der neuesten Sicherung ausgeben
#
# Zurückspielen: Dienste stoppen, dann
#   sudo -u postgres pg_restore --clean --if-exists -d <Datenbank> < <Sicherung>

set -euo pipefail

DIR="${KB_BACKUP_DIR:-/var/backups/kickbaseassistant}"
ENV_FILE="${KB_API_ENV:-/etc/kickbaseassistant/kickbaseassistant-api.env}"
KEEP=14

# Nur eigene Dateien, erkennbar am Namen; neueste zuerst. Vor der ersten Sicherung fehlt der Ordner.
backups() { { find "$DIR" -maxdepth 1 -type f -name 'database-*.dump' 2>/dev/null || true; } | sort -r; }

if [ "${1:-}" = latest ]; then
  backups | head -1
  exit 0
fi

database=$(grep -h '^ConnectionStrings__Default=' "$ENV_FILE" | cut -d= -f2- | sed 's/^"//; s/"$//' | tr ';' '\n' |
  grep -i '^Database=' | head -1 | cut -d= -f2-)
[ -n "$database" ] || { echo "Name der Datenbank fehlt in der Konfiguration" >&2; exit 1; }

umask 077
mkdir -p "$DIR"
chmod 700 "$DIR"
target="$DIR/database-$(date -u +%Y%m%d-%H%M%S).dump"
trap 'rm -f "$target.part"' EXIT

# Erst unter einem anderen Namen: Bricht etwas ab, sieht der Rest nicht wie eine fertige Sicherung aus
# und es fällt keine alte dafür weg.
sudo -u postgres pg_dump -Fc "$database" > "$target.part"
tables=$(pg_restore --list "$target.part" | grep -c ' TABLE DATA ' || true)
[ "$tables" -gt 0 ] || { echo "Die Sicherung enthält keine Tabellen" >&2; exit 1; }
mv "$target.part" "$target"

backups | tail -n +$((KEEP + 1)) | while IFS= read -r old; do rm -f -- "$old"; done
echo "$(basename "$target"): $tables Tabellen, $(du -h "$target" | cut -f1), $(backups | wc -l) Sicherungen vorhanden"

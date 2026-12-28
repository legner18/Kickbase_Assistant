#!/usr/bin/env bash
# Holt die neueste tägliche Datenbank-Sicherung vom Server auf diesen Rechner, damit es eine Kopie
# gibt, wenn der Server ausfällt. Enthält alle Daten der Benutzer - nur an einem geschützten Ort ablegen.
#
#   deploy/fetch-backup.sh /mnt/c/Users/<name>/Documents/Kickbase-Sicherungen
#
# Der Ordner muss außerhalb des Repos liegen, denn das ist öffentlich. Die Kickbase-Passwörter sind in
# der Sicherung verschlüsselt; der Schlüssel dazu liegt nur auf dem Server und ist nicht dabei.

source "$(dirname "$0")/../tools/lib.sh"
load_server_config

folder="${1:?Zielordner fehlt, z. B. /mnt/c/Users/<name>/Documents/Kickbase-Sicherungen}"
mkdir -p "$folder"
folder="$(cd "$folder" && pwd)"
case "$folder/" in "$REPO"/*) fail "Der Ordner liegt im Repo - das ist öffentlich" ;; esac

latest=$(ssh_server 'bash -s' < "$REPO/deploy/backup-database.sh" latest)
[ -n "$latest" ] || fail "Auf dem Server gibt es noch keine tägliche Sicherung"
name="$(basename "$latest")"
if [ -s "$folder/$name" ]; then
  echo "$name ist schon da"
  exit 0
fi

"$scp_cmd" -q -o BatchMode=yes "$DEPLOY_SSH_HOST:$latest" "$(local_path "$folder")/$name.part"
mv "$folder/$name.part" "$folder/$name"
echo "$folder/$name ($(du -h "$folder/$name" | cut -f1))"

#!/usr/bin/env bash
# Lokale Testumgebung: Postgres-Datenbank kb_dev mit Beispieldaten, nachgebautes Kickbase und die
# Api auf http://localhost:5181. Anmelden mit owner@test.local / richtig (Admin) oder
# neu@test.local / richtig (wartet auf Freigabe). Strg+C beendet alles.
#
#   tools/dev/run-local.sh           Datenbank behalten, nur beim ersten Mal Beispieldaten
#   tools/dev/run-local.sh --reset   Datenbank neu anlegen
#
# Dazu die Web-App (cd frontend && npm start, Port 4200) oder die Android-App im Browser
# (cd mobile && npm start -- --port 4300, Serveradresse http://localhost:5181) starten.

source "$(dirname "$0")/../lib.sh"

DB=kb_dev
DB_USER=kbdev
DB_PASSWORD=kbdev
CS="Host=localhost;Port=5432;Database=$DB;Username=$DB_USER;Password=$DB_PASSWORD"
READONLY_USER=kbdev_readonly

step "Postgres"
command -v psql >/dev/null || fail "Postgres fehlt: sudo apt install postgresql"
sudo service postgresql start >/dev/null
as_postgres() { sudo -u postgres psql -qAtX "$@"; }
if [ "${1:-}" = "--reset" ]; then
  as_postgres -c "DROP DATABASE IF EXISTS $DB WITH (FORCE);"
fi
[ "$(as_postgres -c "SELECT 1 FROM pg_roles WHERE rolname = '$DB_USER'")" = 1 ] ||
  as_postgres -c "CREATE ROLE $DB_USER LOGIN PASSWORD '$DB_PASSWORD';"
[ "$(as_postgres -c "SELECT 1 FROM pg_database WHERE datname = '$DB'")" = 1 ] ||
  as_postgres -c "CREATE DATABASE $DB OWNER $DB_USER;"

step "Backend bauen und Datenbank migrieren"
dir="$(backend_dir)"
cd "$dir"
ensure_dotnet_ef
if ! out="$(dotnet build src/KickbaseAssistant.Api -v q -nologo 2>&1)"; then
  echo "$out" | grep -E ' error ' | sort -u
  fail "Build fehlgeschlagen"
fi
export ConnectionStrings__Default="$CS"
dotnet ef database update --no-build --project src/KickbaseAssistant.Infrastructure \
  --startup-project src/KickbaseAssistant.Api 2>&1 | tail -1

export PGPASSWORD="$DB_PASSWORD"
psql_dev() { psql -h localhost -U "$DB_USER" -d "$DB" -qAtX -v ON_ERROR_STOP=1 "$@"; }
if [ "$(psql_dev -c 'SELECT count(*) FROM "Leagues"')" = 0 ]; then
  step "Beispieldaten"
  psql_dev -f "$REPO/tools/dev/sample-data.sql"
  echo "eingespielt"
fi

step "Nur-Lese-Rolle für die Datenbank-Seite im Admin-Bereich"
{
  echo "SELECT set_config('kb.readonly_role', '$READONLY_USER', false);"
  cat "$REPO/backend/src/KickbaseAssistant.Infrastructure/Database/readonly-role.sql"
  echo "ALTER ROLE $READONLY_USER PASSWORD '$DB_PASSWORD';"
} | as_postgres -d "$DB" -v ON_ERROR_STOP=1 >/dev/null
export ConnectionStrings__ReadOnly="Host=localhost;Port=5432;Database=$DB;Username=$READONLY_USER;Password=$DB_PASSWORD"

step "Fake-Kickbase und Api"
python3 "$REPO/tools/dev/fake_kickbase.py" &
fake=$!
trap 'kill $fake 2>/dev/null' EXIT

export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://0.0.0.0:5181"
export Kickbase__BaseUrl="http://127.0.0.1:5199"
export Cors__AllowedOrigins__0="http://localhost:4200" Cors__AllowedOrigins__1="http://localhost:4300"
export LiveHub__PublishKey="local-dev"
echo "Api: http://localhost:5181 · Login: owner@test.local / richtig"
dotnet run --no-build --project src/KickbaseAssistant.Api --no-launch-profile

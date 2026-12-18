#!/usr/bin/env bash
# Backend bauen, testen oder eine Migration anlegen.
#
#   tools/backend.sh build
#   tools/backend.sh test
#   tools/backend.sh migration <Name>
#
# Ausgabe ist auf Fehler und Ergebnis gekürzt; mit VERBOSE=1 kommt alles.

source "$(dirname "$0")/lib.sh"

filter() {
  if [ "${VERBOSE:-}" = 1 ]; then cat; else grep -E "$1" | sort -u | head -60; fi
}

dir="$(backend_dir)"
cd "$dir"

case "${1:-}" in
  build)
    dotnet build KickbaseAssistant.slnx 2>&1 | filter ' error |warning CS|Build succeeded|Build FAILED'
    ;;
  test)
    prepare_test_database
    dotnet test KickbaseAssistant.slnx 2>&1 | filter ' error |Passed!|Failed!|Skipped!|\[FAIL\]|Assert'
    ;;
  migration)
    name="${2:?Name der Migration fehlt}"
    ensure_dotnet_ef
    dotnet ef migrations add "$name" --project src/KickbaseAssistant.Infrastructure \
      --startup-project src/KickbaseAssistant.Api 2>&1 | tail -3
    if on_windows_drive; then
      m=src/KickbaseAssistant.Infrastructure/Migrations
      for f in "$m"/*"_$name.cs" "$m"/*"_$name.Designer.cs" "$m"/AppDbContextModelSnapshot.cs; do
        cp "$f" "$REPO/backend/$m/"
        echo "übernommen: $(basename "$f")"
      done
    fi
    echo "Wichtig: die erzeugte Migration lesen - EF löscht Spalten, bevor Daten umgezogen sind."
    ;;
  *)
    sed -n '2,8p' "$0"
    exit 1
    ;;
esac

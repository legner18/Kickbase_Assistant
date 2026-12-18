#!/usr/bin/env bash
# Rollt den aktuellen Stand auf den Server aus: Tests, Build, Migrationen, Api, Worker, Web-App.
#
#   deploy/deploy.sh               alles
#   deploy/deploy.sh --skip-tests  ohne Backend-Tests
#   deploy/deploy.sh --build-only  nur bauen, nichts hochladen
#
# Braucht deploy/deploy.local.env (nicht im Repo, Vorlage: deploy.local.env.example) und einen
# SSH-Zugang als root. Der versteckte Pfad taucht in der Ausgabe nur als <pfad> auf.

source "$(dirname "$0")/../tools/lib.sh"

config="$REPO/deploy/deploy.local.env"
[ -f "$config" ] || fail "deploy/deploy.local.env fehlt - Vorlage: deploy/deploy.local.env.example"
# shellcheck source=/dev/null
source "$config"
: "${DEPLOY_SSH_HOST:?in deploy.local.env setzen}" "${DEPLOY_PUBLIC_URL:?in deploy.local.env setzen}" "${DEPLOY_WEB_DIR:?in deploy.local.env setzen}"

base_path="/$(echo "$DEPLOY_PUBLIC_URL" | sed -E 's#^https?://[^/]+/?##; s#/$##')/"
secret="${base_path//\//}"
out="$CACHE/deploy"
skip_tests=false
build_only=false
for arg in "$@"; do
  case "$arg" in
    --skip-tests) skip_tests=true ;;
    --build-only) build_only=true ;;
    *) fail "unbekannte Option $arg" ;;
  esac
done

# Liegt das Repo noch unter Windows und hat WSL keinen eigenen SSH-Schlüssel, nehmen wir Windows'
# OpenSSH mit dessen ~/.ssh (lokale Dateien dann als Windows-Pfad).
if on_windows_drive && [ ! -f "$HOME/.ssh/config" ] && command -v ssh.exe >/dev/null; then
  ssh_cmd=ssh.exe scp_cmd=scp.exe
  local_path() { wslpath -w "$1"; }
else
  ssh_cmd=ssh scp_cmd=scp
  local_path() { echo "$1"; }
fi
ssh_server() { "$ssh_cmd" -o BatchMode=yes "$DEPLOY_SSH_HOST" "$@"; }
upload() {
  local files=()
  for f in "$@"; do files+=("$(local_path "$f")"); done
  "$scp_cmd" -q -o BatchMode=yes "${files[@]}" "$DEPLOY_SSH_HOST:/root/kb-deploy/"
}

main() {
  step "Stand"
  git -c safe.directory="$REPO" -C "$REPO" log --oneline -1
  git -c safe.directory="$REPO" -C "$REPO" status --porcelain | grep -q . && echo "(mit nicht committeten Änderungen)" || true

  local dir
  dir="$(backend_dir)"
  if ! $skip_tests; then
    step "Backend-Tests"
    prepare_test_database
    local result
    result="$(cd "$dir" && dotnet test KickbaseAssistant.slnx 2>&1 || true)"
    echo "$result" | grep -E 'Passed!|Failed!| error ' | sort -u
    echo "$result" | grep -qE 'Failed!| error ' && fail "Tests fehlgeschlagen - nichts ausgerollt"
  fi

  step "Api und Worker bauen"
  rm -rf "$out" && mkdir -p "$out/publish"
  local app published
  for app in Api Worker; do
    if ! published="$(cd "$dir" && dotnet publish "src/KickbaseAssistant.$app" -c Release \
      -o "$out/publish/${app,,}" -v q -nologo 2>&1)"; then
      echo "$published" | grep -E ' error ' | sort -u
      fail "Publish von $app fehlgeschlagen - nichts ausgerollt"
    fi
  done
  tar -C "$out/publish" -czf "$out/backend.tgz" api worker

  step "Migrationen"
  local latest from
  latest=$(find "$dir/src/KickbaseAssistant.Infrastructure/Migrations" -name '2*_*.cs' ! -name '*.Designer.cs' -printf '%f\n' |
    sed 's/\.cs$//' | sort | tail -1)
  if $build_only; then
    from="$latest"
  else
    from=$(ssh_server 'bash -s' < "$REPO/deploy/server.sh" last-migration)
  fi
  echo "Server: $from · lokal: $latest"
  if [ "$from" = "$latest" ]; then
    : > "$out/migrate.sql"
    echo "keine neuen Migrationen"
  else
    ensure_dotnet_ef
    (cd "$dir" && dotnet ef migrations script "$from" --idempotent --no-build --configuration Release \
      --project src/KickbaseAssistant.Infrastructure --startup-project src/KickbaseAssistant.Api \
      -o "$out/migrate.sql" >/dev/null)
    grep -o "MigrationId\" = '[^']*" "$out/migrate.sql" | sort -u | sed "s/.*'/  neu: /"
  fi

  step "Web-App bauen"
  npm_in frontend "npx ng build --base-href '$base_path'" | grep -E 'ERROR|complete' || true
  local dist="$REPO/frontend/dist/frontend/browser"
  grep -q "<base href=\"$base_path\">" "$dist/index.html" || fail "Web-App hat den falschen Basis-Pfad"
  tar -C "$dist" -czf "$out/frontend.tgz" .

  if $build_only; then
    ls -la "$out"
    return
  fi

  step "Hochladen"
  ssh_server 'rm -rf /root/kb-deploy && mkdir -m 700 /root/kb-deploy'
  upload "$out/backend.tgz" "$out/frontend.tgz" "$out/migrate.sql" "$REPO/deploy/server.sh" "$REPO/backend/src/KickbaseAssistant.Infrastructure/Database/readonly-role.sql"

  step "Auf dem Server einspielen"
  ssh_server "bash /root/kb-deploy/server.sh apply '$DEPLOY_WEB_DIR' '$base_path'"

  step "Prüfen"
  for path in "" "api/health"; do
    printf '%-12s %s\n' "/${path}" "$(curl -s -o /dev/null -w '%{http_code}' "$DEPLOY_PUBLIC_URL/$path")"
  done
}

# Den versteckten Pfad in jeder Ausgabe unkenntlich machen.
main 2>&1 | sed -u "s#$secret#<pfad>#g"

#!/usr/bin/env bash
# Baut die Android-App und legt die APK unter mobile/android/app/build/outputs/apk/<typ> ab.
#
#   tools/android/build-apk.sh                           Debug-APK
#   tools/android/build-apk.sh --release                 signierte Release-APK
#   tools/android/build-apk.sh [--release] --copy-to DIR zusätzlich als DIR/KickbaseAssistant.apk
#
# Braucht JDK 21 und das Android-SDK (ANDROID_HOME, sonst ~/android-sdk bzw. /root/android-sdk)
# sowie mobile/android/app/google-services.json (nicht im Repo, kommt aus der Firebase-Konsole).
#
# Release braucht den Signaturschlüssel außerhalb des Repos: eine keystore.properties
# (storeFile, storePassword, keyAlias, keyPassword) unter KB_KEYSTORE_PROPERTIES, sonst
# ~/.config/kickbase-assistant/keystore.properties. Den Schlüssel nie neu erzeugen: Android nimmt
# Updates nur mit demselben Schlüssel an.

source "$(dirname "$0")/../lib.sh"

copy_to=""
variant=debug
while [ $# -gt 0 ]; do
  case "$1" in
    --release) variant=release ;;
    --copy-to) copy_to="${2:?Zielordner fehlt}"; shift ;;
    *) fail "Unbekannte Option: $1" ;;
  esac
  shift
done

gradle_args=()
if [ "$variant" = release ]; then
  export KB_KEYSTORE_PROPERTIES="${KB_KEYSTORE_PROPERTIES:-$HOME/.config/kickbase-assistant/keystore.properties}"
  [ -f "$KB_KEYSTORE_PROPERTIES" ] || fail "Signaturschlüssel fehlt: $KB_KEYSTORE_PROPERTIES"
  # Versionsnummer steigt mit jedem Commit, damit Android das Update annimmt.
  commits=$(git -c safe.directory="$REPO" -C "$REPO" rev-list --count HEAD)
  gradle_args+=("-PkbVersionCode=$commits" "-PkbVersionName=1.$commits")
  echo "Version 1.$commits (Code $commits)"
fi

sdk="${ANDROID_HOME:-}"
for candidate in "$HOME/android-sdk" /root/android-sdk; do
  [ -n "$sdk" ] || { [ -d "$candidate" ] && sdk="$candidate"; }
done
[ -n "$sdk" ] || fail "Android-SDK nicht gefunden - ANDROID_HOME setzen"
[ -f "$REPO/mobile/android/app/google-services.json" ] ||
  fail "mobile/android/app/google-services.json fehlt (Firebase-Konsole, nicht im Repo)"

step "Web-Teil der App bauen"
npm_in mobile "npm run build; npx cap sync android" | grep -E 'ERROR|complete|Sync finished' || true

step "APK bauen"
if on_windows_drive; then
  # Gradle in einer Linux-Kopie, weil es auf /mnt/c sehr langsam ist.
  work="$CACHE/mobile"
  mkdir -p "$work/node_modules"
  rsync -a --delete --exclude node_modules --exclude 'android/.gradle' --exclude 'android/build' \
    --exclude 'android/app/build' --exclude 'android/local.properties' --exclude '.angular' \
    "$REPO/mobile/" "$work/"
  # Gradle braucht den nativen Teil der Capacitor-Plugins aus node_modules.
  for plugin in @capacitor capacitor-secure-storage-plugin; do
    rsync -a --delete "$REPO/mobile/node_modules/$plugin/" "$work/node_modules/$plugin/"
  done
else
  work="$REPO/mobile"
fi

echo "sdk.dir=$sdk" > "$work/android/local.properties"
sed -i 's/\r$//' "$work/android/gradlew"
chmod +x "$work/android/gradlew"
task=assemble${variant^}
(cd "$work/android" && ./gradlew --no-daemon -q "$task" "${gradle_args[@]}")

apk=mobile/android/app/build/outputs/apk/$variant/app-$variant.apk
if on_windows_drive; then
  mkdir -p "$(dirname "$REPO/$apk")"
  cp "$work/android/app/build/outputs/apk/$variant/app-$variant.apk" "$REPO/$apk"
fi
ls -la "$REPO/$apk"

if [ "$variant" = release ]; then
  apksigner=$(ls -d "$sdk"/build-tools/*/apksigner 2>/dev/null | sort -V | tail -1)
  if [ -n "$apksigner" ]; then
    "$apksigner" verify "$REPO/$apk" && echo "Signatur geprüft" || fail "Signatur ungültig"
  fi
fi

if [ -n "$copy_to" ]; then
  cp "$REPO/$apk" "$copy_to/KickbaseAssistant.apk"
  echo "kopiert nach $copy_to/KickbaseAssistant.apk"
fi

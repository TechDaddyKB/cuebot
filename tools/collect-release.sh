#!/usr/bin/env bash
# Copies exactly the files of a release out of the workflow's artifacts, each from the one artifact it belongs to. Artifacts
# are downloaded into a folder each, so none can put a file in another's place; a file that is missing, there twice or not
# expected stops the release.
#   tools/collect-release.sh <artifacts> <release> <version> [with-android]
set -euo pipefail
from="$1"; to="$2"; version="$3"; android="${4:-}"
[ ! -e "$to" ] || { echo "$to exists already." >&2; exit 1; }
mkdir -p "$to"

take() {   # take <artifact> <file>...
  local artifact="$1"; shift
  [ -d "$from/$artifact" ] || { echo "There is no artifact $artifact." >&2; exit 1; }
  [ ! -L "$from/$artifact" ] || { echo "$artifact is a link." >&2; exit 1; }
  for file in "$@"; do
    [ -f "$from/$artifact/$file" ] && [ ! -L "$from/$artifact/$file" ] || { echo "$artifact does not hold the file $file." >&2; exit 1; }
    [ ! -e "$to/$file" ] || { echo "$file is there twice." >&2; exit 1; }
    cp "$from/$artifact/$file" "$to/$file"
  done
  # Nothing else either: an artifact that grew a file is not the one this script knows.
  local found expected
  found="$(cd "$from/$artifact" && find . -mindepth 1 | sed 's|^\./||' | LC_ALL=C sort)"
  expected="$(printf '%s\n' "$@" | LC_ALL=C sort)"
  [ "$found" = "$expected" ] || { printf '%s holds more than expected:\n%s\n' "$artifact" "$found" >&2; exit 1; }
}

take Cuebot-win-x64 Cuebot-win-x64.zip
take Cuebot-x86_64.AppImage Cuebot-x86_64.AppImage
take Cuebot-x86_64.flatpak Cuebot-x86_64.flatpak
take linux-tarballs "Cuebot-$version-linux-x64.tar.gz" "Cuebot-$version-linux-arm64.tar.gz"
take Cuebot-macos Cuebot-macos-arm64.dmg Cuebot-macos-x64.dmg
take Cuebot-StreamDeck-plugin io.github.cuebot.streamdeck.streamDeckPlugin
take Cuebot-StreamController-plugin Cuebot-StreamController-plugin.zip
if [ "$android" = with-android ]; then
  # This artifact also keeps the app bundle for Google Play; only the APK is published.
  apk=("$from"/android/Cuebot-Companion-*.apk)
  [ "${#apk[@]}" = 1 ] && [ -f "${apk[0]}" ] && [ ! -L "${apk[0]}" ] || { echo "There is not exactly one Cuebot Companion APK." >&2; exit 1; }
  cp "${apk[0]}" "$to/"
fi

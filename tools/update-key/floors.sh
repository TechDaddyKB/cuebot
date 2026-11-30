#!/usr/bin/env bash
# Prints the published channel indexes' serial and date for CUEBOT_UPDATE_FLOORS (src/Cuebot.Update.Release/IndexFloors.cs):
#   echo "CUEBOT_UPDATE_FLOORS=$(tools/update-key/floors.sh)" >> "$GITHUB_ENV"
# Empty before the first signed release. Run in a checkout; reads the update-index branch only.
set -euo pipefail
status=0
git ls-remote --exit-code origin refs/heads/update-index > /dev/null || status=$?
if [ "$status" = 2 ]; then exit 0; fi
[ "$status" = 0 ] || { echo "Could not ask for the update-index branch." >&2; exit 1; }
git fetch --quiet --depth=1 origin update-index
out=""
for channel in stable prerelease; do
  if index="$(git show "FETCH_HEAD:updates/$channel.json" 2> /dev/null)"; then
    serial="$(jq -er '.serial | numbers' <<< "$index")"
    issued="$(jq -er '.issued' <<< "$index")"
    [[ "$issued" =~ ^[0-9TZ:-]+$ ]] || { echo "The $channel index has no date." >&2; exit 1; }
    out="${out:+$out;}$channel=$serial@$issued"
  fi
done
printf '%s' "$out"

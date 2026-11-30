#!/usr/bin/env bash
# Checks the update-index branch before it is published with the site, and unpacks it: only the files that belong there, plain
# files, and indexes and lists with a valid signature.
#   check-branch.sh <git ref> <site folder> <update-key.dll>
set -euo pipefail
ref="$1"; site="$2"; tool="$3"
v='v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?'
allowed="^updates/(stable\\.json|stable\\.json\\.sig|prerelease\\.json|prerelease\\.json\\.sig|flatpak\\.json|$v/cuebot-release\\.json|$v/cuebot-release\\.json\\.sig)\$"
count=0
while IFS= read -r -d '' line; do
  mode="${line%% *}"; path="${line#*$'\t'}"
  [ "$mode" = 100644 ] || { echo "$path is not a plain file (mode $mode)." >&2; exit 1; }
  [[ "$path" =~ $allowed ]] || { echo "$path does not belong on the branch." >&2; exit 1; }
  count=$((count + 1))
done < <(git ls-tree -r -z "$ref")
[ "$count" -gt 0 ] || { echo "The branch is empty." >&2; exit 1; }
git archive "$ref" updates | tar -x -C "$site"
for channel in stable prerelease; do
  if [ -f "$site/updates/$channel.json" ]; then dotnet "$tool" verify-index --index "$site/updates/$channel.json" --channel "$channel" ${PREVIOUS_KEY:+--previous-key "$PREVIOUS_KEY"}; fi
  if [ ! -f "$site/updates/$channel.json" ] && [ -f "$site/updates/$channel.json.sig" ]; then echo "$channel.json is missing." >&2; exit 1; fi
done
for folder in "$site"/updates/v*/; do
  if [ -d "$folder" ]; then
    version="$(basename "$folder")"
    dotnet "$tool" verify-release --dir "$folder" --version "${version#v}" ${PREVIOUS_KEY:+--previous-key "$PREVIOUS_KEY"}
  fi
done
if [ -f "$site/updates/flatpak.json" ]; then
  jq -e '(.version | test("^[0-9]+\\.[0-9]+\\.[0-9]+$")) and (.asset | test("^cuebot-flatpak-repo-[0-9]+-[0-9]+\\.tar$")) and (.sha256 | test("^[0-9a-f]{64}$"))' "$site/updates/flatpak.json" > /dev/null \
    || { echo "flatpak.json is not right." >&2; exit 1; }
fi

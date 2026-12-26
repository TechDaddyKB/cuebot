#!/usr/bin/env bash
# Tells the IndexNow search engines (Bing and others; not Google) which pages of the docs site changed since the commit
# in BEFORE. With "print" it only lists them. The key is public: website/docs/<key>.txt proves that the site is ours.
set -euo pipefail
cd "$(dirname "$0")/../.."
site=https://techdaddykb.github.io/cuebot
key=da273078106bf68b230594cd7658bb93

git fetch --quiet --depth=1 origin "$BEFORE" || { echo "The commit before this one cannot be read: nothing to tell."; exit 0; }
urls=$(git diff --name-only --no-renames "$BEFORE" HEAD -- 'website/docs/*.md' \
  | sed -E 's|^website/docs/||; s|(^\|/)index\.md$|\1|; s|\.md$|/|' | sed "s|^|$site/|")
[ -n "$urls" ] || { echo "No page changed."; exit 0; }
echo "$urls"
[ "${1:-}" != print ] || exit 0
jq -nR --arg key "$key" --arg at "$site/$key.txt" \
    '{host: "techdaddykb.github.io", key: $key, keyLocation: $at, urlList: [inputs]}' <<< "$urls" \
  | curl --fail-with-body --silent --show-error --max-time 30 -H 'Content-Type: application/json; charset=utf-8' \
      --data-binary @- -w 'IndexNow answered %{http_code}\n' https://api.indexnow.org/indexnow

#!/usr/bin/env bash
# Tests repo.sh with made-up versions, a throwaway key and a Flatpak of its own in a temporary folder: install, update,
# going back after a withdrawal, and that nothing unsigned or changed gets through. Needs flatpak, ostree and gpg.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
tmp="$(mktemp -d)"
trap 'gpgconf --kill all > /dev/null 2>&1 || true; rm -rf "$tmp"' EXIT
export HOME="$tmp/home" XDG_DATA_HOME="$tmp/home/.local/share" FLATPAK_USER_DIR="$tmp/user" GNUPGHOME="$tmp/gpg"
mkdir -p "$HOME" "$tmp/www"; mkdir -m 700 "$GNUPGHOME"
app=io.github.cuebot.Cuebot

gpg --batch --quiet --passphrase '' --quick-generate-key 'Throwaway <throwaway@example.invalid>' ed25519 sign never 2> /dev/null
CUEBOT_FLATPAK_KEY="$(gpg --list-keys --with-colons | awk -F: '/^fpr/ { print $10; exit }')"
gpg --export "$CUEBOT_FLATPAK_KEY" > "$tmp/public.gpg"
export CUEBOT_FLATPAK_KEY CUEBOT_FLATPAK_PUBLIC_KEY="$tmp/public.gpg" CUEBOT_FLATPAK_URL="file://$tmp/www"
repo="$tmp/www/repo"

bundle() {   # an unsigned bundle without a history, as the build makes it
  mkdir -p "$tmp/build-$1/files/lib" "$tmp/build-$1/export"
  echo "$1" > "$tmp/build-$1/files/lib/version"
  printf '[Application]\nname=%s\nruntime=org.freedesktop.Platform/x86_64/25.08\nsdk=org.freedesktop.Sdk/x86_64/25.08\ncommand=x\n' "$app" > "$tmp/build-$1/metadata"
  flatpak build-export --arch=x86_64 "$tmp/export-$1" "$tmp/build-$1" > /dev/null
  flatpak build-bundle --arch=x86_64 "$tmp/export-$1" "$tmp/$1.flatpak" "$app"
}
publish() { "$here/repo.sh" add "$repo" "$tmp/$1.flatpak" > /dev/null; "$here/repo.sh" finish "$repo" | tail -n1; "$here/repo.sh" verify "$repo" > /dev/null; }
update() { flatpak --user update -y --noninteractive --no-deps "$app" > /dev/null; }
installed() { cat "$tmp/user/app/$app/current/active/files/lib/version"; }
is() { [ "$(installed)" = "$1" ] || { echo "FAILED: expected $1, installed is $(installed)" >&2; exit 1; }; echo "ok: $1 ($2)"; }
refuses() { if "${@:2}" > /dev/null 2>&1; then echo "FAILED: $1" >&2; exit 1; fi; echo "ok: $1"; }

for v in 1.0 1.1 1.2 1.3; do bundle "$v"; done
refuses "nothing is written without a key" env -u CUEBOT_FLATPAK_KEY "$here/repo.sh" add "$tmp/unsigned" "$tmp/1.0.flatpak"
[ ! -e "$tmp/unsigned" ]

publish 1.0
"$here/repo.sh" files "$tmp/www"
flatpak --user remote-add --from cuebot "$tmp/www/cuebot.flatpakrepo"
flatpak --user install -y --noninteractive --no-deps cuebot "$app" > /dev/null
is 1.0 "installed from the repository"
publish 1.1; update; is 1.1 "updated"
publish 1.0; update; is 1.0 "went back after a withdrawal"
publish 1.2; update; is 1.2 "updated past the withdrawn version"
publish 1.3
[ "$(ostree --repo="$repo" log "app/$app/x86_64/master" | grep -c '^commit ')" = 2 ] || { echo "FAILED: more than two commits are kept" >&2; exit 1; }
echo "ok: old commits are pruned"

refuses "too big for the site" env CUEBOT_FLATPAK_MAX_MB=0 "$here/repo.sh" finish "$repo"
cp -a "$repo" "$tmp/good"
printf x >> "$repo/summary"
refuses "a changed summary (verify)" "$here/repo.sh" verify "$repo"
rm -rf "$repo"; cp -a "$tmp/good" "$repo"; rm -f "$repo"/summary.sig "$repo"/summary.idx.sig
refuses "a summary without a signature (verify)" "$here/repo.sh" verify "$repo"
rm -rf "$repo"; cp -a "$tmp/good" "$repo"
gpg --batch --quiet --passphrase '' --quick-generate-key 'Somebody else <else@example.invalid>' ed25519 sign never 2> /dev/null
other="$(gpg --list-keys --with-colons | awk -F: '/^fpr/ { print $10 }' | tail -n1)"
CUEBOT_FLATPAK_KEY="$other" "$here/repo.sh" add "$repo" "$tmp/1.0.flatpak" > /dev/null
CUEBOT_FLATPAK_KEY="$other" "$here/repo.sh" finish "$repo" > /dev/null
refuses "another key (verify)" "$here/repo.sh" verify "$repo"
update || true; is 1.2 "an installed Cuebot does not take another key's version"

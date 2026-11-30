#!/usr/bin/env bash
# Cuebot's own Flatpak repository (OSTree, signed), published at https://techdaddykb.github.io/cuebot/flatpak/ so that
# software centers and "flatpak update" update Cuebot (.github/workflows/flatpak.yml, docs/CODE_SIGNING.md).
#   repo.sh add <repo> <bundle>       Imports a release's .flatpak bundle as the newest commit. A version older than the one
#                                     in the repository (a withdrawn release) gets a new commit, which Flatpak accepts.
#   repo.sh finish <repo>             Signs the summary, keeps the newest commits and checks the size.
#   repo.sh verify <repo>             Pulls it as a client would, with only the public key.
#   repo.sh files <folder>            Writes cuebot.flatpakrepo and io.github.cuebot.Cuebot.flatpakref.
# Signing (add, finish): GNUPGHOME holds the private key and CUEBOT_FLATPAK_KEY names its fingerprint. Nothing is ever
# written unsigned. The public key is packaging/flatpak/cuebot-flatpak.gpg (CUEBOT_FLATPAK_PUBLIC_KEY for another).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
app=io.github.cuebot.Cuebot
ref="app/$app/x86_64/master"
url="${CUEBOT_FLATPAK_URL:-https://techdaddykb.github.io/cuebot/flatpak}"
public="${CUEBOT_FLATPAK_PUBLIC_KEY:-$here/cuebot-flatpak.gpg}"
keep="${CUEBOT_FLATPAK_KEEP:-2}"               # commits: the newest version and the one before
max_mb="${CUEBOT_FLATPAK_MAX_MB:-600}"         # GitHub Pages allows 1 GB in all; the docs site needs the rest

need_key() {
  : "${CUEBOT_FLATPAK_KEY:?CUEBOT_FLATPAK_KEY is required: the repository is never written unsigned}"
  : "${GNUPGHOME:?GNUPGHOME is required}"
}

case "$1" in
  add)
    need_key
    repo="$2"
    [ -d "$repo/objects" ] || { mkdir -p "$repo"; ostree --repo="$repo" init --mode=archive-z2; }
    incoming="$(mktemp -d)"
    trap 'rm -rf "$incoming"' EXIT
    ostree --repo="$incoming" init --mode=archive-z2
    flatpak build-import-bundle --no-update-summary --gpg-sign="$CUEBOT_FLATPAK_KEY" --gpg-homedir="$GNUPGHOME" "$incoming" "$3"
    ostree --repo="$incoming" refs | grep -qx "$ref" || { echo "$3 does not hold $ref" >&2; exit 1; }
    # A new commit on top of the repository's own: clients refuse one with an older date, and a bundle has no history.
    flatpak build-commit-from --no-update-summary --src-repo="$incoming" --force --timestamp=NOW \
      --gpg-sign="$CUEBOT_FLATPAK_KEY" --gpg-homedir="$GNUPGHOME" "$repo" "$ref"
    ;;
  finish)
    need_key
    repo="$2"
    flatpak build-update-repo --gpg-sign="$CUEBOT_FLATPAK_KEY" --gpg-homedir="$GNUPGHOME" --title=Cuebot \
      --default-branch=master --prune --prune-depth="$((keep - 1))" "$repo"
    rm -rf "$repo/tmp" && mkdir "$repo/tmp"
    mb="$(du -sm --apparent-size "$repo" | cut -f1)"
    echo "The repository is $mb MB in $(find "$repo" -type f | wc -l) files, $(ostree --repo="$repo" log "$ref" | grep -c '^commit ') commit(s)."
    [ "$mb" -le "$max_mb" ] || { echo "That is more than $max_mb MB." >&2; exit 1; }
    ;;
  verify)
    repo="$(cd "$2" && pwd)"
    client="$(mktemp -d)"
    trap 'rm -rf "$client"' EXIT
    ostree --repo="$client" init --mode=bare-user-only
    ostree --repo="$client" remote add --gpg-import="$public" --set=gpg-verify=true --set=gpg-verify-summary=true cuebot "file://$repo"
    ostree --repo="$client" remote summary cuebot > /dev/null
    ostree --repo="$client" pull cuebot "$ref"
    echo "Signed by the key in $public."
    ;;
  files)
    mkdir -p "$2"
    key="$(base64 -w0 < "$public")"
    cat > "$2/cuebot.flatpakrepo" <<EOF
[Flatpak Repo]
Title=Cuebot
Url=$url/repo/
Homepage=https://techdaddykb.github.io/cuebot/
Comment=Cuebot releases
Description=Cuebot releases, updated with your other apps
Icon=https://techdaddykb.github.io/cuebot/assets/cuebot.png
GPGKey=$key
EOF
    cat > "$2/$app.flatpakref" <<EOF
[Flatpak Ref]
Title=Cuebot
Name=$app
Branch=master
Url=$url/repo/
SuggestRemoteName=cuebot
Homepage=https://techdaddykb.github.io/cuebot/
Icon=https://techdaddykb.github.io/cuebot/assets/cuebot.png
RuntimeRepo=https://dl.flathub.org/repo/flathub.flatpakrepo
IsRuntime=false
GPGKey=$key
EOF
    ;;
  *) sed -n '2,12p' "$0" >&2; exit 2 ;;
esac

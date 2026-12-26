#!/usr/bin/env bash
# The macOS half of .github/workflows/update-proof.yml. Only ever on a runner.
#   macos.sh build <rid> <arch>          1.1.0 (from the newest release's code) and 1.1.1 for the proof, ad-hoc signed
#   macos.sh build-signed <rid> <arch>   the same signed and notarized (as build.yml does), and a 1.1.2 that cannot start
#   macos.sh adhoc                       proves that an app without a developer team is refused, and how
#   macos.sh signed                      proves updates of really signed apps
set -euo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "This only runs on a GitHub runner." >&2; exit 1; }
root="$(cd "$(dirname "$0")/../.." && pwd)"
tools="$RUNNER_TEMP/update-proof-tools"
key="$RUNNER_TEMP/update-proof.key"
out="$RUNNER_TEMP/update-proof"
work="$RUNNER_TEMP/update-proof-work"

build() {   # build <rid> <arch> <version>...
  local rid="$1" arch="$2" from; shift 2
  dotnet build "$root/tools/update-key" -c Release -o "$tools/update-key"
  dotnet build "$root/tests/Cuebot.Update.Proof" -c Release -o "$tools/proof"
  CUEBOT_UPDATE_PROOF_KEY="$(dotnet "$tools/update-key/update-key.dll" generate --out "$key")"
  export CUEBOT_UPDATE_PROOF_KEY CuebotUpdateProof=true CUEBOT_HELPER_AOT=require
  mkdir -p "$out"
  "$root/tools/update-proof/released.sh" "$RUNNER_TEMP/released"
  for version in "$@"; do
    if [ "$version" = 1.1.0 ]; then from="$RUNNER_TEMP/released"; else from="$root"; fi
    if [ "$version" = 1.1.2 ]; then export CUEBOT_PROOF_REMOVE=libcoreclr.dylib; fi
    CuebotProofVersion="$version" "$from/packaging/macos/build-app.sh" "$version" "$rid"
    mv "$from/artifacts/Cuebot-macos-$arch.dmg" "$out/$version.dmg"
  done
}

case "$1" in
  build) build "$2" "$3" 1.1.0 1.1.1 ;;
  build-signed)
    : "${CUEBOT_MACOS_SIGN_IDENTITY:?The signing environment has no Developer ID certificate}" "${CUEBOT_NOTARY_KEY_PATH:?The signing environment has no notary key}"
    build "$2" "$3" 1.1.0 1.1.1 1.1.2
    ;;
  adhoc)
    "$tools/proof/update-proof" --kind dmg --adhoc --old "$out/1.1.0.dmg" --new "$out/1.1.1.dmg" --key "$key" --work "$work"
    ;;
  signed)
    # A login keychain of its own, unlocked, so that no prompt waits for nobody; the runner's own is put back.
    keychain="$RUNNER_TEMP/update-proof.keychain-db"
    before="$(security default-keychain -d user | sed -e 's/^ *"//' -e 's/" *$//')"
    password="$(uuidgen)"
    echo "::add-mask::$password"
    security create-keychain -p "$password" "$keychain"
    security set-keychain-settings "$keychain"
    security unlock-keychain -p "$password" "$keychain"
    searched=()
    while IFS= read -r line; do searched+=("$line"); done < <(security list-keychains -d user | sed -e 's/^ *"//' -e 's/" *$//')
    restore() {
      security default-keychain -d user -s "$before"
      security list-keychains -d user -s "${searched[@]}"
      security delete-keychain "$keychain"
    }
    trap restore EXIT
    # New items go to the default keychain, and are only found in those that are searched.
    security default-keychain -d user -s "$keychain"
    security list-keychains -d user -s "$keychain" "${searched[@]}"
    # Off on some runner images, where spctl would accept anything.
    spctl --status || sudo spctl --global-enable || true
    spctl --status || echo "::warning::Gatekeeper is off on this runner: what it would say is only seen through spctl's source."
    "$tools/proof/update-proof" --kind dmg --signed --old "$out/1.1.0.dmg" --new "$out/1.1.1.dmg" --broken "$out/1.1.2.dmg" --key "$key" --work "$work"
    ;;
  *) sed -n '2,7p' "$0" >&2; exit 2 ;;
esac

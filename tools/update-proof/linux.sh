#!/usr/bin/env bash
# The Linux half of .github/workflows/update-proof.yml. Only ever on a runner.
#   linux.sh build <appimage|tarball>   1.1.0 (from the newest release's code), 1.1.1 and a 1.1.2 that cannot start
#   linux.sh prove <appimage|tarball>   the proof, in a window on a virtual display; the AppImage from its FUSE mount
set -euo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "This only runs on a GitHub runner." >&2; exit 1; }
root="$(cd "$(dirname "$0")/../.." && pwd)"
tools="$RUNNER_TEMP/update-proof-tools"
key="$RUNNER_TEMP/update-proof.key"
out="$RUNNER_TEMP/update-proof"
kind="$2"
case "$kind" in appimage) suffix=AppImage ;; tarball) suffix=tar.gz ;; *) echo "unknown kind $kind" >&2; exit 2 ;; esac

case "$1" in
  build)
    dotnet build "$root/tools/update-key" -c Release -o "$tools/update-key"
    dotnet build "$root/tests/Cuebot.Update.Proof" -c Release -o "$tools/proof"
    CUEBOT_UPDATE_PROOF_KEY="$(dotnet "$tools/update-key/update-key.dll" generate --out "$key")"
    export CUEBOT_UPDATE_PROOF_KEY CuebotUpdateProof=true CUEBOT_HELPER_AOT=require
    mkdir -p "$out"
    today="$root"
    "$root/tools/update-proof/released.sh" "$RUNNER_TEMP/released"
    for version in 1.1.0 1.1.1 1.1.2; do
      export CuebotProofVersion="$version"
      if [ "$version" = 1.1.0 ]; then root="$RUNNER_TEMP/released"; else root="$today"; fi
      if [ "$kind" = appimage ]; then
        "$root/tools/publish.sh" linux-x64
        if [ "$version" = 1.1.2 ]; then rm "$root/artifacts/publish/linux-x64/libcoreclr.so"; fi
        "$root/packaging/linux/build-appimage.sh" linux-x64
        mv "$root/artifacts/Cuebot-x86_64.AppImage" "$out/$version.$suffix"
      else
        "$root/packaging/linux/build-tarball.sh" "$version" linux-x64
        name="Cuebot-$version-linux-x64"
        if [ "$version" = 1.1.2 ]; then
          rm "$root/artifacts/$name/lib/libcoreclr.so"
          "$root/tools/write-file-list.sh" "$root/artifacts/$name/lib" "$root/artifacts/$name/share"
          tar -C "$root/artifacts" -czf "$root/artifacts/$name.tar.gz" "$name"
        fi
        mv "$root/artifacts/$name.tar.gz" "$out/$version.$suffix"
        rm -r "$root/artifacts/$name"
      fi
    done
    ;;
  prove)
    Xvfb :99 -screen 0 1600x1000x24 > /dev/null 2>&1 &
    xvfb=$!
    trap 'kill "$xvfb"' EXIT
    export DISPLAY=:99
    # A folder of its own for settings, so that the login entry of an update is looked for where it is made.
    export XDG_CONFIG_HOME="$RUNNER_TEMP/update-proof-config"
    mkdir -p "$XDG_CONFIG_HOME"
    dbus-run-session -- "$tools/proof/update-proof" --kind "$kind" --old "$out/1.1.0.$suffix" --new "$out/1.1.1.$suffix" --broken "$out/1.1.2.$suffix" \
      --key "$key" --work "$RUNNER_TEMP/update-proof-work"
    ;;
  *) sed -n '2,5p' "$0" >&2; exit 2 ;;
esac

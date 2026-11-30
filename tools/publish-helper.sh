#!/usr/bin/env bash
# Puts the update helper (cuebot-update, src/Cuebot.Update) into a published Cuebot folder.
#   tools/publish-helper.sh <rid> <folder> [version]
# Native AOT when this machine can build it for <rid>. It needs clang, for another Linux architecture also its gcc cross
# toolchain (gcc-aarch64-linux-gnu), and it cannot be built for another operating system. Otherwise the fallback is a
# trimmed self-contained single file: the same program, about 16 MB instead of 4.
# CUEBOT_HELPER_AOT: auto (default), require (no fallback, for CI) or off.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
rid="$1"; folder="$2"; version="${3:-}"
mode="${CUEBOT_HELPER_AOT:-auto}"
out="$root/artifacts/helper/$rid"

args=("$root/src/Cuebot.Update/Cuebot.Update.csproj" -c Release -r "$rid" -p:DebugType=none -o "$out")
[ -z "$version" ] || args+=("-p:Version=$version")
# The host's objcopy cannot strip another architecture's program.
if [ "$rid" = linux-arm64 ] && [ "$(uname -m)" != aarch64 ] && command -v aarch64-linux-gnu-objcopy > /dev/null; then
  args+=(-p:ObjCopyName=aarch64-linux-gnu-objcopy)
fi

rm -rf "$out"
if [ "$mode" = off ] || ! dotnet publish "${args[@]}" -p:CuebotHelperAot=true; then
  if [ "$mode" = require ]; then
    echo "Native AOT failed for $rid" >&2
    exit 1
  fi
  echo "warning: cuebot-update for $rid is built without Native AOT (single file instead)" >&2
  rm -rf "$out"
  dotnet publish "${args[@]}" -p:CuebotHelperAot=false
fi
mkdir -p "$folder"
cp "$out/cuebot-update" "$folder/cuebot-update"
chmod 755 "$folder/cuebot-update"

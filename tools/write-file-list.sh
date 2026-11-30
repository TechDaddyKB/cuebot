#!/usr/bin/env bash
# Writes cuebot-files.txt into a program folder: every file of the package, so that an update knows what is Cuebot's and what
# somebody put there (src/Cuebot.App/Updates/ProgramFiles.cs). Last step before packing.
#   tools/write-file-list.sh <program folder> [<share folder>]
set -euo pipefail
list="cuebot-files.txt"
cd "$1"
touch "$list"
new="$(mktemp)"
{
  find . -type f | sed 's|^\./||'
  if [ -n "${2:-}" ]; then (cd "$OLDPWD" && cd "$2" && find . -type f | sed 's|^\./|../share/|'); fi
} | LC_ALL=C sort > "$new"
cat "$new" > "$list"
rm -f "$new"

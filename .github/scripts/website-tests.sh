#!/usr/bin/env bash
# Runs the tests that read website/, for a change that touches nothing else of the app (changes.sh). It finds them by the
# path in their source ("website", ... or "website/..."), so a new one is picked up by itself: name the file after its class.
set -euo pipefail
cd "$(dirname "$0")/../.."

files=$(git grep -lE '"website("|/)' -- 'tests/*.cs')
for project in $(cut -d/ -f1-2 <<< "$files" | sort -u); do
  filter=$(grep "^$project/" <<< "$files" | sed -E 's|.*/(.*)\.cs$|FullyQualifiedName~.\1.|' | paste -sd '|')
  echo "$project: $filter"
  dotnet test "$project" -c Release --filter "$filter"
done

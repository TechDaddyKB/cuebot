#!/usr/bin/env bash
# Checks out the newest release into a new folder: the update proof starts from the code people have, not from today's.
#   tools/update-proof/released.sh <folder>
set -euo pipefail
cd "$(dirname "$0")/../.."
tag="$(git ls-remote --tags --refs origin 'v*' | sed 's:.*refs/tags/::' | grep -E '^v[0-9]+\.[0-9]+\.[0-9]+$' | sort -V | tail -n1)"
[ -n "$tag" ] || { echo "There is no release to start from." >&2; exit 1; }
git fetch --quiet --depth 1 origin "refs/tags/$tag:refs/tags/$tag" 2>/dev/null || git rev-parse --verify --quiet "refs/tags/$tag" > /dev/null
git worktree add --detach "$1" "refs/tags/$tag" >&2
echo "The old version is built from $tag"

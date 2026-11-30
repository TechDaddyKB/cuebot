#!/usr/bin/env bash
# The update-index branch holds the signed channel indexes and release manifests that docs.yml publishes under
# https://techdaddykb.github.io/cuebot/updates/. Used by release.yml, rollout.yml and withdraw.yml, in this order:
#   channel-branch.sh checkout <folder>            The branch (or a new, empty one) in <folder>.
#   channel-branch.sh push <folder> <message>      Commits <folder>/updates and pushes it, never by force.
set -euo pipefail
branch=update-index
case "$1" in
  checkout)
    status=0
    git ls-remote --exit-code origin "refs/heads/$branch" > /dev/null || status=$?
    case "$status" in
      0)
        git fetch --depth=1 origin "$branch"
        git worktree add -B "$branch" "$2" FETCH_HEAD
        ;;
      2) git worktree add --orphan -b "$branch" "$2" ;;   # the first release
      *) echo "Could not ask for the $branch branch." >&2; exit 1 ;;
    esac
    mkdir -p "$2/updates"
    ;;
  push)
    cd "$2"
    git add -- updates
    if git diff --cached --quiet; then echo "Nothing changed."; exit 0; fi
    git -c user.name="github-actions[bot]" -c user.email="41898282+github-actions[bot]@users.noreply.github.com" commit -q -m "$3"
    git push origin "HEAD:refs/heads/$branch"
    ;;
  *) echo "Unknown command $1" >&2; exit 2 ;;
esac

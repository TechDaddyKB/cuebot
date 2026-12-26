#!/usr/bin/env bash
# Says what a change needs, as GITHUB_OUTPUT lines (build.yml and codeql.yml):
#   app=false      only text that no package or scan reads: the root README, CONTRIBUTING and SECURITY, docs/, website/ and
#                  the issue and pull request templates
#   website=true   website/ changed. Some tests compare it to the app: .github/scripts/website-tests.sh runs only those.
#   ios=false      nothing the iOS app or its scan is made of
# That goes for pull requests and pushes to main. Everything else (tags, the weekly scan) needs it all. Needs a checkout
# with fetch-depth 2: a pull request is checked out as a merge commit, whose first parent is the branch it goes into.
# For a push, BEFORE is the commit main was at (github.event.before).
set -euo pipefail

app=false website=false ios=false base=
if [ "${GITHUB_EVENT_NAME:-}" = pull_request ]; then
  base=HEAD^1
elif [ "${GITHUB_EVENT_NAME:-}" = push ] && [ "${GITHUB_REF:-}" = refs/heads/main ] && [ -n "${BEFORE:-}" ] \
    && git fetch --quiet --depth=1 origin "$BEFORE" 2>/dev/null; then
  base=$BEFORE
fi
if [ -n "$base" ]; then
  files=$(git diff --name-only --no-renames "$base" HEAD)
  [ -n "$files" ] || app=true ios=true
  while IFS= read -r file; do
    case "$file" in
      ''|README.md|CONTRIBUTING.md|SECURITY.md|docs/*|.github/ISSUE_TEMPLATE/*|.github/pull_request_template.md) ;;
      website/*) website=true ;;
      clients/ios/*|.github/workflows/codeql.yml|.github/codeql/*|.github/scripts/*) app=true ios=true ;;
      *) app=true ;;
    esac
  done <<< "$files"
else
  app=true website=true ios=true
fi
echo "app=$app"
echo "website=$website"
echo "ios=$ios"

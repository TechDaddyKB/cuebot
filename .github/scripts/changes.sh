#!/usr/bin/env bash
# Says what a pull request needs, as GITHUB_OUTPUT lines (build.yml and codeql.yml):
#   app=false   only text that no test, package or scan reads: the root README, CONTRIBUTING and SECURITY, docs/ and
#               the issue and pull request templates. website/ is not in that list, because tests compare it to the app.
#   ios=false   nothing the iOS app or its scan is made of
# Everything else (pushes to main, tags, the weekly scan) needs it all. Needs a checkout with fetch-depth 2: a pull
# request is checked out as a merge commit, whose first parent is the branch it goes into.
set -euo pipefail

app=false ios=false
if [ "${GITHUB_EVENT_NAME:-}" = pull_request ]; then
  files=$(git diff --name-only --no-renames HEAD^1 HEAD)
  [ -n "$files" ] || app=true ios=true
  while IFS= read -r file; do
    case "$file" in
      ''|README.md|CONTRIBUTING.md|SECURITY.md|docs/*|.github/ISSUE_TEMPLATE/*|.github/pull_request_template.md) ;;
      clients/ios/*|.github/workflows/codeql.yml|.github/codeql/*|.github/scripts/*) app=true ios=true ;;
      *) app=true ;;
    esac
  done <<< "$files"
else
  app=true ios=true
fi
echo "app=$app"
echo "ios=$ios"

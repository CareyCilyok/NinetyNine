#!/usr/bin/env bash
# Marks the feedback items named by "Feedback: #N" trailers fixed, for every commit that went live with
# this deploy: from the commit that was running before it, not just the last push, because a manual deploy
# can carry several pushes.
# Usage: mark-feedback-fixed.sh PREVIOUS_SHA DEPLOYED_SHA   (DRY_RUN=1 only prints the numbers)
set -euo pipefail
cd "$(dirname "$0")/../.."
. scripts/ci/lib.sh
previous="$1" sha="$2"
is_sha "$sha" || { echo "bad commit" >&2; exit 1; }

if is_sha "$previous" && git cat-file -e "$previous^{commit}" 2>/dev/null; then
  range="$previous..$sha" # empty for a rollback, which fixes nothing
else
  range="$sha~1..$sha"
fi
# Digits only, by construction: nothing else from a commit message leaves this line.
numbers="$(git log --format=%B "$range" \
  | grep -oiE '^[[:space:]]*Feedback:[[:space:]]*#[0-9]{1,6}[[:space:]]*$' \
  | grep -oE '[0-9]+' | sort -un | paste -sd, - || true)"
echo "Feedback items named in $range: ${numbers:-none}"
if [ -z "$numbers" ] || [ -n "${DRY_RUN:-}" ]; then exit 0; fi

ssh_setup
remote "docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --feedback-fixed --commit $sha --numbers $numbers" \
  | grep -E '^  [0-9]{3,}  (FIXED|skipped)' || true

#!/usr/bin/env bash
# Passes when the site is healthy AND running the expected commit: an old container can be healthy too.
# Usage: smoke-test.sh URL COMMIT
set -euo pipefail
site="${1%/}" expected="$2" attempts="${ATTEMPTS:-6}" delay="${DELAY:-10}"
[ -n "$expected" ] || { echo "no expected commit" >&2; exit 1; }
for i in $(seq 1 "$attempts"); do
  if curl -fsS -m 10 -o /dev/null "$site/healthz"; then
    running="$(curl -fsS -m 10 "$site/version" | sed -n 's/.*"commit":"\([0-9a-f]*\)".*/\1/p' || true)"
    if [ "$running" = "$expected" ]; then echo "Smoke test passed: running $running."; exit 0; fi
    echo "Attempt $i/$attempts: healthy, but running '${running:-unknown}', expected $expected."
  else
    echo "Attempt $i/$attempts: $site/healthz does not answer yet."
  fi
  [ "$i" -eq "$attempts" ] || sleep "$delay"
done
echo "Smoke test failed after $attempts attempts." >&2
exit 1

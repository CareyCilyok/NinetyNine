#!/usr/bin/env bash
#
# ux-shots.sh — screenshot the running app at real device widths.
#
# Exists because "the tests pass" says nothing about whether a screen is
# usable. Any change to a .razor or .razor.css file should be followed by a
# run of this, and the PNGs looked at, before the change is called done.
#
#   ./scripts/ux-shots.sh                  # shoot into screenshots/current
#   ./scripts/ux-shots.sh baseline         # shoot into screenshots/baseline
#   ./scripts/ux-shots.sh current 5099     # explicit port
#
# Assumes the app is already running (./scripts/ux-shots.sh does not start it):
#   dotnet run --project src/NinetyNine.Web
#
# Auth: uses the Development-only /mock/signin-as endpoint, so this only
# works against a Development build. It signs in as "carey" from the seeded
# beta roster.
#
# Output: screenshots/<label>/NN-<width>-<page>.png
set -uo pipefail

LABEL="${1:-current}"
PORT="${2:-5099}"
BASE="http://localhost:${PORT}"
PLAYER="${UX_SHOTS_PLAYER:-carey}"

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="${REPO_ROOT}/screenshots/${LABEL}"
PROFILE="$(mktemp -d)"

CHROME=""
for c in chromium chromium-browser google-chrome google-chrome-stable; do
  if command -v "$c" >/dev/null 2>&1; then CHROME="$c"; break; fi
done
if [ -z "$CHROME" ]; then
  echo "error: no chromium/chrome on PATH" >&2
  exit 1
fi

if ! curl -sf --max-time 5 "${BASE}/healthz" >/dev/null 2>&1; then
  echo "error: nothing healthy on ${BASE} — start the app first:" >&2
  echo "  dotnet run --project src/NinetyNine.Web" >&2
  exit 1
fi

rm -rf "$OUT"; mkdir -p "$OUT"

shoot() {  # shoot <width> <height> <name> <path>
  local w="$1" h="$2" name="$3" path="$4"
  "$CHROME" --headless=new --disable-gpu --no-sandbox --hide-scrollbars \
            --user-data-dir="$PROFILE" --virtual-time-budget=8000 \
            --window-size="${w},${h}" \
            --screenshot="${OUT}/${name}" \
            "${BASE}${path}" >/dev/null 2>&1
  printf '  %-34s %s\n' "$name" "$path"
}

# Warm-up: establish the auth cookie inside the persistent profile that every
# later invocation reuses.
#
# Two details matter and both were wrong the first time. Screenshotting to
# /dev/null makes chromium exit before the cookie is committed to the profile's
# store, and pointing at the bare signin endpoint ends on a 302, so capture can
# race the redirect. Landing on a real page with a real output file avoids both.
"$CHROME" --headless=new --disable-gpu --no-sandbox --no-first-run \
          --no-default-browser-check --user-data-dir="$PROFILE" \
          --virtual-time-budget=10000 --window-size=390,844 \
          --screenshot="${OUT}/_warmup.png" \
          "${BASE}/mock/signin-as?displayName=${PLAYER}&returnUrl=/games" >/dev/null 2>&1

# An in-progress game to point the scoring shots at.
COOKIE="$(mktemp)"
curl -s -c "$COOKIE" -L --max-time 20 -o /dev/null \
     "${BASE}/mock/signin-as?displayName=${PLAYER}"
GID="$(curl -s -b "$COOKIE" --max-time 20 "${BASE}/games" \
       | grep -oE '/games/[0-9a-f-]{36}/play' | head -1 \
       | grep -oE '[0-9a-f-]{36}')"
rm -f "$COOKIE"

echo "shooting ${LABEL} -> screenshots/${LABEL}"

# 390x844 is an iPhone 14/15 in portrait — the device this app is used on,
# and the width where the sub-768px scoring branch applies.
shoot 390 844 "01-phone-home.png"     "/"
shoot 390 844 "02-phone-play.png"     "/play"
shoot 390 844 "03-phone-games.png"    "/games"
shoot 390 844 "04-phone-profile.png"  "/players/me"
shoot 390 844 "05-phone-stats.png"    "/stats/me"

if [ -n "$GID" ]; then
  shoot 390 844 "06-phone-scoring.png" "/games/${GID}/play"
else
  echo "  (no in-progress game found — skipping phone scoring shot)"
fi

# 1280x900 clears the 768px breakpoint, so this is the nine-column grid.
shoot 1280 900 "20-desktop-home.png"  "/"
shoot 1280 900 "21-desktop-play.png"  "/play"
shoot 1280 900 "22-desktop-games.png" "/games"

if [ -n "$GID" ]; then
  shoot 1280 900 "23-desktop-scoring.png" "/games/${GID}/play"
fi

rm -f "${OUT}/_warmup.png"
rm -rf "$PROFILE"

echo
echo "wrote $(find "$OUT" -name '*.png' | wc -l) shots to screenshots/${LABEL}/"
echo
echo "CHECK: open ${LABEL}/04-phone-profile.png. If it shows the sign-in page,"
echo "       the mock-auth warm-up failed and EVERY shot here is unauthenticated."
echo "       A folder of login screens looks plausible at a glance — verify once."

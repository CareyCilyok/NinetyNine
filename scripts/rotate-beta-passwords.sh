#!/usr/bin/env bash
# rotate-beta-passwords.sh — Generate new beta-tester passwords and store them
# in the BETA_TESTER_PASSWORDS GitHub Actions secret.
#
# Why: every seeded account was created with the dev password in DataSeeder.cs,
# which is published in this repo. On production, SeededCredentialGuard replaces
# it at startup — testers listed in this secret get their password, every other
# seeded account is locked. See docs/defects.md DEF-015.
#
# What it does:
#   1. Generates a random password per tester that meets PasswordValidator's
#      policy (>=10 chars, upper, lower, digit, symbol from !@#$%^&*).
#   2. Sets BETA_TESTER_PASSWORDS to the JSON object {"name": "password", ...}.
#      deploy.yml base64-encodes it into the VM's .env.
#   3. Writes a copy, readable only by you, for handing passwords to testers.
#      Send each tester theirs over a private channel, then delete the file.
#
# Takes effect on the next deploy (push to master or `gh workflow run deploy.yml`).
# The secret is authoritative: re-running this rotates every listed password.
#
# Usage:
#   ./scripts/rotate-beta-passwords.sh                 # all seven testers
#   ./scripts/rotate-beta-passwords.sh carey george    # only these; the rest get locked
#   ./scripts/rotate-beta-passwords.sh --repo owner/name [names...]
#
# Requires: gh (authenticated), python3.

set -euo pipefail

ALL_TESTERS=(carey george carey_b tom jeri eli kyle)   # IDataSeeder.TestPlayerDisplayNames
REPO=""
TESTERS=()

while [[ $# -gt 0 ]]; do
    case "$1" in
        --repo) REPO="$2"; shift 2 ;;
        -h|--help) sed -n '2,27p' "$0"; exit 0 ;;
        -*) echo "unknown option: $1" >&2; exit 2 ;;
        *) TESTERS+=("$1"); shift ;;
    esac
done
[[ ${#TESTERS[@]} -eq 0 ]] && TESTERS=("${ALL_TESTERS[@]}")

for t in "${TESTERS[@]}"; do
    [[ " ${ALL_TESTERS[*]} " == *" $t "* ]] \
        || { echo "error: '$t' is not a seeded beta tester (${ALL_TESTERS[*]})" >&2; exit 2; }
done

command -v gh >/dev/null || { echo "error: gh CLI not found" >&2; exit 1; }
gh auth status >/dev/null 2>&1 || { echo "error: gh is not authenticated (gh auth login)" >&2; exit 1; }
[[ -z "$REPO" ]] && REPO="$(gh repo view --json nameWithOwner -q .nameWithOwner)"

OUT_DIR="${XDG_STATE_HOME:-$HOME/.local/state}/ninetynine"
mkdir -p "$OUT_DIR" && chmod 700 "$OUT_DIR"
OUT_FILE="$OUT_DIR/beta-passwords-$(date +%Y%m%d-%H%M%S).txt"

umask 077
# Generate in Python: the secrets module is a CSPRNG, and building JSON there
# avoids shell quoting of symbol characters. Passwords are 16 chars and always
# include one of each required class, then shuffled.
JSON="$(python3 -I - "${TESTERS[@]}" <<'PY'
import json, secrets, string, sys
symbols = "!@#$%^&*"
alphabet = string.ascii_letters + string.digits + symbols
def make():
    chars = [secrets.choice(string.ascii_uppercase), secrets.choice(string.ascii_lowercase),
             secrets.choice(string.digits), secrets.choice(symbols)]
    chars += [secrets.choice(alphabet) for _ in range(12)]
    secrets.SystemRandom().shuffle(chars)
    return "".join(chars)
print(json.dumps({name: make() for name in sys.argv[1:]}))
PY
)"

# Stdin, not --body: keeps the value out of the process list. Never `--body -`
# (gh stores the literal "-"; see bootstrap-secrets.sh).
printf '%s' "$JSON" | gh secret set BETA_TESTER_PASSWORDS --repo "$REPO"

printf '%s' "$JSON" | python3 -I -c '
import json, sys
for name, pw in json.load(sys.stdin).items():
    print(f"{name:10} {pw}")' > "$OUT_FILE"

echo "Set BETA_TESTER_PASSWORDS on $REPO for: ${TESTERS[*]}"
missing=()
for t in "${ALL_TESTERS[@]}"; do [[ " ${TESTERS[*]} " == *" $t "* ]] || missing+=("$t"); done
[[ ${#missing[@]} -gt 0 ]] && echo "Not listed — will be LOCKED on next deploy: ${missing[*]}"
echo
echo "Passwords saved to: $OUT_FILE  (mode 600)"
echo "Send each tester theirs privately, then delete the file."
echo "They take effect on the next deploy: gh workflow run deploy.yml --repo $REPO"

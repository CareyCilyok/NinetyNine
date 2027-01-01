#!/usr/bin/env bash
# Writes the server's .env to stdout from the job's variables.
# Usage: render-env.sh IMAGE_REPO IMAGE_TAG
set -euo pipefail

# Without these the site would start broken, so stop before touching the server.
: "${MONGO_CONNECTION_STRING:?is not set}" "${GOOGLE_CLIENT_ID:?is not set}" "${GOOGLE_CLIENT_SECRET:?is not set}"
: "${CLOUDFLARE_TUNNEL_TOKEN:?is not set: the site would go offline}" "${PUBLIC_URL:?is not set}"

line() { printf '%s=%s\n' "$1" "$2"; }
# An empty value would override the default in docker-compose.yml with nothing.
line_if_set() { if [ -n "${!1:-}" ]; then line "$1" "${!1}"; fi; }

line IMAGE_REPO "$1"
line IMAGE_TAG "$2"
line MONGO_CONNECTION_STRING "$MONGO_CONNECTION_STRING"
line MONGO_DATABASE_NAME NinetyNine
line GOOGLE_CLIENT_ID "$GOOGLE_CLIENT_ID"
line GOOGLE_CLIENT_SECRET "$GOOGLE_CLIENT_SECRET"
line FEEDBACK_TRIAGERS "${FEEDBACK_TRIAGERS:-}"
line ADMINS "${ADMINS:-}"
line PUBLIC_URL "$PUBLIC_URL"
line CLOUDFLARE_TUNNEL_TOKEN "$CLOUDFLARE_TUNNEL_TOKEN"
line COMPOSE_PROFILES tunnel
line_if_set SMTP_HOST
line_if_set SMTP_PORT
line_if_set SMTP_USERNAME
# In single quotes, so that compose takes a $ or a # in it as it is.
if [ -n "${SMTP_PASSWORD:-}" ]; then printf "SMTP_PASSWORD='%s'\n" "$SMTP_PASSWORD"; fi
line_if_set EMAIL_FROM
line_if_set AUTH_REQUIRE_EMAIL_VERIFICATION
line_if_set CF_REALTIME_APP_ID
line_if_set CF_REALTIME_APP_TOKEN
line_if_set CF_TURN_KEY_ID
line_if_set CF_TURN_API_TOKEN

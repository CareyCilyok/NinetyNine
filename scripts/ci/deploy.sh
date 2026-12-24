#!/usr/bin/env bash
# Deploys one commit's image to the production server.
#
# The server cannot reach the house registry (it is not on the internet), so this job pulls the image and
# streams it to the server over SSH. The server needs no registry login.
set -euo pipefail
cd "$(dirname "$0")/../.."
. scripts/ci/lib.sh

SHA="${DEPLOY_SHA:-$CI_COMMIT_SHA}"
is_sha "$SHA" || { echo "DEPLOY_SHA must be a full 40-character commit" >&2; exit 1; }
git merge-base --is-ancestor "$SHA" "$CI_COMMIT_SHA" || { echo "$SHA is not on master" >&2; exit 1; }
IMAGE="$CI_REGISTRY_IMAGE:$SHA"
if [ -n "${DEPLOY_SHA:-}" ]; then
  SOURCE="$IMAGE" # a rollback: this pipeline built nothing, so there is only the tag to go by
else
  [[ "${IMAGE_DIGEST:-}" =~ ^sha256:[0-9a-f]{64}$ ]] || { echo "no digest from publish-image" >&2; exit 1; }
  SOURCE="$CI_REGISTRY_IMAGE@$IMAGE_DIGEST"
fi

ssh_setup
umask 077
scripts/ci/render-env.sh "$CI_REGISTRY_IMAGE" "$SHA" > "$SSH_DIR/env"

previous="$(curl -fsS -m 10 "${PUBLIC_URL%/}/version" | sed -n 's/.*"commit":"\([0-9a-f]*\)".*/\1/p' || true)"
is_sha "$previous" || previous=""
echo "Running now: ${previous:-unknown}. Deploying: $SHA."

echo "Sending $SOURCE..."
printf '%s' "$CI_REGISTRY_PASSWORD" | skopeo login "$CI_REGISTRY" -u "$CI_REGISTRY_USER" \
  --password-stdin --authfile "$SSH_DIR/auth.json" >/dev/null
skopeo copy -q --authfile "$SSH_DIR/auth.json" "docker://$SOURCE" "docker-archive:$SSH_DIR/image.tar:$IMAGE"
gzip -1 -c "$SSH_DIR/image.tar" | remote 'gunzip | docker load'

# Everything above left the running site alone. The files go in next to the live ones and are then renamed.
remote 'umask 077; mkdir -p /opt/ninetynine && chmod 750 /opt/ninetynine && cat > /opt/ninetynine/.env.new' < "$SSH_DIR/env"
remote 'cat > /opt/ninetynine/docker-compose.yml.new' < docker-compose.yml
# Written in place, not renamed: Caddy's container has this very file mounted.
remote 'cat > /opt/ninetynine/Caddyfile' < Caddyfile

echo "Restarting..."
remote bash -s <<'REMOTE'
set -euo pipefail
cd /opt/ninetynine
chmod 600 .env.new
chmod 644 docker-compose.yml.new Caddyfile
docker compose --env-file .env.new -f docker-compose.yml.new config -q
cp -p .env .env.previous 2>/dev/null || true
cp -p docker-compose.yml docker-compose.yml.previous 2>/dev/null || true
mv .env.new .env
mv docker-compose.yml.new docker-compose.yml
docker compose up -d --remove-orphans
# A changed Caddyfile does not recreate the container, so ask for it.
docker compose exec -T caddy caddy reload --config /etc/caddy/Caddyfile
docker image prune -f
REMOTE

printf 'DEPLOYED_SHA=%s\nPREVIOUS_SHA=%s\n' "$SHA" "$previous" > deploy.env
chmod 644 deploy.env

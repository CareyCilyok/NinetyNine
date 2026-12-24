# Shared by the deploy jobs in .gitlab-ci.yml. Never use `set -x` in these scripts: they handle secrets.

is_sha() { [[ "$1" =~ ^[0-9a-f]{40}$ ]]; }

# Sets up SSH from the job's variables. The server's host key is pinned, not fetched at deploy time.
ssh_setup() {
  : "${AZURE_VM_HOST:?}" "${AZURE_VM_USER:?}" "${AZURE_VM_HOST_KEY:?}" "${AZURE_VM_SSH_KEY_B64:?}"
  SSH_DIR="$(mktemp -d)"
  trap 'rm -rf "$SSH_DIR"' EXIT
  (umask 077
    printf '%s' "$AZURE_VM_SSH_KEY_B64" | base64 -d > "$SSH_DIR/key"
    printf '%s\n' "$AZURE_VM_HOST_KEY" > "$SSH_DIR/known_hosts")
  SSH_OPTS=(-i "$SSH_DIR/key" -o IdentitiesOnly=yes -o BatchMode=yes -o ConnectTimeout=20
    -o ServerAliveInterval=15 -o StrictHostKeyChecking=yes -o "UserKnownHostsFile=$SSH_DIR/known_hosts")
  TARGET="$AZURE_VM_USER@$AZURE_VM_HOST"
}

remote() { ssh "${SSH_OPTS[@]}" "$TARGET" "$@"; }

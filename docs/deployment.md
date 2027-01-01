# NinetyNine — Production Deployment Runbook

This document is the authoritative runbook for standing up the NinetyNine production environment from scratch. It covers Azure VM provisioning, Docker runtime setup, MongoDB Atlas configuration, Google OAuth credentials, and the GitLab deployment pipeline.

For the overall system blueprint, see [architecture.md](./architecture.md). Section 10 of that document describes the deployment topology; Section 11 describes the CI/CD pipeline.

---

## Overview

### Architecture Diagram

```
Browser
  │
  │  HTTP :80
  ▼
┌─────────────────────────────────────────────┐
│  Azure Linux VM (Ubuntu 22.04, Standard_B2s) │
│                                              │
│  ┌──────────────────────────────────────┐    │
│  │  Docker: web container               │    │
│  │  NinetyNine.Web (Blazor Server :8080)│    │
│  │  Mapped → host port 80               │    │
│  └────────────────┬─────────────────────┘    │
└───────────────────┼──────────────────────────┘
                    │  MongoDB Atlas connection string (TLS)
                    ▼
          ┌──────────────────────┐
          │  MongoDB Atlas M0    │
          │  (shared cluster)    │
          └──────────────────────┘

Auth flow (separate):
Browser ──► Google OAuth ──► /signin-google ──► cookie issued

CI/CD:
GitLab push to master
  → tests, lint
  → build image → GitLab registry
  → stream the image to the VM over SSH → docker compose up -d
  → smoke test /healthz and /version
```

### Trust Boundaries

| Boundary | Protocol | Auth |
|---|---|---|
| Browser → VM | HTTP (TLS deferred) | Session cookie (`NinetyNine.Auth`) |
| VM → MongoDB Atlas | TLS (embedded in connection string) | Username + password in connection string |
| Browser → Google OAuth | HTTPS | Handled by Google |
| GitLab deploy runner → VM | SSH | Private key (`AZURE_VM_SSH_KEY_B64`); the VM's host key is pinned |
| GitLab runners → GitLab registry | HTTPS | The job's own short-lived token |

---

## Quick Start (Automated)

This is the **primary deployment path**. The `infra/main.bicep` template plus the three scripts under `scripts/` replace the manual `az` and SSH steps that used to live in Parts 1 and 2 of this runbook (those are preserved as Appendix C: Manual Provisioning Reference for fallback/reference).

End-to-end time once Atlas exists: ~10 minutes. (Google OAuth setup is **deferred** for the initial deploy — see [Part 4](#part-4-google-oauth-setup) for the rationale and the tracked work in the v2 roadmap backlog.)

### What gets created

The Bicep template provisions everything in a single resource group:

| Resource | Bicep type | Notes |
|---|---|---|
| Standard_B2s VM | `Microsoft.Compute/virtualMachines` | Ubuntu 22.04 LTS Gen2, SSH key auth only, cloud-init bootstrap |
| Standard SSD OS disk | (inline on VM) | 30 GB; deleted with VM |
| Static public IP | `Microsoft.Network/publicIPAddresses` | Standard SKU, IPv4 |
| Network interface | `Microsoft.Network/networkInterfaces` | Bound to vnet + public IP + NSG |
| Virtual network | `Microsoft.Network/virtualNetworks` | 10.0.0.0/16 with subnet 10.0.1.0/24 |
| Network security group | `Microsoft.Network/networkSecurityGroups` | SSH from operator IP only; HTTP :80 from Internet |

Cloud-init (`infra/cloud-init.yaml`) runs on first boot and installs Docker Engine + Compose v2 from the official Docker apt repo, adds `azureuser` to the `docker` group, creates `/opt/ninetynine`, and enables `fail2ban` + `unattended-upgrades` (security-only). After it finishes, the VM is ready for the deploy job to SSH in.

### Prerequisites for the automated path

1. Azure free or PAYG account, signed in via `az login`. Verify with `az account show`.
2. Maintainer access to the project on `git.clusterone.net`.
3. Deploy SSH keypair generated at `~/.ssh/ninetynine_deploy` (see `ssh-keygen` command in [Prerequisites](#prerequisites) below).
4. MongoDB Atlas M0 cluster created (still manual — see [Part 3](#part-3-mongodb-atlas-setup)). Copy the connection string with `/NinetyNine` in the path.
5. ~~Google OAuth client created~~ **Deferred — skip for the initial deploy.** Google OAuth is not yet wired into the app code. See [Part 4](#part-4-google-oauth-setup) for the rationale and the tracked deferred work in the v2 roadmap backlog. The two `GOOGLE_*` variables hold a placeholder, because the deploy refuses to run without them.

### Three commands to deploy

```bash
# 1. Provision Azure infrastructure (creates RG, VM, IP, NSG; runs cloud-init).
#    Auto-detects your operator IP for the SSH NSG rule, prompts to confirm
#    parameters before deploying. Takes 2-4 minutes.
./scripts/provision-azure.sh
# → prints VM_PUBLIC_IP

# 2. Update Atlas Network Access: add VM_PUBLIC_IP to the allowlist.
# 3. (Deferred — Google OAuth not yet wired in app; skip for initial deploy.)

# 4. Set the GitLab CI/CD variables: see Part 5.

# 5. Deploy: push to master on GitLab, or run a new pipeline there on master
#    (Build → Pipelines → New pipeline).
git push origin master

# 6. Verify health.
curl -fsS http://VM_PUBLIC_IP/healthz
```

Then sign in with email/password (the production-ready auth path) and create a test game per [Part 7: Verification](#part-7-verification). (Google OAuth is deferred — see [Part 4](#part-4-google-oauth-setup).)

### Useful overrides

`provision-azure.sh` accepts flags for cases where defaults don't fit. See `./scripts/provision-azure.sh --help`. Common ones:

```bash
--location westus2                          # different Azure region
--operator-ip 1.2.3.4                       # override IP auto-detect (e.g. behind CGNAT)
--vm-size Standard_B1s                      # downgrade for free-tier 12-month VM hours
--resource-group rg-ninetynine-prod-westus2 # custom RG name
```

### Re-running the provision script

The Bicep template is idempotent. Re-running `provision-azure.sh` against an existing deployment will reconcile drift (e.g., re-applies your operator IP to the SSH NSG rule if it changed). It will not destroy or recreate the VM unless you change a property that requires replacement (VM size changes are in-place; image changes are not).

### Tearing it all down

```bash
./scripts/teardown-azure.sh
# Lists everything in the RG, requires you to type the RG name to confirm,
# then deletes the entire group asynchronously. External services (Atlas,
# Google OAuth, GitLab and its images) are untouched.
```

### Troubleshooting the automated path

| Symptom | Cause | Fix |
|---|---|---|
| `provision-azure.sh` fails with `SkuNotAvailable` | B2s not available in your subscription's region/zone | Pass `--location <other-region>` (try `westus2`, `centralus`, `northeurope`) |
| `provision-azure.sh` fails with `OperationNotAllowed: vCPU quota exceeded` | New subscriptions have low default CPU quotas in some regions | Request a quota increase via the portal: Subscriptions → Usage + quotas → Compute (typically approved within minutes for B-series) |
| `provision-azure.sh` succeeds but SSH fails with "connection refused" | Cloud-init is still running on the VM | Wait 3-5 minutes; check `sudo cloud-init status --long` after SSH connects |
| `deploy` job fails with "Host key verification failed" | The VM was rebuilt, so its host key changed | Check the new key on the VM itself, then update `AZURE_VM_HOST_KEY` in GitLab |
| `deploy` job cannot connect | The NSG has no SSH rule for the runner, whose address changes (it goes out through a VPN) | Keep the `allow-ssh-internet` rule in `infra/main.bicep` |
| Bicep deployment fails with `InvalidParameter` on `sshPublicKey` | Public key isn't a valid OpenSSH format | Confirm the key starts with `ssh-ed25519` or `ssh-rsa`. Do NOT pass the private key. |
| `cloud-init status` shows `error` after VM provisions | Docker apt repo unreachable, or apt lock contention with unattended-upgrades during first-boot | SSH in, `sudo cat /var/log/cloud-init-output.log` for the failing step. Often re-runnable: `sudo cloud-init clean --logs && sudo cloud-init init && sudo cloud-init modules --mode=final` |

### When to use the manual path instead

Use the Manual Provisioning Reference (Appendix C, originally Parts 1–2 of this doc) when:

- You're debugging the automated path and need to bisect which step is failing
- You're learning Azure resource creation and want to see each command explicitly
- You need a one-off resource configuration that the Bicep template doesn't parameterize

The manual and automated paths produce identical end states; you can mix them (e.g., provision via Bicep, then add an additional resource manually).

---

## Prerequisites

Before starting, confirm you have:

- An Azure subscription with permission to create resource groups and virtual machines (Contributor role or equivalent)
- A MongoDB Atlas account (free at [cloud.mongodb.com](https://cloud.mongodb.com))
- A Google Cloud project with the OAuth 2.0 API enabled
- The project on `git.clusterone.net`, with permission to set CI/CD variables
- An SSH keypair generated locally (see below if you need to create one)

**Generate an SSH keypair** (skip if you already have one):

```bash
ssh-keygen -t ed25519 -C "ninetynine-deploy" -f ~/.ssh/ninetynine_deploy
```

This produces `~/.ssh/ninetynine_deploy` (private key) and `~/.ssh/ninetynine_deploy.pub` (public key). You will use the public key when creating the VM and the private key as a GitLab CI/CD variable (Part 5).

---

## Parts 1 + 2 — moved to Appendix C

The manual Azure CLI walkthrough and VM bootstrap steps that used to live here have been moved to **[Appendix C: Manual Provisioning Reference](#appendix-c-manual-provisioning-reference)** at the end of this document. The primary path is now [Quick Start (Automated)](#quick-start-automated) above, which uses `infra/main.bicep` + `scripts/provision-azure.sh` to perform the same work in two commands.

If the automated path fails or you want to understand the underlying steps, jump to Appendix C.

---

## Part 3: MongoDB Atlas Setup

### Create a free tier cluster

1. Log in to [cloud.mongodb.com](https://cloud.mongodb.com)
2. Click **Create** → **M0 Free**
3. Select the cloud provider and region closest to your Azure VM region
   - If your VM is in Azure East US, choose AWS us-east-1 or Azure East US if available
   - Exact region match is not always possible on the free tier; pick the geographically closest option
4. Name the cluster (e.g., `ninetynine-prod`) and click **Create Deployment**

### Create a dedicated database user

Do not use the Atlas admin account for the application. Create a least-privilege user:

1. In Atlas, go to **Database Access** → **Add New Database User**
2. Authentication method: **Password**
3. Username: `ninetynine-app`
4. Password: generate a strong random password and record it securely
5. Database user privileges: select **Custom Role** or use **Built-in Role** → choose **Read and write to any database**, then scope it:
   - Click **Add Specific Privilege**
   - Privilege: `readWrite`
   - Database: `NinetyNine`
   - Collection: leave blank (applies to all collections in that database)
6. Click **Add User**

This user can only read and write data in the `NinetyNine` database. It cannot create or drop databases, access Atlas admin functions, or read other databases.

### Allow the VM's IP in Atlas network access

Atlas blocks all connections by default. You must add the VM's public IP to the allowlist:

1. In Atlas, go to **Network Access** → **Add IP Address**
2. Enter the VM's public IP (the one you recorded in Part 1)
3. Add an optional comment: `Azure VM prod - vm-ninetynine-prod`
4. Click **Confirm**

**Alternative for initial setup**: allow `0.0.0.0/0` (any IP). This is less secure but can unblock debugging if you are unsure of the correct IP. Switch to the specific VM IP once confirmed working, or leave it if you accept the risk (Atlas auth still protects the data).

If you switch from a dynamic to a static IP, or if Azure reassigns the IP for any reason, you must update the Atlas allowlist.

### Get the connection string

1. In Atlas, click **Connect** on your cluster → **Drivers**
2. Select **Python** or any driver — the format is the same; you only need the connection string
3. Copy the `mongodb+srv://` string; it looks like:
   ```
   mongodb+srv://ninetynine-app:<password>@ninetynine-prod.xxxxx.mongodb.net/?retryWrites=true&w=majority
   ```
4. Replace `<password>` with the actual password you set for `ninetynine-app`
5. Add the database name to the path:
   ```
   mongodb+srv://ninetynine-app:<password>@ninetynine-prod.xxxxx.mongodb.net/NinetyNine?retryWrites=true&w=majority
   ```

This is the value you will store as the `MONGO_CONNECTION_STRING` GitLab CI/CD variable.

### Atlas free tier limits

| Limit | Value | Impact |
|---|---|---|
| Storage | 512 MB | Sufficient for hundreds of players and thousands of games; avatar GridFS storage is the main consumer |
| Connections | 500 max | More than enough for Blazor Server with a small user base |
| Shared cluster | No dedicated compute | Occasional cold-start latency; not suitable for high-traffic production use |

When you outgrow the free tier, upgrade to M2 ($9/mo) or M5 ($25/mo) in the Atlas UI with no application changes required — the connection string format remains the same.

---

## Part 4: Google OAuth Setup

> **Deferred for the initial production deploy.** The app does not currently consume `Auth:Google:ClientId` / `Auth:Google:ClientSecret` config — there is no `AddGoogle()` in `src/NinetyNine.Web/Program.cs` and no Google authentication NuGet package is referenced. Email/password authentication is fully wired and works in production without this step.
>
> The work to wire up Google OAuth is tracked in [`docs/plans/v2-roadmap.md`](./plans/v2-roadmap.md) → **Deferred / unscheduled backlog** → **TD-1: Google OAuth integration**, which captures the package add, `Program.cs` changes, endpoint wiring, UI, and tests required.
>
> GitLab holds the literal placeholder string `deferred-see-v2-roadmap-backlog` for both `GOOGLE_CLIENT_ID` and `GOOGLE_CLIENT_SECRET` because the deploy refuses to run without them; the app reads neither value.
>
> The walkthrough below remains accurate and is preserved for the eventual integration. **Skip this entire Part 4 for the initial deploy** and proceed to Part 5.

### Create the OAuth 2.0 credentials

1. Go to [console.cloud.google.com](https://console.cloud.google.com)
2. Select your project (or create one: **New Project** → name it `NinetyNine`)
3. Navigate to **APIs & Services** → **OAuth consent screen**

### Configure the OAuth consent screen

1. User type: **External** (allows any Google account to sign in, not just accounts in your org)
2. App name: `NinetyNine`
3. User support email: your email address
4. Developer contact information: your email address
5. Scopes: add the following three scopes:
   - `openid`
   - `https://www.googleapis.com/auth/userinfo.email`
   - `https://www.googleapis.com/auth/userinfo.profile`
   These are the minimum required. NinetyNine does not request any Google Drive, Calendar, or other sensitive scopes.
6. Test users: in **Testing** publishing status, add the Google accounts that should be able to sign in during testing
7. Save and continue

**Publishing status tradeoffs**:

| Status | Who can log in | Google verification required |
|---|---|---|
| Testing | Only accounts on the test user list (up to 100) | No |
| In production | Any Google account | Yes, for sensitive/restricted scopes (not required for openid/email/profile) |

For a personal project or small group, **Testing** mode is fine indefinitely. Users not on the test list will see an "Access blocked: app has not completed Google verification" error. For openid/email/profile scopes, you can publish to production without going through the full verification process — Google only requires verification for sensitive scopes.

### Create the credentials

1. Go to **APIs & Services** → **Credentials** → **Create Credentials** → **OAuth client ID**
2. Application type: **Web application**
3. Name: `NinetyNine Web`
4. Authorized redirect URIs — add:
   ```
   http://<VM_PUBLIC_IP>/signin-google
   ```
   Replace `<VM_PUBLIC_IP>` with the IP from Part 1.

   **Note**: when you add a custom domain and TLS later, add a second redirect URI:
   ```
   https://<your-domain>/signin-google
   ```
   You can have multiple redirect URIs on one credential; the old one can remain.
5. Click **Create**
6. Copy the **Client ID** and **Client Secret** from the popup — you will not be able to retrieve the secret again without regenerating it

---

## Part 5: GitLab CI/CD variables

They are under **Settings → CI/CD → Variables** of the project. Every one is **Protected** and limited to the
`production` environment, so only jobs on `master` can read it, with variable expansion off. The header of
[.gitlab-ci.yml](../.gitlab-ci.yml) lists them all.

| Variable | What it is |
|---|---|
| `AZURE_VM_HOST`, `AZURE_VM_USER` | The VM's public IP, and `azureuser` |
| `AZURE_VM_SSH_KEY_B64` | `base64 -w0 ~/.ssh/ninetynine_deploy`. Encoded because GitLab can only mask a single line |
| `AZURE_VM_HOST_KEY` | The VM's `known_hosts` line, ed25519. The deploy refuses any other host key |
| `MONGO_CONNECTION_STRING` | From Part 3, with the database name in the path and the password filled in |
| `GOOGLE_CLIENT_ID`, `GOOGLE_CLIENT_SECRET` | Placeholders until Google sign-in is built (Part 4) |
| `CLOUDFLARE_TUNNEL_TOKEN` | See [https-setup.md](https-setup.md) |
| `SMTP_HOST`, `SMTP_PORT`, `SMTP_USERNAME`, `SMTP_PASSWORD`, `EMAIL_FROM` | See "Email" below. `SMTP_PORT` is only needed if it is not 587 |
| `PUBLIC_URL` | `https://winnerbreaks.com` |
| `FEEDBACK_TRIAGERS`, `ADMINS` | Player ids, comma-separated |
| `AUTH_REQUIRE_EMAIL_VERIFICATION` | `true` to need a verified email to sign in |

The secret ones are also **Masked**. A changed variable takes effect at the next deploy: run a new pipeline
on `master`.

If the Atlas password changes, update `MONGO_CONNECTION_STRING` at once and deploy. If the VM is rebuilt,
update `AZURE_VM_HOST` and `AZURE_VM_HOST_KEY`, and the key pair if you made a new one.

---

## Part 6: Deploying

Push to `master` on GitLab. The pipeline runs `build-test` and `lint`, then:

| Job | What it does |
|---|---|
| `publish-image` | Builds the image, stamps it with the commit, pushes it to the GitLab registry and records its digest |
| `deploy` | Streams exactly that image to the VM over SSH, writes `docker-compose.yml`, `Caddyfile` and `.env`, and runs `docker compose up -d`. The previous compose file and `.env` stay beside them as `*.previous` |
| `smoke-test` | `/healthz` must answer and `/version` must report the commit just deployed |
| `mark-feedback-fixed` | Reads `Feedback: #N` from every commit since the one that was live, and marks those items fixed |

Deploys queue, and one that has started is never cancelled. Logs are under **Build → Pipelines**, and the
history under **Operate → Environments → production**. If `publish-image` fails on a network timeout, retry the
job; the site has not been touched at that point.

### Dependency updates (Renovate)

Renovate replaces Dependabot, which cannot merge into GitHub now that it is a mirror. The `renovate` job in
`.gitlab-ci.yml` runs only in a pipeline started by a schedule with `RENOVATE=true`, and every other job stays
out of a schedule pipeline, so it can never test, build or deploy. It reads `renovate.json`.

- **Once a week** it opens or updates one merge request for every minor and patch update together, and one
  merge request for each new major version. Three open at most. It rebases a branch only when it conflicts, so
  a push to master does not set off a pipeline on every Renovate branch.
- **A release must be 7 days old** before Renovate proposes it, so a hijacked version has time to be caught.
- **Nothing runs or merges by itself.** On a Renovate merge request, `build-test`, `lint` and `docker-build`
  wait: read the versions it changes, then press **Play** on each. They run on the runner whose Docker daemon
  also builds master's images, so nothing new runs there unread. Merge by hand once they pass: the merge is a
  production deploy.
- **FluentAssertions stays below 8**, which moved to a paid licence. GitHub Actions are not updated: GitHub's
  workflows are switched off.

Setting it up, once, in GitLab:

1. **Settings → Access tokens → Add new token** on the project: name `renovate`, role **Developer**, scopes
   **api** and **write_repository**, an expiry date you will notice. Copy it.
2. **Settings → CI/CD → Variables → Add variable**: key `RENOVATE_TOKEN`, the token as value, **Masked**,
   **Protected** (the schedule runs on master, which is protected), all environments.
3. **Build → Pipeline schedules → New schedule**: description `Renovate`, a weekly time such as
   `0 6 * * 1` in America/Chicago, target branch `master`, variable `RENOVATE` = `true`.
4. **Play** the schedule once and read the `renovate` job's log.

The job does nothing without `RENOVATE_TOKEN`, so steps 2 and 3 can be done in either order. When the token
expires, the job fails with an authentication error: make a new one and replace the variable.

### If the GitLab server is down

The site does not depend on it. To deploy without it, use GitHub's old workflow: push the commit to GitHub,
`gh workflow enable deploy.yml`, `gh workflow run deploy.yml`, and `gh workflow disable deploy.yml` when it
is done. Its secrets are still on GitHub's `production` environment, but nobody updates them there, so check
that none has changed since 2026-12-24.

---

## Part 7: Verification

### Functional checks

**1. Landing page**

Open a browser to `http://<VM_PUBLIC_IP>/`. You should see the NinetyNine landing page. If you get a 502 or connection refused, the container may still be starting — wait 30 seconds and retry.

**2. Google sign-in**

Click "Sign in with Google." You will be redirected to Google's OAuth flow. After authorizing, you should land on the `/register` page (first time) or the home page (subsequent logins). Complete the registration by choosing a display name.

**3. Create a test game**

Navigate to `/games/new`, select a venue and table size, and start a game. Score at least one frame to verify the scoring flow and database write path work end to end.

**4. Health check endpoint**

```bash
curl -v http://<VM_PUBLIC_IP>/healthz
```

Expected: `HTTP/1.1 200 OK`

**5. Container logs**

SSH to the VM and check for errors:

```bash
ssh -i ~/.ssh/ninetynine_deploy azureuser@<VM_PUBLIC_IP>
cd /opt/ninetynine
docker compose logs --tail 50 web
```

Expected: structured JSON log lines, no `ERROR` or `CRITICAL` entries, no MongoDB connection failures.

---

## Part 8: Operations and Troubleshooting

### Looking at, and backing up, the production data

Two owner commands run inside the web container and exit without starting a second
server. Neither changes any data.

```bash
docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --inventory
```

prints every account by kind (seeded tester, mock, self-registered), each game of the
non-mock players (marking the seeder's demo games), venues, communities and matches.

```bash
docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --backup /tmp/nn-backup
```

copies every collection to that directory as `<collection>.bson` (the `mongodump` layout,
loadable with `mongorestore`) plus `manifest.json`. The directory must be new or empty, and it
and its files are created readable by the owner only. The directory is inside the container;
copy it out before the container is replaced by a deploy:

```bash
docker cp ninetynine-web-1:/tmp/nn-backup /opt/ninetynine/backups/$(date -u +%Y%m%dT%H%M%SZ)
```

A backup holds password hashes and email addresses. Keep it off shared machines.

### Removing accounts (`--prune`)

Removes accounts and everything hanging off them: games, matches, friendships, community
memberships, the communities they own, polls, votes, notifications. It is a **dry run
unless `--apply` is given**: without it the command prints exactly what would be removed
and handed over, and changes nothing. Take a `--backup` first.

```bash
docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --prune --remove carey,carey_b --successor Weatherby66 --inherit-from carey
```

| Option | Meaning |
| --- | --- |
| `--prune` | Remove the Development mock roster (`--keep-mock` leaves it). |
| `--remove a,b` | Further accounts to remove. Display names are case-sensitive. |
| `--successor X` | The account that takes over from `--inherit-from`. Must be staying. |
| `--inherit-from Y` | A removed account whose communities, memberships, friendships and venues pass to X. |
| `--clear-games a,b` | Delete the games (and matches) of accounts that stay. |
| `--own-venue "Name"` | Hand a venue to X, whoever owns it now. Repeatable. |
| `--apply` | Make the changes. |

A match is removed whole when any of its players is removed or cleared, with every card in
it. Run it with `Seed__Mode=Beta` on the site, or the Development seed re-creates the mock
roster at the next start.

### Correcting an account (`--edit-player`)

Renames a player or blanks their Fargo rating. A **dry run unless `--apply` is given**. Their email,
password and history are not touched, and they can sign in with either capitalization.

```bash
docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --edit-player george --display-name George --clear-fargo
```

`--email <address>` gives the account a new address, stored as **not verified**, and cancels links sent to the
old one. It is for an account whose address cannot receive mail: once sign-in requires a verified address,
that player can neither verify it nor sign in to change it. They then ask for a link from the sign-in page.
The address is never printed. Anybody else changes their own at Menu → Email.

### Email

**On in production since 2026-12-17**, through Resend, from `noreply@winnerbreaks.com`.

The site sends email through any SMTP provider. Until one is configured it sends nothing, says
so on the pages that would promise an email, and keeps everything in the app.

**What is sent, once it is on**

| Email | To | When |
| --- | --- | --- |
| Verify your address | the address given | registering, or "Send me a verification link" |
| Reset your password | the account's address | the "Forgot password" page |
| Your password was changed | a verified address | after any password change or reset |
| A copy of a notification | a verified address, unless the player turned it off under Menu, Email | friend requests, community invitations, ownership transfers, feedback replies, updates and fixes, and new feedback for a triager |

A notification email says what kind of thing happened, in a fixed sentence, and links to the
app. It never repeats the in-app message, which can contain player-chosen names. Email other than the verification link goes only to a
**verified** address. A player verifies from Menu, Email.

**To turn it on, with Resend**

Any SMTP provider works. Resend is the one chosen: its free plan sends 3,000 a month and 100 a day, and it
can add its own DNS records through Cloudflare.

1. Create an account at <https://resend.com>.
2. Domains, Add domain, `winnerbreaks.com`, then "Sign in to Cloudflare" to add the records. They go on
   `send` and `resend._domainkey`, so the MX and SPF records of the domain itself, which forward its mail, stay
   as they are. Leave receiving and open and click tracking off.
3. In Cloudflare, DNS, add a TXT record named `_dmarc` with the content `v=DMARC1; p=none;`. Without it the
   `*` record answers for that name.
4. In Resend, API Keys, create one with sending access only, for this domain. It is shown once.
5. In GitLab, Settings → CI/CD → Variables, store the key as `SMTP_PASSWORD`: masked, protected, expansion
   off, environment `production`.
6. Add the others the same way, unmasked: `SMTP_HOST` = `smtp.resend.com`, `SMTP_USERNAME` = `resend`,
   `EMAIL_FROM` = `noreply@winnerbreaks.com`.
7. Run a new pipeline on `master`. The deploy writes the values to the VM's `.env`.
8. Check: sign in, Menu, Email, "Send me a verification link".

If nothing arrives, check in GitLab that `SMTP_PASSWORD` is not empty: the deploy leaves an empty one out
without failing.

The GitLab variable `PUBLIC_URL` is the address every link in an email uses. The address in the request is
never used while it is set, so a forged one cannot put a real reset link on somebody else's site.

**What stops abuse**

| Guard | Limit |
| --- | --- |
| Per visitor, at Register, Forgot password and Resend verification | 10 tries in 10 minutes and 30 a day, together |
| Per account, for another link | one a minute. Asking again sends the same link, twice at most, until it is about to run out. The page says the same either way |
| Per day (`Email__MaxPerDay`, 95) | notices may use half, verification four fifths, repeat links nine tenths, and somebody's first password reset all of it |
| Addresses nobody can have (`.local`, `.test`, `example.com`) | skipped, so they cannot bounce |

Resend may pause an account when more than 4% of its mail bounces. A day that hits the limit logs
"The day's limit for ... email has been reached"; use `--reset-password` until it is over.

**What does not change when it is on:** `Auth:RequireEmailVerification` stays off, so nobody
is locked out for having an unverified address. The seeded friends' accounts have
`@example.local` addresses, which cannot receive anything; each needs a real address on their
profile before email reaches them.

The recipient's address is not written to the logs.

### Cameras

Players can show their camera to friends sweating a game. The video goes from the player's browser to Cloudflare
Realtime and from there to each friend; this server only decides who may connect (`Web/Camera/CameraService.cs`).
Without the four variables below there is no camera button anywhere.

In the Cloudflare dashboard, under **Realtime** (activated on the account, usage-billed after 1,000 GB a month):

| GitLab CI/CD variable | Where it comes from | Masked |
| --- | --- | --- |
| `CF_REALTIME_APP_ID` | **Serverless SFU** app: App ID | no |
| `CF_REALTIME_APP_TOKEN` | **Serverless SFU** app: API Token | yes |
| `CF_TURN_KEY_ID` | **TURN Server** app: Turn Token ID | no |
| `CF_TURN_API_TOKEN` | **TURN Server** app: API Token | yes |

Limit all four to the `production` environment, like the other deploy secrets; `scripts/ci/render-env.sh` writes them
to the server's `.env` and `docker-compose.yml` passes them to the app as `Realtime__*`. A new Cloudflare key takes
effect at the next deploy. To stop all video at once, delete the SFU app in Cloudflare.

### Administrators and the accounts page (`/admin`)

An administrator sees every account at `/admin`: display name, when it joined, the last sign-in and
whether its email is verified, with a button that sends an unverified player a new link. It shows no
address and no password. Anybody else gets "page not found".

Administrators are player ids in the GitLab variable `ADMINS`, comma-separated. No page grants it.

```bash
docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --feedback-whoami <name>   # prints the id
```

Add it to `ADMINS` in GitLab (Settings → CI/CD → Variables), then run a new pipeline on `master`.

### Requiring a verified email to sign in

Off unless the GitLab variable `AUTH_REQUIRE_EMAIL_VERIFICATION` is `true`. **Look before turning it
on:** `--inventory` ends its accounts with "IF EMAIL VERIFICATION WERE REQUIRED TO SIGN IN", naming who
would be locked out, and `/admin` shows the same. A player who is locked out asks for a link from the
sign-in page. One whose address cannot receive mail cannot, but is not locked out if the seeder marked it verified:
they change it themselves at Menu → Email ("Change my address"), which verifies the new one.

Set it in GitLab (Settings → CI/CD → Variables), then run a new pipeline on `master`.

### Feedback (`--feedback-*`)

Players flag things from the scoring screen's menu or the Feedback page. Whoever is listed as a
triager sees every item at `/feedback`, replies and decides there. The same can be done from
the VM:

```bash
docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --feedback-list
```

| Command | What it does |
| --- | --- |
| `--feedback-whoami <name>` | Prints a player's id, for the triager setting below. |
| `--feedback-list [--all]` | Open items; `--all` includes closed ones. |
| `--feedback-show <no>` | One item with its conversation. |
| `--feedback-reply <no> "<text>" [--internal]` | Replies to the player; `--internal` writes a note only triagers see. |
| `--feedback-status <no> <Status> [Resolution] [--duplicate-of <no>]` | `New NeedsInfo Accepted Held Resolved Closed`; a resolution is one of `Fixed Answered Duplicate WontDo CannotReproduce`. |

| `--feedback-status <no> Accepted --task "<text>"` | Accepts an item; the task is the work in your own words. |
| `--feedback-draft <no> "<text>"` | Stages a reply that is sent when the item is marked fixed. |
| `--feedback-export` | Lists accepted items and their tasks. Hands nothing over. |
| `--feedback-export <no,no> [--with-snapshot]` | Prints work orders for a coding session. |
| `--feedback-fixed --commit <sha> --numbers <no,no>` | Run by the deploy; works only in the build made from that commit. |
| `--feedback-sweep` | Closes long-resolved items and unanswered questions. Also runs at every start. |

The whole procedure, from accepting an item to the player being told, is in
[feedback-work-orders.md](feedback-work-orders.md).

**Who triages** is the GitLab CI/CD variable `FEEDBACK_TRIAGERS` (Settings → CI/CD →
Variables): one or more player ids, comma-separated. The deploy
writes it to the VM's `.env` and the app reads it as `Feedback__Triagers`. It is a player id,
not a secret. With it unset, feedback is stored but nobody is notified and nobody sees the
queue. Change it and redeploy to change who triages.

Feedback is a shared board: every signed-in player can read every item and its published
replies. Set `Feedback__SharedBoard=false` on the container to make it private to the sender
and the triagers again.

An item flagged as "Score is wrong" or "Something broke" carries a snapshot of the moment (the
game, the frame entry that had not been saved, script errors). Only a triager sees it and it
is deleted after 30 days. Pictures attached to feedback are stored in the `feedback_files`
GridFS bucket, which `--backup` includes.

An item from someone who is not a triager's friend shows as "unknown sender": it raises no
notification and cannot be accepted until a triager releases it on the item's page.

### Resetting a player's password

Until a mail provider is set up the "forgot password" page cannot send a link. A
signed-in player changes their own password under **Menu → Change password**
(`/settings/password`). For a player who cannot sign in, issue a temporary password
from the VM:

```bash
ssh ninetynine-prod
```

```bash
docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --reset-password Weatherby66
```

It accepts a display name or an email address, prints the temporary password once
(it is not logged or stored in clear), clears any lockout, and exits without starting
a second web server. Pass the password to the player and ask them to change it after
signing in.

### Day-to-day commands

All commands assume you are SSH'd into the VM and in `/opt/ninetynine/`.

**View live logs:**

```bash
docker compose logs -f web
```

**Check container status:**

```bash
docker compose ps
```

**Restart the web container (without redeploying):**

```bash
docker compose restart web
```

**Go back to an earlier image without GitLab** (its images are still on the VM until pruned):

```bash
IMAGE_TAG=<full-sha> docker compose up -d
```

### Rollback procedure

1. Find the full commit of the last good deploy under **Operate → Environments → production**, or in
   `/opt/ninetynine/deployed-images` on the VM.
2. In GitLab, **Build → Pipelines → New pipeline** on `master`, with the variable `DEPLOY_SHA` set to it.

That deploys the image recorded for that commit, with today's settings and compose file, and runs the smoke
test. It only works for commits GitLab has deployed, so none before 2026-12-24. The next push to `master`
deploys the newest code again, so revert the bad commit too.

### Disk usage

```bash
# Host disk usage
df -h

# Docker-specific disk usage (images, containers, volumes, build cache)
docker system df
```

**Cleaning up old images:**

```bash
docker image prune -a
```

**Warning**: this deletes all images that are not currently referenced by a running or stopped container. If you have not yet pulled the new image and are still running an older one, `prune -a` will remove other cached images but not the running one. Run this only after confirming the current deployment is healthy, and be aware it will remove the fallback image for rollback — you would need to re-pull it from GHCR if a rollback is needed.

### Atlas metrics

Log in to [cloud.mongodb.com](https://cloud.mongodb.com) and navigate to your cluster → **Metrics** tab. Key metrics to watch:

- **Connections**: should be well under 500 for v1 load
- **Storage**: approaching 512 MB signals you need to upgrade the tier
- **Query executors**: slow queries indicate missing indexes

### Common failure modes

| Symptom | Likely cause | Resolution |
|---|---|---|
| Container starts then immediately exits | Missing or malformed `.env` values | `docker compose logs web` for the error; verify the variables in GitLab; run a new pipeline on `master` |
| `MongoConnectionException` or timeout in logs | VM IP not on Atlas allowlist, or wrong connection string | Verify Atlas Network Access includes the VM's current public IP; re-check `MONGO_CONNECTION_STRING` secret |
| HTTP 502 or 503 on first load after deployment | Container is still starting (ASP.NET cold start) | Wait 15–30 seconds and refresh |
| Google OAuth: "redirect_uri_mismatch" | Redirect URI in Google Console does not match the actual URL | Add `http://<VM_PUBLIC_IP>/signin-google` to the authorized redirect URIs in Google Cloud Console |
| Google OAuth: "This app isn't verified" warning | OAuth consent screen is in **Testing** mode and the signing account is not on the test user list | Add the account to the test user list in Google Cloud Console → OAuth consent screen |
| `smoke-test` says the site runs another commit | The new container did not start | `docker compose ps` and `docker compose logs web` on the VM |

---

## Part 9: Future Hardening

These items are out of scope for v1 but documented here so the upgrade path is clear.

**HTTPS (Cloudflare tunnel)**

The site is <https://winnerbreaks.com>. Cloudflare holds the certificate. The `cloudflared` container
connects out to Cloudflare and visitors arrive through it, so no port needs opening in Azure. Setup steps:
[https-setup.md](https-setup.md).

- `cloudflared` runs only when `.env` has the `CLOUDFLARE_TUNNEL_TOKEN` that the deploy writes.
- Routes are set in Cloudflare: the main name goes to `http://web:8080`, `www` to `http://caddy:80`, which
  redirects to the main name.
- The GitLab variable `PUBLIC_URL` is the whole address. The smoke test and emails use it; unset, the
  smoke test uses the server's IP address.
- `caddy` answers on port 80 and sends the bare address to the name (`Caddyfile`, which also says how to
  serve the site there again if Cloudflare is ever down).
- `ASPNETCORE_FORWARDEDHEADERS_ENABLED` makes the app believe the proxy about the scheme. That is safe
  only while the app's own port is not published.
- All traffic is readable by Cloudflare, which decrypts and re-encrypts it.
- If it fails: `docker compose logs cloudflared`.
- Before enabling Google sign-in, use the `https://` redirect URI.

**Application Insights integration**

Add the `Microsoft.ApplicationInsights.AspNetCore` NuGet package, provision an Application Insights resource in Azure, and configure the instrumentation key as an environment variable. This enables request tracing, exception tracking, and live metrics dashboards without changing the application's core logging approach.

**Automated MongoDB backups**

Atlas M0 provides on-demand snapshots in the Atlas UI. For automated backups, either upgrade to a paid tier (Atlas Continuous Cloud Backup) or configure a nightly cron job on the VM:

```bash
# Rough example — customize connection string and destination
mongodump --uri="$MONGO_CONNECTION_STRING" --archive | gzip > /opt/ninetynine/backups/$(date +%Y%m%d).gz
```

A more robust solution would ship the backup to Azure Blob Storage.

**Azure Key Vault for secrets**

Replace the `.env` file approach with Key Vault references. The VM would need a system-assigned managed identity, and the ASP.NET application would use the `Azure.Extensions.AspNetCore.Configuration.Secrets` package to pull secrets at startup. This eliminates plaintext secrets on disk.

**Blue/green or canary deployment**

Run two compose stacks (`web-blue`, `web-green`) behind a lightweight reverse proxy (Caddy or nginx). The deploy workflow switches traffic after the new version passes health checks, enabling zero-downtime deployments and instant rollback.

**OpenTelemetry observability**

Add an OpenTelemetry collector sidecar to the compose stack. The application emits traces and metrics via the OTLP protocol; the collector forwards to Azure Monitor, Grafana Cloud, or another backend. This replaces ad hoc `docker logs` tailing with structured observability.

**Rate limiting hardening**

The application already implements ASP.NET rate limiting middleware on `/login` and `/register`. A reverse proxy (Caddy/nginx) can enforce broader per-IP rate limits earlier in the request pipeline, before traffic reaches the application layer.

---

## Appendix A: Full Architecture Diagram

```
  ┌──────────────────────────────────────────────────────────────────┐
  │  Developer workstation                                            │
  │  git push → master                                               │
  └───────────────────────────┬──────────────────────────────────────┘
                              │
                              ▼
  ┌──────────────────────────────────────────────────────────────────┐
  │  GitLab (git.clusterone.net)                                     │
  │                                                                  │
  │  .gitlab-ci.yml                                                  │
  │    1. build-test, lint                                           │
  │    2. publish-image → GitLab registry                            │
  │    3. deploy: stream the image over SSH, compose up              │
  │    4. smoke-test /healthz and /version, mark-feedback-fixed      │
  └───────────────────┬──────────────────────────────────────────────┘
                      │ SSH (port 22, AZURE_VM_SSH_KEY_B64)
                      ▼
  ┌──────────────────────────────────────────────────────────────────┐
  │  Azure — rg-ninetynine-prod-eastus                               │
  │                                                                  │
  │  ┌────────────────────────────────────────────────────────────┐  │
  │  │  vm-ninetynine-prod  (Standard_B2s, Ubuntu 22.04 LTS)      │  │
  │  │                                                            │  │
  │  │  NSG: allow 22 (operator IP), allow 80 (0.0.0.0/0)        │  │
  │  │                                                            │  │
  │  │  /opt/ninetynine/                                          │  │
  │  │    docker-compose.yml                                      │  │
  │  │    .env  (written by deploy workflow)                      │  │
  │  │                                                            │  │
  │  │  ┌──────────────────────────────────────┐                 │  │
  │  │  │  Docker: web                         │                 │  │
  │  │  │  NinetyNine.Web (Blazor Server)       │                 │  │
  │  │  │  port 80 → 8080                      │                 │  │
  │  │  └──────────────────┬───────────────────┘                 │  │
  │  └─────────────────────┼──────────────────────────────────────┘  │
  └────────────────────────┼─────────────────────────────────────────┘
                           │
          ┌────────────────┼────────────────┐
          │                │                │
          ▼                ▼                ▼
  ┌──────────────┐  ┌──────────────┐  ┌──────────────────┐
  │  Browser     │  │  MongoDB     │  │  Google OAuth    │
  │              │  │  Atlas M0    │  │  accounts.google │
  │  HTTP :80    │  │  (TLS/SRV)   │  │  .com            │
  │  /signin-    │  │  NinetyNine  │  │                  │
  │  google      │  │  database    │  │  redirect back   │
  │  callback    │  │              │  │  to /signin-     │
  └──────────────┘  └──────────────┘  │  google          │
                                      └──────────────────┘
```

---

## Appendix B: Cost Estimate

Prices are approximate as of April 2026. Azure pricing varies by region and changes over time. Verify current prices at [azure.microsoft.com/en-us/pricing/calculator](https://azure.microsoft.com/en-us/pricing/calculator) before committing.

| Resource | Tier | Approx. monthly cost |
|---|---|---|
| Azure Standard_B2s VM (East US) | Pay-as-you-go | ~$30/mo |
| Azure Standard Static Public IP | Standard SKU | ~$4/mo |
| Azure Standard SSD OS disk (30 GB) | Included with VM | $0 (included) |
| MongoDB Atlas cluster | M0 free tier | $0/mo |
| GitLab, its registry and runners | Self-hosted | $0/mo |

**Total: approximately $34/mo** for a fully functioning development/personal deployment.

**Upgrade paths and their costs**:

| Upgrade | Cost impact |
|---|---|
| Larger VM (Standard_B4ms: 4 vCPU, 16 GiB) | ~$72/mo |
| MongoDB Atlas M2 (2 GB storage, dedicated) | +$9/mo |
| MongoDB Atlas M5 (5 GB storage, dedicated) | +$25/mo |
| Static IP → Azure DDoS Basic | No cost (included) |
| Azure Bastion for SSH (instead of open port 22) | +$140/mo — not recommended for this scale |
| Custom domain (varies by registrar) | ~$10–15/yr |

---

## Appendix C: Manual Provisioning Reference

The Quick Start (Automated) section is the primary deployment path. This appendix preserves the original manual `az` and SSH walkthrough for use as a fallback, for debugging the automated path step-by-step, or for understanding what `infra/main.bicep` and `infra/cloud-init.yaml` are doing under the hood.

The end state produced by these manual steps is identical to running `./scripts/provision-azure.sh`.

### C.1 Provision the Azure VM (manual)

#### Resource group and naming

Create a dedicated resource group. Suggested naming convention:

```
rg-ninetynine-prod-<region-shortcode>
```

Examples: `rg-ninetynine-prod-eastus`, `rg-ninetynine-prod-westeurope`

Choose a region near your expected users. The VM and MongoDB Atlas cluster should be in the same or adjacent regions to minimize round-trip latency.

#### Public IP: static vs. dynamic

Azure assigns a dynamic public IP by default. This is acceptable for initial deployment, but the IP will change if you deallocate (stop) the VM. A static IP costs a small additional amount (~$3–4/mo) but avoids having to update the GitLab variables and MongoDB Atlas allowlist after a VM restart.

**Recommendation**: allocate a static IP from the start (`--public-ip-sku Standard` with `--public-ip-address-allocation Static`). The cost is minor relative to debugging a broken deployment after an accidental deallocation.

#### Azure CLI: step-by-step

Install the Azure CLI from [https://learn.microsoft.com/en-us/cli/azure/install-azure-cli](https://learn.microsoft.com/en-us/cli/azure/install-azure-cli) if you do not already have it, then log in:

```bash
az login
```

Set your default subscription if you have more than one:

```bash
az account set --subscription "<your-subscription-name-or-id>"
```

**Step 1 — Create the resource group:**

```bash
az group create \
  --name rg-ninetynine-prod-eastus \
  --location eastus
```

- `--name`: the resource group name (follow the convention above)
- `--location`: Azure region identifier; run `az account list-locations -o table` for the full list

**Step 2 — Create the VM:**

```bash
az vm create \
  --resource-group rg-ninetynine-prod-eastus \
  --name vm-ninetynine-prod \
  --image Ubuntu2204 \
  --size Standard_B2s \
  --admin-username azureuser \
  --ssh-key-values ~/.ssh/ninetynine_deploy.pub \
  --public-ip-sku Standard \
  --public-ip-address-allocation Static \
  --public-ip-address pip-ninetynine-prod \
  --nsg nsg-ninetynine-prod \
  --output table
```

Flag explanations:

| Flag | Purpose |
|---|---|
| `--image Ubuntu2204` | Ubuntu 22.04 LTS — current stable LTS, supported until 2027 |
| `--size Standard_B2s` | 2 vCPU, 4 GiB RAM; burstable B-series handles low/medium traffic without wasted spend |
| `--admin-username azureuser` | The login user on the VM; avoid `root` |
| `--ssh-key-values` | Your public key — Azure injects it into `~/.ssh/authorized_keys` |
| `--public-ip-sku Standard` | Required for static allocation |
| `--public-ip-address-allocation Static` | IP will not change on deallocation |
| `--public-ip-address pip-ninetynine-prod` | Names the public IP resource for easy reference |
| `--nsg nsg-ninetynine-prod` | Creates a new Network Security Group attached to the NIC |

**Step 3 — Open inbound ports:**

The VM creation above creates an NSG but does not open any ports. Add the required rules:

```bash
# SSH — restricted to your operator IP only
az network nsg rule create \
  --resource-group rg-ninetynine-prod-eastus \
  --nsg-name nsg-ninetynine-prod \
  --name allow-ssh \
  --protocol Tcp \
  --direction Inbound \
  --priority 100 \
  --source-address-prefixes "<your-operator-ip>/32" \
  --destination-port-ranges 22 \
  --access Allow

# HTTP — open to the internet
az network nsg rule create \
  --resource-group rg-ninetynine-prod-eastus \
  --nsg-name nsg-ninetynine-prod \
  --name allow-http \
  --protocol Tcp \
  --direction Inbound \
  --priority 110 \
  --source-address-prefixes "*" \
  --destination-port-ranges 80 \
  --access Allow
```

Replace `<your-operator-ip>` with your current public IP. You can find it with `curl -s ifconfig.me`.

**Step 4 — Record the VM's public IP:**

```bash
az network public-ip show \
  --resource-group rg-ninetynine-prod-eastus \
  --name pip-ninetynine-prod \
  --query ipAddress \
  --output tsv
```

Save this IP. You will need it for MongoDB Atlas allowlisting and `AZURE_VM_HOST` in GitLab.

#### Alternative: Azure Portal walkthrough

If you prefer the portal:

1. Navigate to **Virtual Machines** → **Create** → **Azure virtual machine**
2. Resource group: create new, use the naming convention above
3. VM name: `vm-ninetynine-prod`
4. Region: your target region
5. Image: **Ubuntu Server 22.04 LTS**
6. Size: **Standard_B2s** (search "B2s" in the size picker)
7. Authentication type: **SSH public key** — paste the contents of `~/.ssh/ninetynine_deploy.pub`
8. Inbound port rules: select **SSH (22)** for now; you will restrict the source IP and add port 80 after creation
9. On the **Networking** tab: create a new NSG, set the public IP to **Static**
10. Review + Create, then post-creation go to the NSG to add the HTTP rule and restrict SSH to your IP

### C.2 VM Initial Setup (manual)

SSH into the VM using the IP you recorded above:

```bash
ssh -i ~/.ssh/ninetynine_deploy azureuser@<VM_PUBLIC_IP>
```

#### Update packages

```bash
sudo apt update && sudo apt upgrade -y
```

This may take a few minutes on a fresh VM. Reboot if the upgrade includes a kernel update:

```bash
sudo reboot
```

Reconnect via SSH after the reboot.

#### Install Docker Engine

Use the official Docker repository, not the Ubuntu snap or the default apt package (which is typically outdated):

```bash
# Remove any old versions
sudo apt remove -y docker docker-engine docker.io containerd runc 2>/dev/null || true

# Install prerequisites
sudo apt install -y ca-certificates curl gnupg lsb-release

# Add Docker's GPG key
sudo install -m 0755 -d /etc/apt/keyrings
curl -fsSL https://download.docker.com/linux/ubuntu/gpg \
  | sudo gpg --dearmor -o /etc/apt/keyrings/docker.gpg
sudo chmod a+r /etc/apt/keyrings/docker.gpg

# Add the repository
echo \
  "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.gpg] \
  https://download.docker.com/linux/ubuntu \
  $(lsb_release -cs) stable" \
  | sudo tee /etc/apt/sources.list.d/docker.list > /dev/null

# Install Docker Engine and the Compose v2 plugin
sudo apt update
sudo apt install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
```

#### Add the deploy user to the docker group

```bash
sudo usermod -aG docker azureuser
```

Log out and back in for the group change to take effect:

```bash
exit
# reconnect
ssh -i ~/.ssh/ninetynine_deploy azureuser@<VM_PUBLIC_IP>
```

#### Verify Docker is working

```bash
docker run hello-world
docker compose version
```

Both commands should succeed without `sudo`. If `hello-world` fails with a permission denied error, the group change has not taken effect yet — log out and reconnect.

#### Create the application directory

```bash
sudo mkdir -p /opt/ninetynine
sudo chown azureuser:azureuser /opt/ninetynine
```

The deploy job writes `docker-compose.yml`, `Caddyfile` and `.env` into this directory on each deployment.

#### Log rotation

Log rotation is already configured in `docker-compose.yml` via the `json-file` driver with `max-size: 10m` and `max-file: 5`. No additional host-level configuration is required — Docker handles rotation automatically at 10 MB per file, keeping a maximum of 5 rotated files (50 MB total per service).

#### Optional: unattended security upgrades

Enable automatic security patches to reduce the maintenance burden:

```bash
sudo apt install -y unattended-upgrades
sudo dpkg-reconfigure --priority=low unattended-upgrades
```

Accept the default (enable automatic updates).

#### Optional: fail2ban for SSH protection

```bash
sudo apt install -y fail2ban
sudo systemctl enable fail2ban
sudo systemctl start fail2ban
```

The default configuration bans IPs after 5 failed SSH login attempts. This complements the NSG rule restricting SSH to your operator IP.

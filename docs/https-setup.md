# Setting up winnerbreaks.com through Cloudflare

About 15 minutes of clicking, then a wait while the domain moves. No Azure needed. Button names are from
Cloudflare's and Porkbun's help pages and may have moved a little.

**The wait:** often under an hour, but Cloudflare says it can take up to 24. The current site keeps
working the whole time.

## 1. Add the domain to Cloudflare

1. Create a free account at <https://dash.cloudflare.com/sign-up>, or sign in if you have one.
2. Go to **Domains**, then **Onboard a domain**.
3. Enter `winnerbreaks.com` and click **Continue**. Let it scan for records if it offers.
4. Choose the **Free** plan.
5. On the list of DNS records, delete both **A** records pointing at `20.97.231.155` (the main name and
   `www`). Step 4 replaces them. If it won't go on without a record, keep them and delete them later.
6. Cloudflare shows you **two nameservers**, something like `xxx.ns.cloudflare.com`. Keep that page open.

## 2. Change the nameservers at Porkbun

1. At Porkbun, open **ACCOUNT**, then **Domain Management**.
2. Open **Details** for `winnerbreaks.com`.
3. If **DNSSEC** is on, turn it off first. On a brand-new domain it should already be off.
4. Click the edit icon next to **Nameservers**.
5. Delete everything in the box and paste Cloudflare's two nameservers, one per line.
6. Click **Save Nameservers**, then **Submit** to confirm.

Go back to Cloudflare and tell it you're done. It emails you when the domain is **Active**. You can do
step 3 while you wait. If step 4 doesn't offer the domain yet, come back to it once it's active.

## 3. Create the tunnel

1. In Cloudflare, go to **Networking**, then **Tunnels**, then **Create a tunnel**.
2. Name it `ninetynine`.
3. For the environment, choose **Docker**. **Don't run the command it shows.** You only need the long code
   at the end, after `--token`. It starts with `ey`.
4. Run this in a terminal, paste that code when it asks, and press Enter:

```bash
gh secret set CLOUDFLARE_TUNNEL_TOKEN --env production --repo CareyCilyok/NinetyNine
```

**That code is a password for the tunnel.** Don't paste it into our chat, an email or a file.

The tunnel will show as not connected until I deploy. That's expected.

## 4. Say where the tunnel goes

Open the tunnel, go to the **Routes** tab, click **Add route**, then **Published application**. Add two:

| Subdomain | Domain | Path | Service URL |
| --- | --- | --- | --- |
| *leave blank* | `winnerbreaks.com` | *leave blank* | `http://web:8080` |
| `www` | `winnerbreaks.com` | *leave blank* | `http://caddy:80` |

If it says a DNS record already exists, delete the old **A** record for that name under **DNS**, then try
again.

## 5. Always use HTTPS

Open `winnerbreaks.com` in Cloudflare, then **SSL/TLS**, then **Edge Certificates**, and turn on
**Always Use HTTPS**.

## 6. Tell me it's done

Tell me once the code is saved (step 3) and the routes are added (step 4). I'll deploy, then check the
site from outside: the certificate, signing in, and live scoring. You and George will need to sign in
again at <https://winnerbreaks.com>.

# How winnerbreaks.com is set up

Done on 2026-12-16. This is the record, and how to do it again.

| Where | What |
| --- | --- |
| Porkbun | Owns `winnerbreaks.com`. Nameservers: `clarissa.ns.cloudflare.com` and `jihoon.ns.cloudflare.com` |
| Cloudflare, Free plan | DNS, the certificate, **Always Use HTTPS**, and the tunnel `ninetynine` |
| Tunnel routes | `winnerbreaks.com` to `http://web:8080`; `www.winnerbreaks.com` to `http://caddy:80` |
| DNS records | The main name and `www` are both CNAMEs to `<tunnel id>.cfargotunnel.com`, proxied |
| GitHub, `production` environment | Secret `CLOUDFLARE_TUNNEL_TOKEN` |
| GitHub, repository | Variable `PUBLIC_URL` = `https://winnerbreaks.com` |

## Replacing the tunnel's token

The token is a password for the tunnel. Never put it in a file, an email or a chat. To fetch it and save
it without ever seeing it, with `cloudflared` installed:

```bash
cloudflared tunnel login
```

```bash
cloudflared tunnel token ninetynine | gh secret set CLOUDFLARE_TUNNEL_TOKEN --env production --repo CareyCilyok/NinetyNine
```

Then run the Deploy workflow again, and delete `~/.cloudflared/cert.pem`.

## If the site stops answering

1. `docker compose logs cloudflared` on the server. It should say "Registered tunnel connection".
2. The server's own address, `http://20.97.231.155`, redirects to the name. `Caddyfile` says how to serve
   the site there directly while Cloudflare is unavailable.

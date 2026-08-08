# Publishing AgilePlanner through a Cloudflare Tunnel

`cloudflared` dials **out** to Cloudflare and requests arrive back down that connection. The
host needs no port forwarding, no public IP and no inbound firewall rule, and Cloudflare
provides the certificate — so Caddy stops terminating TLS and just serves plain HTTP on the
private hop.

## Install

```bash
./install.sh \
  --public-url https://agp.example.com \
  --companion-routing host --companion-domain example.com \
  --with all --tunnel
```

Three flags do the work:

| Flag | Why |
| --- | --- |
| `--public-url` | The origin **users** reach. Everything advertised — Keycloak's issuer, the SPA's login URL, every OAuth redirect URI — is built from it. Caddy keeps serving plain `http` locally. Without this the deployment advertises `http://` URLs that a browser on an `https://` page refuses to use. |
| `--companion-routing host` | A tunnel routes on the **Host header**, not the port. This gives each companion its own hostname instead of its own port. |
| `--companion-domain` | The zone those hostnames sit under. Defaults to the public host with its first label dropped, so `agp.example.com` puts the companions *beside* the app at `git.example.com` — see the certificate note below for why that matters. |

### Keep the hostnames one level deep

Cloudflare's free **Universal SSL certificate covers `example.com` and `*.example.com` — and nothing deeper.** A hostname like `wiki.agp.example.com` is two levels below the registrable domain, so Cloudflare has no certificate to present and the browser fails the handshake with **`ERR_SSL_VERSION_OR_CIPHER_MISMATCH`** before the request goes anywhere near the tunnel.

It is a confusing failure because everything else looks right: DNS resolves, the tunnel is healthy, the route is configured, and the origin is never contacted. If you see that error, check the depth of the hostname first.

So `git.example.com`, not `git.agp.example.com`. The default does this for you. If you genuinely need the deeper form, it takes Advanced Certificate Manager or Cloudflare for SaaS; the installer warns when the hostnames it is about to write are too deep for the free certificate.

`--tunnel` adds the `cloudflared` container and prompts for the connector token from **Zero
Trust → Networks → Tunnels**. The token goes into `.env`, which is mode `600` and git-ignored.

## Ingress mapping

Every hostname points at the **same origin**. Caddy is already routing on the Host header, so
it sorts them out — there is no per-service origin to keep in step.

| Public hostname | Service |
| --- | --- |
| `agp.example.com` | `http://caddy:80` |
| `git.example.com` | `http://caddy:80` |
| `wiki.example.com` | `http://caddy:80` |
| `ci.example.com` | `http://caddy:80` |
| `chat.example.com` | `http://caddy:80` |

Cloudflare creates the DNS records for you as you add each hostname. `cloudflared` is on the
compose network, so `caddy` resolves by service name — nothing has to be published on the host
for the tunnel to work.

If you prefer a locally-managed tunnel over the dashboard, the same mapping as `config.yml`:

```yaml
tunnel: <tunnel-uuid>
credentials-file: /etc/cloudflared/<tunnel-uuid>.json
ingress:
  - hostname: agp.example.com
    service: http://caddy:80
  - hostname: git.example.com
    service: http://caddy:80
  - hostname: wiki.example.com
    service: http://caddy:80
  - hostname: ci.example.com
    service: http://caddy:80
  - hostname: chat.example.com
    service: http://caddy:80
  - service: http_status:404
```

Mount it and the credentials JSON into the container and drop `TUNNEL_TOKEN`.

## Closing the host ports

With a tunnel, nothing needs to listen on the machine's interfaces. The port mappings are
still there because the default deployment needs them; delete the `ports:` blocks from
`compose.yaml` (caddy) and from each `compose.<name>.yaml` to close them. Two caveats:

- Keep `compose.gitea.yaml`'s SSH mapping if you want git over SSH — see below.
- With no published ports you lose direct access for debugging, which is exactly when you
  want it. Consider binding to loopback (`"127.0.0.1:80:80"`) instead of removing them.

## What a tunnel changes about behaviour

**Uploads are capped.** Cloudflare limits request bodies to 100 MB on Free and Pro. That
applies to `git push` over HTTPS, Wiki.js and Mattermost attachments, and test-plan step
images. A large first push fails; there is no way around it while the traffic is proxied.

**Git over SSH does not traverse the tunnel.** Cloudflare can carry arbitrary TCP, but only
with `cloudflared access` running on every client — not a plain `git clone ssh://`. HTTPS
clone works (subject to the cap above). If you want working SSH, set `GITEA_SSH_DOMAIN` in
`.env` to a directly reachable name or IP and keep port `2222` published; Gitea then advertises
clone URLs that bypass Cloudflare entirely.

**Responses have 100 seconds to start.** Past that Cloudflare returns a 524. Mattermost's
WebSocket is exempt, but Jenkins' progressive console log is HTTP long-polling and can hit it
on a quiet build.

**Keycloak depends on `X-Forwarded-Proto`.** `cloudflared` sends it and `KC_PROXY_HEADERS:
xforwarded` is already set, which is what keeps the issuer on `https` and satisfies the realm's
`sslRequired`. Don't remove either.

## Cloudflare Access

Worth putting in front of the Keycloak console and Jenkins for defence in depth. Do **not**
put it in front of the app's own hostname: the SPA's XHR calls would be bounced to an Access
login page and fail as opaque errors.

Note that Access only covers the browser path. Every server-to-server call in this deployment
— the API to each companion, Keycloak token and JWKS fetches, Jenkins checking out from Gitea
— goes over the compose network and never touches Cloudflare, so an Access policy neither
protects nor breaks them.

## Sanity check

```bash
cd deploy
docker compose logs -f cloudflared          # four connections registered = healthy
curl -sI https://agp.example.com | head -1
curl -s https://agp.example.com/auth/realms/agileplanner/.well-known/openid-configuration \
  | grep -o '"issuer":"[^"]*"'
```

The issuer must read `https://agp.example.com/auth/realms/agileplanner`. If it says `http`,
`--public-url` was omitted — fix `PUBLIC_URL` in `.env` and restart.

Note that `curl` and a browser can disagree here, and the browser is the one that matters. The
SPA is an installable PWA, and its service worker only registers in a **secure context** — so
it is absent over a self-signed certificate and present once Cloudflare provides a real one.
A path on the app's origin that is not the SPA has to be excluded from the service worker's
navigation fallback or it gets answered from cache and never reaches the server: the address
bar changes, the app stays on screen, and `curl` shows nothing wrong. `/api` and `/auth` are
excluded (`vite.config.ts`, `navigateFallbackDenylist`). Anything else added under the app's
origin needs the same treatment.

After upgrading, the running app offers its own "update available" prompt — accept it, or
close every tab on the origin, before expecting a service-worker change to take effect.

## Forwarded headers

`--public-url` also tells Caddy to trust the `X-Forwarded-*` headers arriving from the tunnel
(`trusted_proxies static private_ranges`, set in `.env` as `CADDY_TRUSTED_PROXIES`). Without it
Caddy reports its own listener's scheme — plain `http` on the private hop — and every upstream
is told the request arrived over HTTP.

Most services survive that, because they build their URLs from an absolute setting: Keycloak
from `KC_HOSTNAME`, Gitea from `ROOT_URL`, oauth2-proxy from its explicit redirect URL.
**Mattermost does not.** It takes the authorization request's `redirect_uri` from its configured
SiteURL (`https`) but the token request's from the incoming request's scheme (`http`), and
Keycloak rejects the mismatch:

```
invalid_grant: Incorrect redirect_uri
```

which surfaces in the browser as Mattermost's own **"Bad response from token request."** Nothing
is wrong with the client secret, the realm, or the tunnel — only with what Caddy said about the
scheme. If you ever see that error, check `CADDY_TRUSTED_PROXIES` is set before anything else.

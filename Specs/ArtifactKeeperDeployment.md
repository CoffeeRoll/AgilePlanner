# ArtifactKeeper in the deployment bundle

> **Status:** Implemented - In AgilePlanner.Deployments.

> **Historical note.** The `deploy/` directory referenced below no longer exists. The compose bundle moved to
> the `AgilePlanner.Deployments` repository and Kubernetes is covered by
> `ChartDeployment.md`.

## Status

**Implemented**, in `AgilePlanner.Deployments/`, except where "Open questions" says otherwise. What
has NOT been done is run it: this needs a Linux host with Docker, and everything below was verified
by rendering (`docker compose config` over the full companion set), syntax-checking and reading -
not by installing.

| Piece | Where |
|---|---|
| The bundle | `AgilePlanner.Deployments/` (copied from `AgilePlanner/deploy` at `3dcc455`) |
| The registry | `compose.artifactkeeper.yaml` |
| Routing, and the catalog | `caddy/artifactkeeper.caddy` |
| Repository creation | `companions/artifactkeeper-setup.sh` |
| Publishing packages | `companions/artifactkeeper-seed.sh`, `plugins/README.md` |
| Installer wiring | `install.sh` |
| Removing it again | `uninstall.sh` |
| The realm client | `AgilePlanner.IdentityProvisioner` (core) - see below |

Four things came out differently from the design; each is recorded where it belongs and summarised
in "What changed while building it".

It extends [Deployments.md](Deployments.md) (option 1, the Compose installer) and depends on
[PluginInstallation.md](PluginInstallation.md) for what a catalog is and what a feed is.

Everything stated about ArtifactKeeper itself comes from its own documentation
(`artifactkeeper.com/docs`), read at design time and cited inline. Where the docs disagree with
themselves, or say nothing, that is called out rather than smoothed over - the failure mode for a
compose file written from documentation is that it looks right and does not start.

## Why

A deployment can install plugins today only if somebody else is already hosting them. The API side
is finished - `Plugins__Feed`, `Plugins__Catalogs__0` and the `/plugins` volume are wired, the
installer verifies integrity, the catalog reader tolerates a bad catalog, and the restart-to-apply
button works. A fresh install points at nothing, so Browse plugins is empty and every path from
there ends in "configure a catalog".

The development instance solves this with a machine on the LAN (`192.168.0.194:30080`, whose address
is committed in `AgilePlanner.Plugins/nuget.config`, `.npmrc` and the AppHost's `plugin-feed`
parameter). That is fine for one desk and no good to anyone else. **What is missing from the product
is not the ability to install a plugin; it is somewhere to install one from.**

So: deploy a fresh ArtifactKeeper as part of the stack, on the same Postgres and the same Keycloak
realm as everything else, publish the first-party plugins into it, and point the API at it.

## What exists today

The chain from a built plugin to a running one, and who owns each link:

| Link | Produced by | Lands in |
|---|---|---|
| `*.nupkg` per plugin | `AgilePlanner.Plugins/scripts/pack-plugins.mjs` | `AgilePlanner.Plugins/artifacts/` |
| `catalog.json` | `AgilePlanner.Plugins/tools/CatalogGenerator` (reads those packages) | `AgilePlanner.Plugins/catalog/` |
| Hosting the packages | *nothing in this repository* | a NuGet v3 feed |
| Hosting the catalog | *nothing in this repository* | any HTTP URL |
| Fetch, verify, install | `ApiService/Resources/PluginInstaller.cs` | `Plugins__Directory` (`/plugins`) |
| Apply | restart (`Plugins__RestartSupervised: "true"`) | the running API |

The two middle rows are the gap, and they are deployment concerns rather than code ones. Note the
asymmetry the installer already enforces: **a catalog says what exists, a feed provides the bytes.**
Configure one without the other and the UI truthfully lists plugins it then refuses to install,
which is how this presented the last time it was got wrong.

`deploy/compose.yaml` already passes both through, and nothing sets them:

```yaml
Plugins__Feed: ${AGP_PLUGIN_FEED:-}
Plugins__Catalogs__0: ${AGP_PLUGIN_CATALOG:-}
```

## The new directory, and the old one

> **Retired (August 2026): `AgilePlanner/deploy/` has been deleted.** The freeze below was always
> meant to end this way, and the retirement note in this section called it "a separate change that
> needs its own decision". That decision: the Helm chart works, nothing is released yet, so there is
> no migration to support. The README's install instructions now point at the
> `AgilePlanner.Deployments` repository, which is the bundle. Everything below is the record of how
> the split was made, not a description of two live copies.

`AgilePlanner.Deployments/` is the bundle from here on. `AgilePlanner/deploy/` is **frozen**: it
works today, it stays working, and it is retired once the new one has replaced it in practice.

That makes this a migration with two live copies for a while, not a permanent fork, and the rules
follow from which of those two it is:

| | Frozen copy (`AgilePlanner/deploy`) | New bundle (`AgilePlanner.Deployments`) |
|---|---|---|
| Changes | Security and "it is broken" only | All new work |
| ArtifactKeeper | Never | Here |
| Retired when | The new bundle has done a clean install of the full stack, including companions, on a fresh host - and the README, `Deployments.md` and the `curl \| bash` line point at it | - |

Two things keep the double copy honest while it lasts:

1. **The copied files say where they came from** - one header line naming the origin and the commit.
   Without it, the first person to fix a bug in one has no way to know the other exists.
2. **`AgilePlanner/deploy/README.md`** (new, one paragraph) says a newer bundle exists, where it is,
   and that this copy is frozen. A frozen directory that does not say so is one somebody will
   improve by accident.

Retirement is a separate change and needs its own decision: `git clone && ./deploy/install.sh` is
what the README and `Deployments.md` currently tell people to run, so deleting the directory
breaks a documented path. Which is exactly why it is not deleted in this pass.

### What gets copied

Everything under `AgilePlanner/deploy`, unchanged in behaviour:

```
compose.yaml  compose.gitea.yaml  compose.wikijs.yaml  compose.jenkins.yaml
compose.mattermost.yaml  compose.cloudflared.yaml
Caddyfile  caddy/{00-none,gitea,jenkins,mattermost,wikijs}.caddy
companions/{README.md,gitea-oidc-setup.sh,wikijs-oidc-setup.sh,wikijs-setup.sh}
create-db.sh  init-keycloak-db.sh  install.sh  cloudflared.md  .gitignore
```

`.gitignore` matters and should be copied first: it is the one line keeping a generated `.env` -
which holds every password the installer creates - out of version control.

## ArtifactKeeper, as this stack will run it

The vendor's reference stack is five containers: backend, web UI, its own Caddy, its own Postgres,
and OpenSearch. **Three of those are already in this bundle or unnecessary**, which is most of the
integration work:

| Their stack | Here | Why |
|---|---|---|
| `postgres:16-alpine` | the bundle's Postgres | `DATABASE_URL` takes any external Postgres. One database server, one backup story |
| `caddy:2-alpine` on 30080/30443 | the bundle's Caddy | One hostname, one certificate, one place site addresses live |
| `opensearchproject/opensearch` | **not deployed** | `OPENSEARCH_URL` unset falls back to Postgres full-text. A JVM for typeahead over a handful of plugin packages is not a trade worth making |
| `artifact-keeper-backend` | deployed | |
| `artifact-keeper-web` | deployed | |

Images: `ghcr.io/artifact-keeper/artifact-keeper-backend` and `-web` (Docker Hub mirrors exist as
`artifactkeeper/backend` and `artifactkeeper/web`). Unlike the Gitea and Mattermost companions,
these are upstream images with nothing built here, so no `AGP_COMPANION_PREFIX` and no image build.

### Configuration

Set by `compose.artifactkeeper.yaml`, values generated into `.env` by `install.sh`:

| Variable | Value | Why |
|---|---|---|
| `DATABASE_URL` | `postgres://${POSTGRES_USER}:${POSTGRES_PASSWORD}@postgres:5432/artifactkeeperdb` | Shared server, own database - the Gitea pattern |
| `JWT_SECRET` | generated, 64 bytes | Required. Their docs say `openssl rand -base64 64`; `install.sh`'s `secret()` produces 24 characters and needs a longer variant here |
| `ADMIN_PASSWORD` | generated | Optional upstream: unset writes a random one to `{STORAGE_PATH}/admin.password` inside the container, where nobody will look. Setting it puts the credential in `.env` with the others and lets the installer print it once |
| `AK_EXTERNAL_URL` | the public URL | Absolute OIDC/SAML callback URLs, built from configuration rather than from a request header. A browser is redirected there, so it cannot follow the request |
| `BASE_URL` | **unset** | Deliberately, so the NuGet index's absolute URLs follow the request and the API can stay inside the Docker network - see "The feed URL the API is given". Set it only if callbacks turn out to need it too |
| `STORAGE_PATH` | pinned explicitly | Their two pages disagree (`/data/storage/` vs `/var/lib/artifact-keeper/artifacts`). Pin it and mount the named volume there rather than trusting the default |
| `OPENSEARCH_URL` | unset | See above |
| `AK_GUEST_ACCESS_ENABLED` | `true` (the default) | Anonymous read is what the committed `nuget.config` and `.npmrc` already assume: "read anonymously, so no credential belongs here" |
| `REQUIRE_HTTPS` | `false` | Caddy terminates TLS; the private hop is plain HTTP, exactly like every other companion |
| `PLUGINS_ENABLED` | unset | **Unrelated to AgilePlanner plugins.** This is ArtifactKeeper's own WASM extension system. The name collision is going to confuse somebody; a comment in the compose file is cheaper than the confusion |

### Keycloak

ArtifactKeeper supports OIDC, so it joins the realm like the other four companions:

```
OIDC_ISSUER, OIDC_CLIENT_ID, OIDC_CLIENT_SECRET, OIDC_REDIRECT_URI
OIDC_SCOPES=openid,email,profile
OIDC_USERNAME_CLAIM=preferred_username   OIDC_EMAIL_CLAIM=email
OIDC_NAME_CLAIM=name                     OIDC_GROUPS_CLAIM=groups
OIDC_AUTO_CREATE_USERS=true              OIDC_PKCE_ENABLED=true
```

The client secret is a shared parameter written into Keycloak by the identity provisioner and into
the container here, the same way `gitea-oidc-secret` and friends already work - so the two cannot
disagree.

Two settings that are not optional in this stack, both defaulting to the value that breaks it:

- **`ALLOW_LOCAL_ADMIN_LOGIN=true`.** Upstream default is `false`, and their reference says local
  login is disabled entirely once SSO is on. Left alone, enabling Keycloak silently destroys the
  admin account the installer just generated, and a Keycloak that will not start takes the registry
  with it. Break-glass access is worth more than the tidiness of one login button.
- **`SSO_ALLOW_PRIVATE_IPS=true`.** Upstream default is `false`. Every backchannel call to Keycloak
  in this stack goes to `keycloak:8080`, a private address, so discovery and token exchange are
  refused by default - and the failure arrives at sign-in, long after the install reports success.

### The issuer question

This is the local form of the Keycloak URL trap that `Deployments.md` already documents, and it is
the most likely thing to go wrong.

The companions here are given Keycloak's **in-network** discovery URL
(`http://keycloak:8080/realms/.../.well-known/openid-configuration`). The document that comes back
advertises the **public** authorization endpoint (from `KC_HOSTNAME`) for the browser and internal
URLs for the container, which is the split both halves need. But the `issuer` field in that document
is the public one, so a client that insists `iss` equals its configured `OIDC_ISSUER` will reject
every token when configured with the in-network address.

Which behaviour ArtifactKeeper has is untested. The order to try:

1. `OIDC_ISSUER` = the public Keycloak URL (`https://host/auth/realms/<realm>`), with
   `SSO_ALLOW_PRIVATE_IPS=true` still set because the container must resolve and reach that name
   from inside the network. Correct if it works, because the issuer then matches everywhere.
2. In-network issuer, if it turns out ArtifactKeeper takes the issuer from the fetched document.

Whichever wins, write down which and why - the next companion will ask the same question.

### Routing

Their reference stack puts their own Caddy in front of both containers; this bundle has one Caddy
already, so `caddy/artifactkeeper.caddy` reverse-proxies to the two containers directly. The split
has to send the machine-facing paths to the backend and everything else to the UI:

```
/api/*     /nuget/*     /npm/*     /v2/*   ->  artifactkeeper-backend:8080
everything else                            ->  artifactkeeper-web
```

That list is inferred from the URL shapes already committed in this workspace
(`/nuget/nuget-local/v3/index.json`, `/npm/npm-local/`) plus the Docker registry convention, and
**must be checked against the reference Caddyfile before it is trusted**. Getting it wrong is
plausible-looking and fails only for one package manager.

Port: **8091** on the host, joining 3000 (Gitea), 3001 (Wiki.js), 8065 (Mattermost) and 8090
(Jenkins). Not 30080 - that is the port of *their* Caddy, which this stack does not run, and the
number in `ArtifactKeeper.txt` is that default rather than anything meaningful. Not 8081 either:
that appears in `install.sh`'s own `--http-port 8081` example, and anyone following it would have
collided with the registry. Hostname label under `--companion-routing host`: `artifacts`.

### Startup order

```mermaid
graph LR
    PG[(postgres)] --> DB["artifactkeeper-db<br/>create database"]
    DB --> AK[artifactkeeper-backend]
    KC[keycloak] --> ID["identity<br/>provisioner"]
    ID --> AK
    AK --> SETUP["artifactkeeper-setup<br/>repository + publish token"]
    SETUP --> SEED["plugin-seed<br/>push packages + catalog"]
```

`api` deliberately does **not** wait on any of this. A missing feed degrades to an empty Browse page
rather than a failure, and making the API wait would trade a cosmetic delay for a stack that will
not come up when a companion is broken.

## Getting the plugins in

### Published, never installed

**The seed job publishes packages to the registry. It does not put anything in `/plugins`.** A fresh
install comes up with every plugin *available* and none *installed*, and an administrator installs
what they want through the app: browse, read the capabilities and licence, confirm, restart.

This is not a convenience being withheld. It is the same argument core's Dockerfile already makes
for shipping an image with no plugins in it:

> An image that bundled the first-party ones would give them a route nobody else has, and would
> quietly become the reason the real one was never exercised.

A bundle that pre-installed the first-party plugins would have the same effect one layer out: the
install path - catalog read, integrity check, unpack, restart-to-apply - would never run until a
third-party plugin did it first, on somebody else's machine. Leaving them uninstalled means the
first thing a new deployment does with plugins is the thing every later deployment will do.

It also keeps the two halves honestly separate: the registry's job is that a package *exists* and
can be fetched; installing is the API's, and it is already built, tested and audited.

### Who pushes them

The bundle cannot build plugins - no .NET SDK, no plugins source - so the packages arrive as an
artifact. The precedent is set: `compose.gitea.yaml` pulls `agileplanner-gitea`, built and published
from `AgilePlanner.Plugins`, precisely because a `build:` context pointing into another repository
made deploying from one checkout fail.

The end state is **an image built in `AgilePlanner.Plugins` carrying `artifacts/*.nupkg` and the
generated `catalog/catalog.json`**, so both come out of the same build and the catalog cannot
describe a package that was not pushed.

**What is built today reads `./plugins` instead** - a directory the operator fills from that same
build (`plugins/README.md` gives the three commands). The image does not exist yet and creating it
is work in another repository; the mount gets a working end-to-end install now, and swapping to the
image later changes one service's `image:` and its volume.

Either way the job is PROFILED (`--profile seed`), so a plain `up` neither starts nor pulls it. That
is what keeps an absent image from breaking the stack, and what makes an empty `plugins/` a normal
state rather than a failed install.

Re-running is safe: a registry answers 409 to a re-push of an existing version, which is what
`PluginVersion` already assumes (`PluginPublishing.md`), and the seed job treats that as success.

### What the setup one-shot does

Against the documented REST API, with the admin credentials from `.env`:

| Step | Call |
|---|---|
| Authenticate | `POST /api/v1/auth/login` `{username, password}` -> `access_token` |
| Check first | `GET /api/v1/repositories` - it runs on every `up` |
| Create the repository | `POST /api/v1/repositories` `{"name":"nuget-local","format":"nuget","public":true}` |

Signing in *is* the readiness check: it answers "the API is up" and "the credentials are right" in
one call, and the second is the failure worth reporting early. It retries for three minutes, because
a first start runs migrations.

No API token is minted. The design had one, scoped to publishing - but nothing long-lived holds it
(the seed job runs, pushes and exits), so it authenticates as the admin like every other companion
one-shot here and there is no extra credential to store or rotate.

The packages then go to the endpoint the index itself advertises as `PackagePublish/2.0.0` -
`/nuget/nuget-local/api/v2/package` on the development instance - which is what `dotnet nuget push`
resolves when given the index URL. The seed job should hand it the index and let it resolve, rather
than hard-coding the push path: the index is the contract, and a hard-coded path is a second place
for the two to disagree.

`public: true` is what makes anonymous read work, which is what lets the API and every plugin author
read the feed without a credential. Idempotent by checking `GET /repositories` first - the script
runs on every `docker compose up`.

**The paths are written `/api/v1/...`**, not bare. The API reference gives them bare
(`/auth/login`), while the OIDC section of the same documentation gives a callback of
`/api/v1/auth/oidc/callback`; against the development instance both `/repositories` and
`/api/v1/repositories` answer.

Both answering does not make them equivalent, and this is worth stating because the tempting
conclusion is that the shorter one is fine. A single-page application answers *any* unrecognised
path with its own `index.html` and a 200, so a bare `/repositories` that "works" under `curl` may be
the web UI rather than the API - indistinguishable without looking at the content type. The versioned
path is correct whichever it is: it is what their own OIDC documentation uses, it is explicit about
the version it depends on, and an unprefixed alias is the one more likely to move.

Same reasoning for the `/api/*` route in the Caddy block above: it must reach the backend, and a
route that happens to land on the web UI would return HTML with a 200 to a script parsing JSON.

### Where catalog.json is served from

`nuget-local` hosts packages, not arbitrary JSON. Two candidates:

1. **A raw/generic repository in ArtifactKeeper.** Their format list is long and may include one.
   Tidiest: the catalog sits beside the packages it describes.
2. **Caddy serves a file** from a small volume the seed job writes. No dependency on a feature
   nobody has confirmed, same hostname and certificate as everything else.

**Built as 2**, and it is served at two addresses:

| Address | For | Why |
|---|---|---|
| `<registry>/agileplanner/catalog.json` | people, and anything outside | Public, TLS, beside the feed it describes |
| `http://caddy:8082/catalog.json` | the API | Private and plain HTTP |

The second exists because of the TLS trap. Under `--tls internal` the public URL is HTTPS signed by
Caddy's own CA, which the API's `HttpClient` does not trust - so a public catalog URL would make
Browse plugins fail on exactly the deployments that took the default TLS mode. `:8082` is a Caddy
site address with no hostname, so it matches any `Host`, and Compose publishes no mapping for it:
reachable from another container, not from the host.

Moving to 1 later is an `.env` change, and would retire the private port with it.

### The feed URL the API is given

**The service index hands out absolute URLs, and the installer dereferences them.**
`PluginInstaller` reads the index, takes the `@id` of `PackageBaseAddress/3.0.0`, and builds
`{flatContainer}{id}/{version}/{id}.{version}.nupkg` from it. So whatever host that `@id` names is
where the API goes for the bytes - the address `Plugins__Feed` is configured with only decides where
the *index* is read from.

Against the development instance:

```
"@id": "http://192.168.0.194:30080/nuget/nuget-local/v3/flatcontainer/"   PackageBaseAddress/3.0.0
"@id": "http://192.168.0.194:30080/nuget/nuget-local/api/v2/package"      PackagePublish/2.0.0
```

Absolute, and pointing at the same host the request used - which does **not** yet say whether they
came from configuration or from the request, because that instance was asked with the address it is
configured with. One command separates them:

```bash
curl -s -H 'Host: not-the-configured-name' \
  http://192.168.0.194:30080/nuget/nuget-local/v3/index.json | grep flatcontainer
```

Host echoed back means request-derived; the configured address surviving means it comes from
`BASE_URL`.

**Preferred configuration, which makes the answer not matter:** leave `BASE_URL` unset and set
`AK_EXTERNAL_URL` to the public URL. Their documentation describes the latter as being for
"absolute callback/ACS URLs (SAML, OIDC) instead of trusting request headers" - which is the one
place a fixed public address is genuinely required, because Keycloak redirects a browser there.
Everything else can follow the request, and then:

- the API reads the index at `http://artifactkeeper-backend:8080/...`, is handed in-network `@id`s,
  and downloads without leaving the Docker network;
- a plugin author reads it publicly and is handed public ones.

**If `BASE_URL` turns out to be mandatory** (or the index is config-derived regardless),
`Plugins__Feed` becomes the public URL and the API must reach it from inside the network. That
carries a trap worth stating before somebody meets it: under `--tls internal` the public URL is
HTTPS with Caddy's own CA, which the API's `HttpClient` does not trust, so **every plugin install
fails with a TLS error on exactly the deployments that took the default TLS mode**. The fix is
either a real certificate, `--tls off` behind an existing proxy, or trusting Caddy's root in the API
container - and the named `plugin-installer` client is where that would go.

`install.sh` writes `AGP_PLUGIN_FEED` and `AGP_PLUGIN_CATALOG` **only when unset**, so an operator
who already pointed at their own registry keeps it. An existing `.env` is authoritative everywhere
else in that script; this must not be the exception.

## Security

- **`admin` / `Admin123!` does not ship.** That pair is the development box's, from
  `ArtifactKeeper.txt`, and belongs nowhere near an installer. Every credential here is generated per
  install into a 600 `.env` and printed once, like every other companion secret.
- **Read anonymous, write authenticated.** `AK_GUEST_ACCESS_ENABLED` stays on and the repository is
  `public: true`; only the seed job holds a token.
- **HTTP is a development artifact.** `ArtifactKeeper.txt` says HTTP ONLY and `nuget.config` carries
  `allowInsecureConnections="true"` with a comment saying it has no place pointing at a real feed.
  Behind this bundle's Caddy it is HTTPS from outside, so a deployed instance should need neither.
- **`ACCOUNT_LOCKOUT_THRESHOLD` defaults to 5.** Worth knowing before the seed job retries a wrong
  password in a loop and locks the admin account on first install.

## Scope

**First pass:** ArtifactKeeper as a companion on the shared Postgres and the shared realm, a
`nuget-local` repository, the first-party plugins pushed into it, a served catalog, and
`AGP_PLUGIN_FEED` / `AGP_PLUGIN_CATALOG` set automatically.

**The end state to test against**, since it is the thing being built rather than a list of parts:
`./install.sh --with all` on a fresh host produces a stack where an administrator signs in, opens
Browse plugins, and sees the six first-party plugins offered by a catalog, each installable, with
the services they integrate with already running - and installs none of them until asked to.

**Not in the first pass**, each for a reason:

- **The npm repository.** Frontend plugin bundles travel inside the `.nupkg` (`web/` beside the
  assembly), so nothing at install time needs npm. It serves plugin *authors* consuming the SDK -
  a different audience, and a later convenience.
- **The Docker repository.** Hosting the companion images here is appealing and circular: the stack
  would pull images from a service the stack has not started. Revisit once there is a published
  registry at all (`Deployments.md` open question 1).
- **OpenSearch, scanning, quarantine, webhooks, peer replication.** All off by default upstream and
  all cost a container or a scan budget. A registry serving six plugin packages needs none of them.
- **Third-party catalogs.** Administrators can already add catalogs in the app. Aggregating
  publishers is a marketplace, and `PluginInstallation.md` says plainly that is a different spec.
- **Backups.** Same answer as the rest of the bundle: documented, not automated - and now with one
  more volume and one more database to name.

## Decisions taken

1. **ArtifactKeeper is a companion, and part of `--with all`.** Off unless asked for, like the other
   four - pointing at an existing registry is normal for anyone who has one. But `all` means "the
   services the plugins need to work", and the four integration targets are useless if the plugins
   integrating with them cannot be installed. Adding it to `COMPANIONS_ALL` changes what `all`
   deploys for anyone re-running the installer; `--without artifactkeeper` retires it again.
2. **The seed publishes; nothing is pre-installed.** `/plugins` starts empty and the install
   workflow is exercised on first use rather than on a stranger's machine - see "Published, never
   installed".
3. **It shares this stack's Postgres, Caddy and realm, and brings no OpenSearch.** Two containers
   added, not five. Sharing Postgres is the preference and the fallback is narrow: if `18.3` turns
   out to be a problem, ArtifactKeeper gets its own `postgres:16-alpine` in its own compose file and
   the rest of the design is unchanged.
3. **The catalog and the feed are configured together or not at all.** Half-configured is the one
   state that produces a UI listing plugins it cannot install.
4. **Packages arrive from `AgilePlanner.Plugins`' build output** - today through the `./plugins`
   directory, eventually as a published image, matching how the companion images already cross the
   repository boundary. The job that publishes them is the same either way.
5. **Existing `.env` values win.** Installing this companion into a deployment that already has a
   feed must not silently repoint it.
6. **`AgilePlanner/deploy` is frozen, not forked.** New work happens in `AgilePlanner.Deployments`;
   the old copy takes fixes only and is deleted in its own change once the new one has replaced it.
7. **Its API is addressed as `/api/v1/...`.** Correct whether or not the unprefixed alias is real,
   and unaffected if that alias later stops being.

## What changed while building it

1. **The realm client needs a change in CORE.** The identity provisioner does not create companion
   clients from a list - it has four hard-coded calls and four option pairs
   (`KeycloakOptions.GiteaClientId` and friends). "Joins the realm like the other four" therefore
   meant adding a fifth: an `ArtifactKeeperClientId`/`Secret` pair and one
   `EnsureConfidentialClientAsync` call, plus `Keycloak__ArtifactKeeperClientSecret` in
   `compose.yaml`. Small, and worth naming: the deployment bundle cannot add an SSO companion on
   its own, and the next one will hit the same wall.
2. **Packages come from a mounted directory, not a published image.** Decision 4 said an image
   built in `AgilePlanner.Plugins` carrying the packages and the catalog. That image does not exist
   and building it is work in another repository, so the seed job reads `./plugins` instead: drop
   the `.nupkg` files and `catalog.json` there and the installer publishes them. The image remains
   the better end state - it removes a manual copy - and swapping to it is a change of image and
   volume in one service. The seed is PROFILED so a plain `up` never starts or pulls it, which is
   also what keeps a missing image from breaking the stack when that swap happens.
3. **No publish token is minted.** The design had the setup job create a scoped API token. Nothing
   long-lived holds one - the seed job runs, pushes and exits - so it authenticates as the admin
   like every other companion one-shot here, and there is no extra credential to store or rotate.
4. **The registry's port is 8091, not 8081.** 8081 appears in `install.sh`'s own `--http-port`
   example, and anyone who copied that line would have collided with it.

5. **The bundle gained an uninstaller.** Not in the design, and the registry is why it was worth
   writing now: this deployment grows a volume of published packages and a database of its own, so
   "remove this" needs an answer that is not "read `install.sh --reset` and hope". It keeps every
   volume by default - `install.sh` afterwards restores the deployment - and destroys data only
   behind a typed confirmation.

   It also does not rely on Compose being able to read the configuration. Containers carry their
   project as a label, so they can be removed without it, and that is exactly the state a teardown
   is usually wanted in: a missing `.env`, or one predating a variable a compose file now marks
   required. Adding the registry's OIDC secret to `compose.yaml` created that second case for every
   existing install, which is how the fallback earned its place rather than being anticipated.

Two smaller notes from the same pass:

- **`--help` was already truncating its last line.** `usage()` prints the header by line number, and
  the range stopped one line short. Adding to the header meant fixing the range anyway.
- **The catalog is served twice.** Publicly through the registry's site, and on an unpublished
  `:8082` inside the Docker network, which is the address the API is given. See below.

## Open questions

Ordered by whether they block writing the compose file. The API path prefix was one of these and is
now decided (`/api/v1`, under "What the setup one-shot does").

1. **The Caddy route split** - which paths belong to the backend and which to the web UI. Blocks the
   site block; their reference Caddyfile settles it. Note that a wrong split fails *quietly*: the web
   UI returns 200 and HTML for a path that should have reached the API.
2. **Postgres 18.** This bundle runs `postgres:18.3`; ArtifactKeeper's reference stack ships
   `postgres:16-alpine`. Almost certainly fine, entirely unverified, and the sort of thing that
   surfaces as a migration failing on first start.
3. **Are the index's absolute `@id`s built from `BASE_URL` or from the request?** They are confirmed
   absolute; which source they come from is not, and it decides whether the API can stay inside the
   Docker network. See "The feed URL the API is given" for the one-command test and for the
   configuration that makes the answer not matter.
4. **Does `OIDC_ISSUER` have to match the token's `iss`?** Decides which Keycloak URL the container
   is given - see "The issuer question".
5. **Is there a raw/generic repository format** for `catalog.json`, or does Caddy serve it?
6. **Does guest read survive SSO being enabled?** `AK_GUEST_ACCESS_ENABLED` and the OIDC settings are
   documented independently; anonymous read is load-bearing for the committed `nuget.config`.
7. **Sizing.** Six companions plus a registry on one box, and the first companion whose disk grows
   with use. `Deployments.md` already has sizing open; this is the service that makes it urgent.

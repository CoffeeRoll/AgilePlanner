# Deployment options

> **Status:** Superseded - The compose bundle shipped in AgilePlanner.Deployments; Kubernetes is covered by ChartDeployment.md. Kept for the reasoning.

**Superseded.** The compose bundle described below shipped, and lives in the
`AgilePlanner.Deployments` repository. Kubernetes is covered by `ChartDeployment.md`, which is the
supported path. This page is kept for the reasoning about deployment shapes, not as instructions.

Target for now: **Linux x86-64, Ubuntu Server 22.04/24.04.** Windows and macOS hosts are out of
scope; the container images are Linux either way.

## What already exists

More than it looks like from the outside:

| Piece | State |
| --- | --- |
| `Dockerfile` (repo root) | **Done.** One SDK stage, three targets — `api` (with plugins published into `plugins/<AssemblyName>/`), `migrations`, `identity` |
| `AgilePlanner.WebReact/Dockerfile` | **Done.** Vite build → nginx, with a startup script that renders `config.js` and the `/api` proxy from env vars |
| `AgilePlanner.Charts/agileplanner` | **Mostly done.** API + web Deployments, migration and identity Helm hook Jobs, optional bundled Postgres and Keycloak, Traefik `Ingress`/`IngressRoute`, generated secrets, probes |
| Compose / bare-metal | **Nothing.** No `compose.yaml`, no install script |

So the gap is not "how do we containerise this" — it is **"how does someone who does not already
run Kubernetes get this onto a box."**

## The deployment contract

Every option below has to satisfy the same contract. Writing it down once is the point of this
section: an installer, a chart, and a hand-rolled systemd unit that disagree about any of these is a
support ticket.

### Configuration

| Component | Variable | Notes |
| --- | --- | --- |
| API, migrator, provisioner | `ConnectionStrings__postgresdb` | Npgsql connection string |
| API | `Services__keycloak__http__0` *(or `__https__0`)* | **The non-obvious one.** `AddKeycloakJwtBearer(serviceName: "keycloak")` resolves the authority through Aspire service discovery, not from a plain URL setting. A deployment that sets `Keycloak__Url` and expects it to work will start fine and reject every token |
| API | `ASPNETCORE_ENVIRONMENT`, `ASPNETCORE_HTTP_PORTS` | `Production` disables `/health` and `/alive` — probes must be TCP, or the environment must change |
| SPA container | `API_URL`, `KEYCLOAK_URL`, `KEYCLOAK_REALM`, `KEYCLOAK_CLIENT_ID` | Rendered into `config.js` and the nginx proxy at container start |
| Provisioner | `Keycloak__BaseUrl`, `Keycloak__AdminUsername`, `Keycloak__AdminPassword`, `Keycloak__Realm`, `Keycloak__SpaClientId`, `Keycloak__DefaultUser__*` | |
| All | `OTEL_EXPORTER_OTLP_ENDPOINT` | Optional. Absent → no exporter registered at all, which is the normal single-host case |

### The Keycloak URL trap

The SPA logs in with a **direct grant from the browser**, so `KEYCLOAK_URL` must be reachable *from
the user's machine* — not from inside the container network. And the token's `iss` must match what
the API validates. Consequences:

- `http://keycloak:8080` works for the API and breaks the browser.
- `http://localhost:8080` works for a browser on the host and breaks every other machine.
- The only configuration that works for real users is **one externally-reachable Keycloak URL used
  by both**, with `KC_HOSTNAME` set to it so the issuer stays stable however the request arrives.

This is the single most likely thing to go wrong in a first install, and every option below must
handle it the same way.

### Startup order

```mermaid
graph LR
    DB[(Postgres)] --> M["migrations<br/>run once, exit 0/1"]
    KC[Keycloak] --> P["identity provisioner<br/>run once"]
    M --> P
    P --> API[API]
    API --> WEB[SPA + reverse proxy]
```

Migrations must complete before any API starts — the API has no tolerance for a stale schema. The
provisioner needs **both** Keycloak (admin API) and the database (it seeds application-user rows;
without them you can authenticate and still have no identity in the app).

### Persistent state

Postgres data, Keycloak's realm store, and nothing else. The API is stateless — plugins are read
from the image, and uploaded content does not exist yet.

## Option 1 — Docker Compose on one host *(recommended starting point)*

```
curl -fsSL .../install.sh | bash      # or: git clone && ./deploy/install.sh
```

One `deploy/compose.yaml` plus one `deploy/install.sh`. The script installs Docker if absent, writes
a `.env` from prompts or flags, generates secrets, brings the stack up, and prints the URL and the
admin password.

**Services:** `postgres`, `keycloak`, `migrations` (run-once), `identity` (run-once), `api`, `web`,
`caddy`.

Ordering falls out of Compose natively:

```yaml
migrations:
  depends_on: { postgres: { condition: service_healthy } }
api:
  depends_on:
    migrations: { condition: service_completed_successfully }
    identity:   { condition: service_completed_successfully }
```

**Why this first:** it reuses the images the chart already builds, so there is one set of artifacts
to test and one place bugs get fixed. Upgrades are `docker compose pull && docker compose up -d`,
and rollback is a tag change. It fits a single Ubuntu box, which is what most self-hosters have.

**Two things it must NOT copy from the chart's demo mode:**

1. **Keycloak in production mode**, `start` rather than `start-dev`, backed by its own database on
   the same Postgres server. The chart's bundled Keycloak runs `start-dev` on an embedded H2 store
   and says "TESTING/DEMO ONLY" — that is honest there and would be a trap here, because this option
   is meant for installs people actually keep.
2. **Real TLS.** The SPA image self-signs a certificate at startup, which is right for local dev and
   wrong for a server. Caddy in front gives automatic Let's Encrypt for a real hostname, with a
   documented path for supplying your own certificate or staying on HTTP behind an existing proxy.

**Cost:** requires Docker on the host. That is the entire prerequisite, and `install.sh` can add it.

### Companions in option 1

The argument for leaving them out was that each has good upstream packaging. True, but it misses
what makes them worth deploying *here*: the value is not Gitea, it is Gitea **wired into this realm
and this API** — auto-registration from Keycloak, the clone URL Jenkins can actually reach, the
siteadmin account the branch-creation endpoint authenticates as. An upstream compose file gives none
of that, and the wiring is the part that is hard to reproduce from documentation. Shipping the
integrations while leaving the integrated services to the reader is most of the work for none of the
payoff.

So `install.sh --with gitea,wikijs,jenkins,mattermost` deploys them, as **one compose override file
per service**, each self-contained: its container, its database bootstrap, its OIDC setup one-shot,
its Caddy site block, and the `ResourceProviders__*` variables the API needs. `install.sh` records
the chosen set in `.env` as `COMPOSE_FILE`, which Compose reads — so a plain `docker compose` command
in `deploy/` afterwards operates on exactly the stack that was installed.

**Routing is by port, not path or subdomain.** Each companion gets its own port on the same
hostname, behind the same Caddy and certificate. Paths are out because Wiki.js 2 cannot run in a
subfolder. Subdomains would be tidier and are what a real deployment would eventually want, but they
need a DNS record per service before anything works at all, and on Let's Encrypt a certificate per
name — a failure mode that arrives after the install appears to have succeeded. Ports need neither.
The site addresses are one line each in `deploy/caddy/<name>.caddy` for anyone who wants to switch.

**What this does not solve:** resource footprint (four more services, two of them a JVM), and the
per-origin certificate trust prompt under `--tls internal` — including for the wiki iframe the
requirements editor embeds, which stays blank until the wiki's certificate has been accepted
directly. Both are documented rather than fixed.

## Option 2 — k3s + Helm on one host *("one-click Kubernetes")*

The user's preferred shape, minus the cluster you do not have:

```
./deploy/install-k3s.sh
```

Installs k3s (which ships Traefik and a local-path StorageClass), then `helm install` the existing
chart with `postgres.deploy=true`, `keycloak.deploy=true`, `identity.provision=true`. That is close
to a genuine one-click on a bare Ubuntu box, and it is the *same chart* a real cluster would use —
so the single-host install is a rehearsal for the multi-node one rather than a different product.

**Cost:** k3s is a much bigger surface than Compose for the same one machine, and troubleshooting
means knowing `kubectl`. Worth it if Kubernetes is where this is heading; overkill if not.

**What it needs from us:** the chart is nearly there. Missing for this path is a values preset
(`values-single-host.yaml`) and the same two production fixes as Option 1 — Keycloak in production
mode with a real database, and a TLS story beyond self-signed.

> **Options 2 and 3 are being reworked.** One chart covering the whole stack - companions,
> ArtifactKeeper and Cloudflare Tunnel included - is designed in
> [ChartDeployment.md](ChartDeployment.md), and lives in `AgilePlanner.Charts/`. The sections below
> describe the chart as it is today: core services only.

## Option 3 — Helm into an existing cluster

What the chart is already for. Remaining work is small and mostly documentation:

- A published image registry (today the README says build-and-push yourself).
- `values-production.yaml` example: external database, external Keycloak, `certResolver`.
- Chart-level `helm test` hook, so an install can verify itself.
- A statement about what the chart deliberately does not do: HA Postgres, backups, Keycloak
  operations. Those belong to whoever runs the cluster.

## Option 4 — Native systemd, no containers

Described for completeness, and **not recommended**.

`apt install postgresql nginx`, .NET runtime, Keycloak from its distribution zip as a systemd unit,
`dotnet publish` to `/opt/agileplanner`, three unit files, an nginx site.

**Why not:** it trades one prerequisite (Docker) for many. Keycloak needs a JDK and its own service
management; the .NET runtime has to match the target framework; nginx config, certificate renewal,
and the run-once migration/provisioner steps all become hand-rolled. Upgrades stop being "pull a
tag" and become a sequence someone has to get right at 2am. The install script would be several
times the size of the Compose one and would need re-testing on every Ubuntu release.

The honest case for it: a host where Docker is not permitted. If that comes up, it should be built
against this same contract — but it should not be the default path, and it should not be the first
one built.

## One node, one replica

**Assume a single node and a single replica of every service.** Decided deliberately, and it is the
assumption new features may build on.

The chart's purpose is that somebody can stand the whole stack up with little effort, not that it
scales out. Everything runs on one node, `api.replicaCount` and `web.replicaCount` are 1, and
Postgres and Keycloak already were.

### Why one, specifically for the API

- **Load is not the constraint.** A planning tool's request rate is nowhere near what one .NET pod
  handles, and Postgres is the shared bottleneck in either case.
- **Rolling upgrades already work from one replica.** The API Deployment has no `strategy` block, so
  it takes Kubernetes' default RollingUpdate - `maxSurge: 1, maxUnavailable: 0` at one replica,
  which starts the new pod before stopping the old. The usual reason to run two does not apply.
- **The API holds process-local plugin state**: which assemblies are loaded, and which version each
  process loaded them from. That is what makes a second replica expensive rather than free.

### What this assumption pays for

Three designs get materially simpler, and this is the point of writing it down:

| Where | With 2 replicas | With 1 |
|---|---|---|
| Plugin install ([PluginActivation.md](PluginActivation.md)) | `state.json` needs cross-process locking; a concurrent read-modify-write can lose an entry | A process-wide lock is sufficient, which is what is implemented |
| Restart to load plugins ([LivePluginLoading.md](LivePluginLoading.md)) | Every replica must converge on the pointer independently, with stagger and crash-loop guards | The one process exits and comes back |
| Server-sent events ([SSE.md](SSE.md)) | A connection lives on one replica; events raised on another never reach it, so a Redis backplane becomes a new dependency for every install | One of that document's three obstacles disappears |

### If this changes

Not a one-way door, and the work is known rather than open-ended:

1. A lock file around `state.json` so two processes cannot both rewrite the pointer.
2. Convergence on restart - each replica noticing the pointer changed and cycling itself, with a
   stagger and a minimum uptime.
3. A live-notice bus that reaches every replica: an `ILiveNoticeBus` over PostgreSQL
   `LISTEN/NOTIFY` first, or RabbitMQ if something else needs a broker too ([SSE](SSE.md),
   "Several replicas").
4. An audit of anything holding per-process state; `PluginGate` is scoped per request today, which
   is the shape that survives.

**Until then, a chart running more than one API replica is not supported**, and the plugin
installation path is the specific reason. Say so where somebody would change the value - the comment
in `values.yaml` does.

## Cross-cutting concerns

**Secrets.** Generate on first install, never commit, never re-generate on upgrade. Postgres
password, Keycloak admin password, and the app admin password. The chart already does the
generate-once-and-reuse dance via a lookup of its own Secret; Compose needs the same behaviour in
`.env`, written `600`.

**Backups.** Not solved by any option today, and the thing people regret. At minimum a documented
`pg_dump` line and where the volumes live. A scheduled backup is a later feature; saying "there is
no backup" plainly beats letting someone assume there is one.

**Upgrades.** Migrations run automatically before the new API starts in every option. What is not
handled anywhere is **rollback across a schema change** — EF `Down()` migrations exist but nothing
runs them, and a rolled-back API against a forward schema is undefined. Worth stating as a known
limitation rather than discovering it.

**Companion services** (Gitea, Wiki.js, Jenkins + oauth2-proxy, Mattermost). *Originally scoped out
of every option, on the reasoning that each has better upstream packaging than we would write. That
was wrong for option 1 and they now ship with it — see "Companions in option 1" below. It still
holds for the chart, and every option should document pointing the API at existing instances
(`api.extraEnv` / `ResourceProviders__*__BaseUrl`) as the alternative.*

**Health checks.** `Production` turns `/health` and `/alive` off, so probes are TCP. Either accept
that, or make the health endpoints available in Production behind a flag — worth deciding once, for
all options.

## Recommendation and phasing

1. **Compose + `install.sh`** — the shortest path from "fresh Ubuntu box" to "working AgilePlanner",
   and the one most likely to be used. Ships Keycloak in production mode and Caddy TLS.
2. **`install-k3s.sh` + `values-single-host.yaml`** — the one-click Kubernetes story, reusing the
   chart, once the same production fixes have landed in it.
3. **Chart polish for real clusters** — published images, production values example, `helm test`.
4. **Native systemd** — only if a real "no Docker" requirement appears.

Steps 1 and 2 share the Keycloak-production and TLS work, so doing 1 first is not wasted on 2.

## Open questions

- **Do we publish images?** Everything below is much simpler with `ghcr.io/coffeeroll/agileplanner-*`
  tags to pull. Without them, every install path starts with a build, which needs the source, the
  .NET SDK and several minutes. This is the single biggest lever on "one-click", and it is a release
  process question rather than a code one.
- **One hostname or two?** Today the SPA and API share an origin and Keycloak is separate, so a real
  install needs at least two DNS names (or a path-routed Keycloak). Putting Keycloak behind
  `/auth` on the same host would reduce it to one name and one certificate — worth checking against
  its `KC_HTTP_RELATIVE_PATH` support before promising it.
- **How opinionated should `install.sh` be?** Interactive prompts are friendlier for a first install;
  flags and a `.env` are what anyone automating wants. Probably both, with prompts only when a
  terminal is attached.
- **Minimum host sizing?** Postgres + Keycloak + API + SPA + Caddy on one box — needs measuring
  rather than guessing, but the answer belongs in the README before someone tries it on a 1 GB VPS.

## Out of scope

- Windows or macOS hosts.
- HA anything: multi-replica Postgres, Keycloak clustering, multi-node k3s.
- Managed-cloud specifics (RDS, Azure Database, EKS/AKS/GKE). The chart's external-database and
  external-Keycloak values already cover the shape; naming providers is documentation, later.
- Automated backup and restore.
- Air-gapped installs.

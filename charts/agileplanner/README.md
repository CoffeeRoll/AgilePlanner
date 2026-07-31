# AgilePlanner Helm chart

Initial chart for deploying AgilePlanner behind [Traefik](https://traefik.io/).

It deploys the three things the app is made of:

| Component | What it is | Kind |
| --- | --- | --- |
| `api` | `AgilePlanner.ApiService` — the REST API | Deployment + Service |
| `web` | `AgilePlanner.WebReact` — the SPA, served by nginx | Deployment + Service |
| `migrate` | `AgilePlanner.ApiMigrationService` — EF Core migrations | Job (Helm pre-install/pre-upgrade hook) |

For a **real deployment**, PostgreSQL and Keycloak are expected to exist already — see
[Prerequisites](#prerequisites). For **kicking the tyres**, the chart can also deploy a
throwaway Postgres and Keycloak and provision everything so login works out of the box —
see [Try it without any external setup](#try-it-without-any-external-setup).

## Prerequisites

1. **Traefik** in the cluster. The default `ingress.kind: IngressRoute` needs Traefik's CRDs;
   set `ingress.kind: Ingress` for a plain `networking.k8s.io/v1` Ingress instead.
2. **PostgreSQL**, reachable from the cluster, with an empty database and a user that can
   create tables (the migration Job builds the schema).
3. **Keycloak** with a realm (default `agileplanner`) and a public client (default
   `agileplanner-spa`) that has:
   - **direct access grants enabled** — the SPA shows its own login form and posts straight
     to the token endpoint; it never redirects to Keycloak's hosted page,
   - **web origins** allowing your `host`.
   Keycloak must be reachable **from users' browsers**, not just from inside the cluster.
4. **Images** built and pushed (below).

## Building and pushing the images

The chart pulls four images. `image.registry` is prefixed to each, so set it to your registry
(a local one below) and push these repository names:

| Repository | Built from | Needed |
| --- | --- | --- |
| `agileplanner-api` | `Dockerfile` target `api` | always |
| `agileplanner-migrations` | `Dockerfile` target `migrations` | when `migration.enabled` (default on) |
| `agileplanner-web` | `AgilePlanner.WebReact/Dockerfile` | always |
| `agileplanner-identity` | `Dockerfile` target `identity` | only when `identity.provision=true` |

The three .NET services come out of one multi-target `Dockerfile` at the repo root (`api` is the
default target; it also bundles all four resource-provider plugins). Build, then push, tagging
each for your registry — e.g. a local registry at `localhost:5000`:

```sh
REG=localhost:5000
TAG=0.1.0

# .NET services (run from the repo root — the build context is the whole solution)
docker build --target api        -t $REG/agileplanner-api:$TAG        .
docker build --target migrations -t $REG/agileplanner-migrations:$TAG .
docker build --target identity   -t $REG/agileplanner-identity:$TAG  .   # only if provisioning

# SPA (its own Dockerfile)
docker build -t $REG/agileplanner-web:$TAG AgilePlanner.WebReact

for r in api migrations identity web; do docker push $REG/agileplanner-$r:$TAG; done
```

> **Local-registry notes.** If the registry serves plain HTTP, the *cluster nodes'* container
> runtime must trust it as insecure (e.g. containerd `insecure_skip_verify`, or the registry in
> Docker Desktop / minikube's `--insecure-registry`) — this is node configuration, not something
> the chart controls. And with `image.pullPolicy: IfNotPresent` (the default) a node won't
> re-pull a tag it already cached, so bump `TAG` when you rebuild, or set
> `--set image.pullPolicy=Always` while iterating.

## Installing

```sh
helm upgrade --install agileplanner charts/agileplanner \
  --namespace agileplanner --create-namespace \
  --set image.registry=ghcr.io/your-org \
  --set host=planner.example.com \
  --set keycloak.url=https://id.example.com \
  --set database.existingSecret=agileplanner-db \
  --set ingress.tls.certResolver=letsencrypt
```

Create the database secret separately so the password stays out of values files and Helm
release history:

```sh
kubectl create secret generic agileplanner-db \
  --namespace agileplanner \
  --from-literal=connection-string='Host=postgres;Port=5432;Database=agileplanner;Username=agileplanner;Password=CHANGEME'
```

`database.connectionString` exists for quick trials, but `database.existingSecret` is the
better habit.

## Try it without any external setup

For evaluation, the chart can stand up its own Postgres and Keycloak and run the identity
provisioner, so `helm install` yields a working login with no external services. **This is a
test/demo mode** — single-instance, dev-mode Keycloak, default passwords. Don't run it in
production.

```sh
helm upgrade --install agileplanner charts/agileplanner \
  --namespace agileplanner --create-namespace \
  --set image.registry=localhost:5000 \
  --set host=planner.local \
  --set postgres.deploy=true \
  --set keycloak.deploy=true \
  --set keycloak.url=http://localhost:8080 \
  --set identity.provision=true
```

This pulls `localhost:5000/agileplanner-{api,web,migrations,identity}:0.1.0` — the default tag
matches the chart's `appVersion` (0.1.0), so if you tagged your pushes `0.1.0` you don't need
to set `image.tag`. Provisioning (`identity.provision=true`) is what makes the third image,
`agileplanner-identity`, required — build and push it too before this command.

Then make the bundled Keycloak reachable from your browser (the SPA logs in directly against
it) and open the app. With no ingress for Keycloak, port-forward it:

```sh
kubectl -n agileplanner port-forward svc/agileplanner-keycloak 8080:8080
```

Sign in with `admin` / `Admin123!` (override via `identity.adminUser`). The provisioner also
seeds non-admin members — `member`, `alice`, `bob` — for multi-user testing.

What each toggle does, independently:

| Value | Effect |
| --- | --- |
| `postgres.deploy=true` | Deploys a single Postgres + PVC and auto-builds the connection string. Leave `database.*` blank. |
| `keycloak.deploy=true` | Deploys Keycloak (`start-dev`) + PVC. Generates an admin password into a Secret. |
| `identity.provision=true` | Runs the provisioner Job: creates the realm, SPA client, and users (in Keycloak **and** as app-user rows). Works against the bundled or an existing Keycloak. |

The three are independent — e.g. bundle only Postgres and point at an existing Keycloak, or
provision an existing Keycloak without deploying one. Generated passwords are stored in
Secrets and reused across `helm upgrade` (via a lookup), so upgrades don't rotate them.

### Ordering note

With a bundled Postgres, migrations can't run as a pre-install hook (the database doesn't
exist yet at that point), so they move to a **post-install** hook that waits for Postgres to
come up, with the provisioner ordered right after. On the very first install the API may
restart a few times until the schema lands — expected, and it self-heals. With an **external**
database, migrations stay a pre-install hook and gate the rollout as before.

## How requests are routed

```
                    ┌──────────────┐
browser ──TLS──►    │   Traefik    │
                    └──────┬───────┘
              /api         │         everything else
        ┌─────────────────┴─────────────────┐
        ▼                                   ▼
   api Service                         web Service
 (AgilePlanner API)                  (nginx + SPA files)
```

Both paths sit on one host so the SPA's same-origin `/api` calls work with `apiUrl: ""` in
`config.js` — no CORS, no client change. Deep links (`/cards/LAND-1`) fall through to the
SPA, where nginx's `try_files` serves `index.html`.

The web pod still gets `API_URL` pointing at the API Service even though Traefik handles
`/api` itself: the container's entrypoint interpolates that variable into its nginx config
unconditionally, and an empty value renders `proxy_pass ;`, which fails to parse and stops
the container from starting.

## Values worth knowing

| Key | Default | Notes |
| --- | --- | --- |
| `host` | `agileplanner.local` | Public hostname for both the SPA and the API. |
| `image.registry` | `""` | Prefix for all three images. Empty = local/Docker Hub. |
| `database.existingSecret` | `""` | Secret holding the connection string. Preferred. |
| `database.connectionString` | `""` | Inline alternative; rendered into a chart-owned Secret. |
| `keycloak.url` | `https://keycloak.example.com` | **Browser-facing** URL, baked into `config.js`. |
| `keycloak.internalUrl` | `""` | Cluster-side URL for OIDC metadata. Defaults to `keycloak.url`. |
| `ingress.kind` | `IngressRoute` | Or `Ingress` for the portable form. |
| `ingress.tls.certResolver` | `""` | Traefik ACME resolver (IngressRoute only). |
| `probes.type` | `tcp` | See below before switching to `http`. |
| `migration.enabled` | `true` | Disable only if you run migrations out of band. |

## Things to know before the first deploy

**Health endpoints don't exist in Production.** `AgilePlanner.ServiceDefaults` only maps
`/health` and `/alive` when the app runs in the Development environment. That's why probes
default to `tcp` — an HTTP probe would 404 and no pod would ever go ready. To use
`probes.type: http`, first move those `MapHealthChecks` calls out of the
`IsDevelopment()` guard (and consider protecting them).

**The Keycloak authority is resolved through service discovery.** The API calls
`AddKeycloakJwtBearer(serviceName: "keycloak")`, which resolves via
`Microsoft.Extensions.ServiceDiscovery` rather than taking a URL. The chart supplies
`Services__keycloak__<scheme>__0`, matching the scheme of `keycloak.internalUrl`. This is
the part most likely to need adjustment on a first real deploy — if tokens are rejected,
check the API logs for metadata-fetch errors before looking anywhere else.

**Issuer must match.** If you point `keycloak.internalUrl` at an in-cluster address, the
issuer in browser-obtained tokens (from `keycloak.url`) still has to match what the API
validates. Keycloak's `KC_HOSTNAME` / backchannel settings are what reconcile that.

**Migrations gate the release** (external DB). The Job runs before the API rolls out and fails
the release on a non-zero exit, so the API never starts against a stale schema. On failure the
Job is kept for `kubectl logs job/<release>-agileplanner-migrate`. With a **bundled** Postgres
the ordering changes — see the [ordering note](#ordering-note) above.

## Not included yet

The companion plugin services from the Aspire AppHost — Gitea, Wiki.js, Jenkins (+
oauth2-proxy), Mattermost — are not templated. They're optional integrations with their own
storage and SSO wiring, and each deserves its own chart or an upstream one. Point the API at
them with `api.extraEnv` (`ResourceProviders__Gitea__BaseUrl`, and so on).

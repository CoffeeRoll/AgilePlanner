# Telemetry

> **Status:** Partial - Phases 1 (health endpoints), 2 (collection), 3 (Prometheus and Grafana,
> federated with Keycloak) and 4 (the in-app System health tab) are built and deployed. Phases 5
> and 6 are designed, with the three open decisions settled (section 7).

Making a deployment's health visible: to an administrator inside the app, and in depth to whoever
operates it.

## What already exists, and what it is worth

The starting position is better than it looks, and worse in one specific way.

**The API is fully instrumented and exports nothing.** `AgilePlanner.ServiceDefaults/Extensions.cs`
configures OpenTelemetry for logs, metrics and traces, with ASP.NET Core, HttpClient and .NET
runtime instrumentation, and traces filtered to exclude health probes. All of it is real, and none
of it leaves the process, because the OTLP exporter is conditional:

```csharp
var useOtlpExporter = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
```

The chart never set that variable. So the instrumentation ran, allocated, and discarded. **The
single highest-value change in this document is setting one environment variable**, and most of
what follows is about having somewhere for it to point.

**Done in phase 2** (section 8). `telemetry.enabled` now sets it, and the measurement goes
somewhere.

**The deployed API had no health endpoints.** `MapDefaultEndpoints` registers `/health` and
`/alive` inside `if (app.Environment.IsDevelopment())`, and the chart runs `Production`. Measured
against the live instance: `/health`, `/alive` and `/metrics` all return **404**. The chart knows,
and falls back to TCP probes.

That is a monitoring gap before it is a telemetry gap. A TCP probe says a socket is listening. It
cannot distinguish a healthy API from one that is up, accepting connections, and unable to reach
its database - which is precisely the failure an operator wants to be told about. Worth fixing on
its own merits, and section 6 says how.

**Nothing else exposed metrics.** Probed on the running cluster, every companion returned 404. The API row is now done; the companions are phase 5:

| Component | `/metrics` today | To enable |
| --- | --- | --- |
| API | **Done** - exports OTLP to the collector, republished on its port 8889 | `telemetry.enabled` |
| Keycloak | 404 | `KC_METRICS_ENABLED=true`, served on the management port |
| Gitea | 404 | `ENABLE_METRICS=true` in its config |
| Jenkins | 404 | Prometheus plugin, then `/prometheus` |
| Wiki.js | 404 | No metrics endpoint exists |
| ArtifactKeeper | 404 | Its ingress already routes `/metrics`, so the route is anticipated; needs checking against the build |
| PostgreSQL | n/a | A `postgres_exporter` sidecar |

**The cluster is already half-instrumented for free.** `metrics-server` is running, so
`kubectl top` works. What it does not give is history, per-container detail over time, or anything
queryable - it is an instantaneous view for the scheduler, not a monitoring system.

## What this is for

Two audiences, and conflating them is the main way this kind of work goes wrong.

**The administrator inside AgilePlanner** wants a small, opinionated answer to "is anything wrong,
and is the system keeping up". They are not an SRE, they are not going to write PromQL, and they
are looking at this because something felt slow or a plugin misbehaved. For them the right surface
is a handful of numbers with a clear good/bad reading.

**Whoever operates the deployment** wants the opposite: everything, queryable, with history. That
is Grafana, and trying to reproduce it inside the app is how a planning tool grows a second-rate
metrics UI nobody uses.

So: a **narrow, native status view** in the app, and a **full Grafana** beside it, with the app
linking out rather than trying to be it.

## The collection stack

Three components, all of which the chart would deploy as an opt-in bundle alongside the existing
companions.

| Component | Role | Why this one |
| --- | --- | --- |
| **OpenTelemetry Collector** | Receives OTLP from the API, exposes Prometheus | The API already speaks OTLP. A collector means the app never has to know what is scraping it |
| **Prometheus** | Scrapes and stores | The thing everything else already speaks. Alternatives (VictoriaMetrics) are lighter but less familiar |
| **Grafana** | Dashboards | What was asked for, and what an operator expects |

The collector is worth defending, because "just add a Prometheus exporter to the API" is the
shorter path. Two reasons not to take it:

1. The API emits **traces and logs** as well as metrics, and a Prometheus endpoint carries only
   metrics. A collector keeps one pipeline for all three, so adding trace storage later is a
   collector change rather than an application change.
2. It keeps the scrape target out of the application. The API exposing `/metrics` means deciding
   who may read it, on an endpoint that sits inside the authenticated API surface - and metrics
   leak more than people expect (see section 5).

### Sizing

The node is **8 CPU / 15.5Gi allocatable**, currently at 1% CPU and 38% memory with 27 pods. A
modest stack fits comfortably:

Estimated first, then **corrected against what the components actually use**. Both original
guesses were wrong, in opposite directions, and one of them was wrong enough to crash:

| | Requests | Limit | Measured at rest |
| --- | --- | --- | --- |
| Prometheus | 100m / 256Mi | 1Gi | 3m / 33Mi at ~1,150 series |
| Grafana | 50m / 192Mi | 512Mi | 7m / 236Mi |
| OTel Collector | 50m / 128Mi | 256Mi | 1m / 40Mi |

Grafana was first given a 256Mi limit, which is **below its steady state**, and it was OOMKilled
during startup. Prometheus was given a 512Mi request for something using 33Mi. The limits above
keep headroom deliberately: Prometheus is the one component that grows with use, and a limit is
what stops a cardinality mistake taking the node with it.

Prometheus is the one that grows. At a 30s scrape interval across ~30 targets, retention is the
lever: **15 days** is a reasonable default and fits in a few GB. This is a single node with no
redundancy, so long retention buys less than it costs - if the node is gone, so is the history.

## What to show, and where

### In the app: a "System health" tab

`SystemSettingsPage` already has Plugins / Users / Link types tabs and is already gated on
`SystemAdmin.IsSystemAdmin`, so this is a fourth tab rather than new navigation.

What belongs there is what an administrator can act on:

| Panel | Reads | Actionable because |
| --- | --- | --- |
| Service status | Health of API, database, Keycloak, each enabled companion | Names what is down, which is the first question |
| Request rate and error rate | API, last hour | "Slow" usually means errors, and this separates them |
| Latency (p50 / p95) | API, last hour | Distinguishes "slow for everyone" from "slow for some" |
| Database | Connections in use, slowest queries | The usual cause of the above |
| ~~Plugin health~~ | Per plugin: calls, failures, budget consumption | **Not built** (section 11): nothing instruments the plugin call path yet |
| ~~Storage~~ | Each PVC's used/total | **Not built** (section 11): needs cluster-scoped kubelet metrics, deliberately not granted |

Deliberately **not** there: anything requiring a query language, anything per-pod, anything
historical beyond an hour. Those exist and are one link away.

### In Grafana: the depth

Dashboards worth shipping rather than leaving to be built:

1. **AgilePlanner overview** - the app's own golden signals, plus plugin call volume
2. **Cluster** - node CPU/memory/disk, pod restarts, pending pods, PVC usage
3. **Companions** - one row per companion, so "is Gitea unhappy" is a glance
4. **PostgreSQL** - connections, slow queries, table sizes, replication lag if it ever exists

Shipping dashboards as ConfigMaps with Grafana's sidecar provisioner means they arrive with the
deployment and survive an upgrade, rather than being hand-built and lost with the pod.

## 5. Security, because metrics leak

This deserves its own section because the usual failure is treating metrics as boring.

- **ASP.NET Core metrics are labelled by route.** `/api/v1/projects/{id}` is fine; a route
  containing a search term or a name is not. Worth an audit of the label set before exposing it
  anywhere, because a metrics endpoint is usually less guarded than the API it describes.
- **Grafana must not be open.** It should sit behind the same Keycloak realm as everything else,
  which Grafana supports natively via OIDC, and which the identity provisioner already knows how to
  configure clients for. An unauthenticated Grafana is a complete map of the deployment.
  **Done** - section 10. Anonymous access off, realm sign-in on, admin-only by role.
- **The in-app view is system-admin only**, which `IsSystemAdmin` already expresses. The numbers
  describe the whole instance, not one project, so project membership is the wrong gate.
- **Traces can contain anything.** If trace collection is enabled, the sampling and attribute
  policy belongs in the collector, where it can be reasoned about once, rather than per service.

## 6. Health endpoints first - DONE

Independent of everything above, and worth doing first because it is small and the monitoring is
worth less without it.

The `IsDevelopment()` guard on `/health` and `/alive` exists for a good reason - health endpoints
are an information disclosure, and ASP.NET's default response lists every check by name. The fix is
not to remove the guard but to serve them deliberately:

- `/alive` - liveness, no dependency checks, safe to expose. Answers "is the process wedged".
- `/health` - readiness, checks the database and anything else required to serve, and returns
  **status only** rather than the default per-check detail.

Then the chart's probes use them instead of falling back to TCP, and Kubernetes can tell a broken
API from a listening socket. This also gives the in-app service-status panel something real to read.

**Implemented** and deployed as image `0.1.4`, release 22.

- Both endpoints are served in every environment, with a `ResponseWriter` that emits the aggregate
  status and nothing else. Verified on the live instance: `/alive` and `/health` both answer
  `200 Healthy` with a body of exactly `Healthy`, so exposing them discloses no check names.
- The API registers a **database** readiness check. Without it the two endpoints would have
  answered identically, because `AddDefaultHealthChecks` registers only a `self` check - readiness
  would have been decorative, leaving the pod in the Service while every request failed.
- The chart's probe default moved from `tcp` to `http`. An image older than 0.1.4 does not serve
  these, so that combination is called out in `values.yaml`.

`AgilePlanner.Tests/HealthCheckTests.cs` (new, 6 tests) pins the part that is invisible at the call
site: **no dependency check may be tagged `live`**. Liveness that tests a dependency restarts pods
when something else is down, turning a recoverable outage into a crash loop and killing the
instance that would have recovered.

The first five tests state the intended shape by registering the checks themselves, which is not
proof the API still does - so a sixth reads `Program.Main`'s IL for the `AddDbContextCheck` call.
Shown to fail: tagging the database check `live` (3 red), removing it from the test's own
registration (2 red), and deleting it from `Program.cs`, which only the IL check catches (1 red).

## 7. Decisions, settled

**1. Core, gated by a system-level setting.**

Telemetry is a core concern: an administrator asking "is the system up" should not have to install
something first. But it is off unless switched on, the same way the companions are.

That means two switches, not one, and they govern different things:

| Switch | Lives in | Controls | Changing it |
| --- | --- | --- | --- |
| `telemetry.enabled` | The chart | Whether the API exports OTLP at all, and whether the stack is deployed | Redeploy |
| System setting | The database, set by an admin in the app | Whether the System health tab is offered | Immediate |

The chart switch cannot be a runtime toggle, because `OTEL_EXPORTER_OTLP_ENDPOINT` is read once at
startup - so an admin cannot turn collection on from the UI, only the *view* of it.

**That asymmetry has to be handled, not hidden.** An admin who enables the setting on a deployment
with no collector must be told exactly that, rather than shown a tab of empty charts that reads as
a broken feature. The API knows whether it was configured with an endpoint, so the tab asks, and
says "telemetry is not enabled on this deployment" with what to change - a deployment question with
a deployment answer.

**2. Bundled in the chart, disabled by default.**

`telemetry.enabled: false`, matching `postgres.deploy` and `keycloak.deploy`. On, the chart deploys
the collector, Prometheus and Grafana; off, none of it exists and the API exports nothing.

A deployment that already runs Prometheus points it at the documented scrape targets and leaves the
bundle off, which is the same escape hatch the bundled Postgres has.

**3. Scoped to the AgilePlanner namespace.**

In-app panels cover AgilePlanner's own namespace and nothing else. On a single-node install that is
effectively everything anyway; on a shared cluster it does not leak what other tenants are doing.
Node-level detail stays in Grafana, where whoever is looking has already chosen to look.

## 8. Collection, wired up - DONE

Deployed as release 24. `telemetry.enabled` (off by default, readable as `global.telemetry.enabled`)
deploys an OpenTelemetry Collector and sets `OTEL_EXPORTER_OTLP_ENDPOINT` on the API.

**It works, and here is the evidence rather than the assertion.** The collector's own counters,
read after ten requests were sent to the API:

```
otelcol_receiver_accepted_log_records{transport="grpc"}   28
otelcol_receiver_accepted_metric_points{transport="grpc"} 138
otelcol_receiver_accepted_spans{transport="grpc"}         20
```

286 series are being republished in Prometheus text format on port 8889, which is what phase 3
will scrape.

### What the chart adds

| | |
| --- | --- |
| `telemetry.enabled` | Off by default. The switch for all of it |
| `telemetry.endpoint` | Point at a collector you already run, with `collector.deploy=false` |
| `telemetry.protocol` | `grpc` or `http/protobuf`. The collector's port is DERIVED from it |
| `telemetry.serviceName` | `service.name`, the label dashboards group by |
| `telemetry.collector.*` | Image, ports, resources, and a full `config` override |

Three guards, each shown to fail:

- **Enabled, with `collector.deploy=false` and no `endpoint`.** Refused. This is the one worth
  having: it is silent otherwise, because the API starts healthy and simply measures nothing.
- **A protocol that is not `grpc` or `http/protobuf`.** Refused, naming the value. `http` is the
  near miss, and the .NET exporter throws on it at startup, so the API crashloops the moment
  telemetry is turned on.
- **The port following the protocol.** Not a guard but the same class of bug removed by
  construction: 4317 for grpc, 4318 for http/protobuf, derived rather than configured, because a
  mismatch fails on every export and not at startup.

The generated config was validated against the real `otelcol-contrib` 0.161.0 binary in all four
shapes it can take (debug on and off, probe filtering on and off) rather than eyeballed.

### Traces and logs exist in order to be dropped

There is no trace store in this phase, and the pipelines for traces and logs still exist. That is
deliberate.

The API sends all three signals unconditionally, because `UseOtlpExporter()` wires logs, metrics
and traces together and the app has no switch for them. The collector registers its receiver **per
signal**: measured against a metrics-only config, `POST /v1/metrics` answered `200` while
`/v1/traces` and `/v1/logs` answered `404`. So a metrics-only collector would make the API retry
and log an export failure for every batch, for ever. A monitoring change that makes the application
noisier is the wrong trade, so the two are accepted and thrown away, and giving them a backend
later changes an exporter rather than a contract.

### Probe traffic was polluting the request metrics

Found by looking at what actually arrived, not by reasoning about it. The first republished metrics
showed:

```
http_route="/health"            12
http_route="/alive"              6
http_route="api/v1/projects"    10
```

Two thirds of the recorded requests were the kubelet. `ServiceDefaults` excludes the health
endpoints from **tracing** and stops there; the metrics instrumentation still counts every probe.
At the chart's probe intervals that is roughly nine requests a minute, forever, on an idle system.

Left alone this does not merely add noise, it **misreports**: the in-app request-rate panel
(phase 4) would show a busy server with nobody on it, and probes are the fastest requests the API
serves, so they pull p50 down and flatter every latency number.

Fixed in the collector with a `filter` processor keyed on the chart's own probe paths, so it is
fixed once for everything downstream and the application is untouched. Verified after deploying:
zero `/health` or `/alive` series, `api/v1/projects` still recorded, and
`otelcol_processor_filter_datapoints_filtered{filter="filter/health_probes"} 8` - the filter is
measurably acting rather than silently matching nothing. `filterHealthProbes: false` turns it off,
which is what you want if you suspect the kubelet itself.

### Known, not yet addressed

- **`kestrel_active_connections` carries `server_address` as a pod IP.** Every pod restart mints a
  new series. Harmless at this retention and restart rate, and worth a `transform` processor before
  retention grows.
- **`http_route` arrives without a leading slash** (`api/v1/projects`) while the health endpoints
  had one. Cosmetic, but dashboards matching on it need to know.
- **The chart's `appVersion` is `0.1.0`, older than the `0.1.4` that serves the health endpoints**,
  while `probes.type` now defaults to `http`. A default install would therefore probe endpoints its
  default image does not serve. Nobody can install with defaults anyway - `image.registry` points
  at a private LAN registry - so this is currently theoretical, and the chart's NOTES now warn on
  exactly that combination rather than on the old, now-false condition. Bumping `appVersion`
  properly means publishing web, migrations and identity at a matching tag.

## 9. Prometheus and Grafana - DONE

Deployed as release 28. `telemetry.enabled` now brings up the collector, Prometheus and Grafana
together, each with its own `deploy` switch so a deployment that already runs one can keep it.

### What it stores and shows

Prometheus scrapes three jobs and answers with real data. Measured after deploying:

```
otel-collector-apps  up   (the application's metrics, republished)
otel-collector       up   (the pipeline's own health)
prometheus           up
1,146 series
```

`honor_labels: true` on the first job is the setting that makes this work, and it is invisible
when wrong. The collector's exporter already stamps `job="agileplanner-api"` from the OTLP
resource; without `honor_labels` Prometheus **overwrites** it with the scrape job's name, so every
service in the deployment would claim to be `otel-collector-apps` and the label every dashboard
groups by would be a constant. It does not error. Verified the right way round: querying
`sum by (job) (http_server_request_duration_seconds_count)` returns `job="agileplanner-api"`.

A fourth job discovers any pod in this namespace carrying `prometheus.io/scrape: "true"`. It has
no targets yet, and it is what makes phase 5 an annotation rather than a scrape-config edit.

### Three dashboards, not four

The spec above lists four. Three shipped, because two of the four had no data to show and a
dashboard of empty panels reads as a broken feature rather than an idle one:

| Dashboard | State |
| --- | --- |
| **AgilePlanner overview** | Real. Golden signals, per-route latency, connection pool, runtime, rate limiting |
| **Telemetry pipeline** | Real. Answers "is the system fine and the monitoring broken" before anything else |
| **Service status** | Real, and grows by itself. Companions appear as targets the moment phase 5 turns their metrics on |
| ~~Companions~~ | Deferred to phase 5. Nothing exposes companion metrics yet |
| ~~PostgreSQL~~ | Deferred to phase 5. Needs the `postgres_exporter` sidecar |

Every query was written against metric names **read off the running deployment**, not from
documentation, which turned up more than expected: Npgsql publishes `db_client_connection_count`
by state and `db_client_connection_max`, so the spec's "connections in use" panel is real rather
than aspirational, and the rate limiter built earlier publishes
`aspnetcore_rate_limiting_requests_total` by result.

The dashboards are **generated** by `agileplanner-core/tools/generate-dashboards.py` rather than
hand-written, because a dashboard is several hundred lines of nested JSON in which a misplaced
brace produces a blank panel and no error. Checked three ways: the JSON is parsed after
generation, re-parsed after the Helm render to prove the ConfigMap round trip is lossless, and all
**44 PromQL queries were validated by `promtool`** by emitting them as recording rules. The
generated `prometheus.yml` was validated by `promtool check config` against the real binary too.

### Security

- **Grafana is not open.** Anonymous access is off by default and the admin password is generated
  once and reused, like every other credential the chart makes. Verified on the live instance:
  `GET /api/datasources` without credentials answers **401**.
- **Prometheus has no `--web.enable-lifecycle`.** It would expose `/-/reload` and `/-/quit`, and
  the reload it buys is already covered by the config checksum restarting the pod.
- **Namespace-scoped RBAC.** Pod discovery uses a `Role`, not a `ClusterRole`, so installing this
  chart cannot enumerate workloads in namespaces it has nothing to do with. The cost is
  node-level metrics (cAdvisor, kubelet), which live behind cluster-scoped `nodes/metrics`. Worth
  having, not worth taking cluster-read by default to get.

### Two things the deployment taught us

**Grafana was OOMKilled on the sizing this spec recommended.** See the corrected table above.

**Grafana updates its own bundled plugins at startup, and then rejects them.** Neither
`GF_ANALYTICS_REPORTING_ENABLED` nor `GF_ANALYTICS_CHECK_FOR_UPDATES` stops it, because those
govern the Grafana *version* check. Observed on first deploy: it downloaded `stackdriver` 12.6.2
over 12.6.1, which changed the files and broke the plugin's signature, so it then refused to load
it with `plugin 'stackdriver' has an modified signature` - an outbound call, a memory spike during
startup and an error on every boot, all for a plugin this deployment has no use for.
`GF_PLUGINS_PREINSTALL_DISABLED=true` is the setting that stops it.

### Known, not yet addressed

- **`db_client_connection_pool_name` carries the connection string as a label**, host, port,
  database and username included, on every connection-pool series. No password, but it is
  deployment topology sitting in a metrics endpoint, which is the "metrics leak more than people
  expect" point of section 5 landing in practice. Both Prometheus and Grafana are authenticated,
  so it is not exposed today; a `transform` processor in the collector would strip it.
- ~~Grafana is not federated with Keycloak~~ **done in phase 3b** (section 10).

## 10. Grafana on the realm - DONE

Deployed as release 30, identity image `0.1.4`. Section 5 asked for Grafana behind the same
Keycloak as everything else, and it now is: "Sign in with Keycloak" beside the local admin form.

### What it took

| Where | Change |
| --- | --- |
| `KeycloakOptions` | `GrafanaClientId` / `GrafanaClientSecret` |
| `KeycloakAdminClient` | `GrafanaClientMappers()` and a `RealmRoleMapper` helper |
| `ProvisionerWorker` | One `EnsureConfidentialClientAsync` call, unconditional |
| Chart | `grafana-oidc-secret` in the telemetry Secret, the same value into the identity Job and into Grafana |

The client is registered **unconditionally**, like ArtifactKeeper's. An unused client costs
nothing, and making it conditional would mean a realm provisioned before telemetry was switched on
could not federate without re-running the Job with different configuration.

### The realm-roles mapper, which is the part that is easy to miss

Keycloak emits realm roles by default, and that is not enough. The built-in mapper on the `roles`
client scope writes `realm_access.roles` into the **access token only** - "Add to ID token" and
"Add to userinfo" are both off. Grafana never sees the access token: it reads the ID token and
calls userinfo. Without an explicit mapper the claim is simply absent from everything Grafana
looks at, `role_attribute_path` yields nothing, and with strict mode on **every sign-in is
refused, including the administrator's** - which reads as Keycloak rejecting you while Keycloak is
issuing a perfectly good token.

So the provisioner adds one, with `id.token.claim` and `userinfo.token.claim` both on. The dot in
`realm_access.roles` is deliberately **not** escaped: Keycloak reads an unescaped dot as nesting,
which is the shape every published example of a Grafana role path assumes.

### The URL split, again

The same one Gitea needs, and worth restating because getting it wrong fails in two different
directions:

| Setting | Points at | Why |
| --- | --- | --- |
| `auth_url` | **Public** `https://keycloak.<domain>` | A browser follows it |
| `token_url`, `api_url` | **Internal** `http://<release>-keycloak:8080` | Grafana's own process calls them, from inside the cluster, where the public name does not resolve and its certificate is not trusted |

Safe because `KC_HOSTNAME` pins the issuer to the public URL whichever address reached Keycloak.
Point all three outward and Grafana cannot redeem the code; point all three inward and the browser
is sent to a name it cannot resolve.

### Admin-only, deliberately

`role_attribute_path` maps the realm `admin` role to Grafana `Admin`, and
`role_attribute_strict` is **on**, so anyone it maps to nothing is refused. That is an access
decision, not a hardening reflex: these dashboards describe the whole deployment, which is the same
reasoning that makes the in-app view system-admin only (section 5). A default of `Viewer` would
hand every realm user - including the seeded `member`/`alice`/`bob` test accounts - a map of the
deployment. Adding `|| 'Viewer'` to the path opens it up for anyone who wants that.

`allow_assign_grafana_admin` stays off. The realm role already grants the highest role that matters
here; Grafana *server* admin is the account that can change authentication itself.

The local admin login form stays too. `oauth_auto_login` would skip straight to Keycloak, which is
tidier right up until the realm is the thing that is broken - and a dashboard is exactly what
somebody wants at that moment.

### Verified

- **The client exists.** `GET .../auth?client_id=grafana` answers **200** with Keycloak's sign-in
  form. Control: a nonexistent client id answers **400, "Client not found"** - so the check
  discriminates rather than passing on anything.
- **The mapper landed**, read back off the realm: `oidc-usermodel-realm-role-mapper`, claim
  `realm_access.roles`, multivalued, in both the ID token and userinfo.
- **The claim is really there.** Keycloak's own `generate-example-id-token` for the grafana client
  and user `admin` returns
  `"realm_access":{"roles":["default-roles-agileplanner","offline_access","admin","uma_authorization"]}`,
  so the role path resolves to `Admin`.
- Grafana's login page offers the Keycloak route, anonymous access still answers **401**, and the
  three dashboards are still provisioned.

An earlier run of that verification reported **no mappers at all**, which was the checking script
and not the deployment: its client-uuid extraction was a greedy regex that matched the last `id`
in the JSON rather than the first. The corrected script finds Gitea's known mapper too, which is
what makes its answer for Grafana worth anything.

### Not verified

**The refusal path.** This realm contains exactly one user, `admin`, who has the role, so there is
nobody here for strict mode to turn away. Creating an account to manufacture a test case is not
something to do unasked. To see it, set `identity.seedMemberUsers=true` (adding `member`, `alice`
and `bob`, none of whom hold `admin`) and sign in as one of them; the expected result is a refusal
rather than a Viewer session.

## 11. The in-app System health tab - DONE

Deployed as release 32, api `0.1.5`, web `0.1.4`. A fourth tab on `SystemSettingsPage`, gated on
`IsSystemAdmin` like the rest of that page and on a system setting of its own.

### One deviation from section 7, and why

Section 7 says the system setting governs "whether the System health tab is offered". Taken
literally that is a chicken and egg: the tab is where the switch lives, so a tab that appears only
once the setting is on leaves nowhere to turn it on from.

So the tab is always present for a system admin, and the SETTING governs what it shows. Off, it
explains itself and offers the switch. That keeps the user's decision - off unless enabled at the
system level - and makes it reachable.

### Four states, four messages

The awkwardness this page exists to handle honestly is that an administrator can switch the view on
and still have nothing to show, because collection is a chart setting read once at startup. So the
API returns the reason with the data, and the reasons are not interchangeable:

| State | What the tab says | Whose problem |
| --- | --- | --- |
| Setting off | "Switched off for this instance", with the switch | The reader's, right there |
| No metrics store | "Telemetry is not enabled on this deployment... set `telemetry.enabled=true`" | A deployment change |
| Configured, not answering | "The metrics store at X is configured but not responding" | Something broken now |
| Working | The numbers | - |

The middle two are one boolean apart in the code and nothing alike to whoever is reading. Collapsing
them sends somebody to enable a feature that is already enabled. There is a **third** message for
the case where the API is exporting but nothing is storing it, which asks for the store rather than
for telemetry.

### Health checks are shown in every state

Deliberately, and it is what stops the tab being blank on a deployment that never turned telemetry
on. "Can this instance reach its database" is the first question an administrator has, it is
already answered by the checks added in phase 1, and it needs no metrics stack. So the checks come
from `HealthCheckService` directly rather than through the pipeline.

### Queried server-side

The browser could query Prometheus directly and `PrometheusQuery` would not exist. That would mean
exposing Prometheus to every administrator's browser: an ingress, a hostname, and an authentication
story for a service that answers arbitrary PromQL about the whole deployment. Going through the API
keeps it on the cluster network, reuses the authentication already in front of the endpoint, and
limits callers to the nine queries the tab needs rather than any query they can compose.

One endpoint returns the whole tab. The panels are read together, the expensive part is reaching
the store at all, and a page that fires eight requests takes eight timeouts to report that the
store is down. The client has a **5 second** timeout on its own pool: this page is opened because
something already feels wrong, and the default 100 seconds would hang it on exactly the deployment
where the monitoring is what is broken.

### No data is not zero

Every metric is nullable end to end, and null means the query returned nothing. There is no 95th
percentile of no requests, and rendering that as `0 ms` tells an administrator the system is fast
when it is merely idle. Zero requests per second is a real zero and shows as one.

Three things turn into "no data" rather than a number:

- an empty Prometheus result
- `NaN`, `+Inf` and `-Inf`, which are what an empty histogram quantile and a divide-by-zero
  actually return, and which Prometheus sends as **strings** in a JSON number slot. Passed through
  they reach the browser and render as "NaN ms" on a health page.
- a connection maximum with no matching in-use count, which alone is configuration rather than a
  measurement

A small error rate is written to two decimals below 1%, because `0.4%` rounded to `0%` reads as "no
errors" - the one reading it must not have.

### Verified

- 16 backend tests and 26 frontend tests, both suites green (680 and 262).
- Three backend mutations shown to fail: passing NaN through, collapsing the "not configured" and
  "not responding" messages into one, and hiding the health checks when telemetry is off.
- Three frontend mutations shown to fail: checking reachability before configuration, rendering a
  missing duration as zero, and treating an unrecognised check status as healthy.
- The **authorization sweep now covers both new endpoints**. Adding them broke
  `ControllerAuthorizationTests` outright, because its miniature container cannot construct
  `HealthCheckService` - abstract, no public constructor - so `GetConstructors().First()` threw and
  the endpoints dropped out of the sweep as an error rather than a pass. Teaching it that one type
  brought them in, and they refuse a caller with no role.
- Live: both endpoints answer **401** unauthenticated, `Telemetry__PrometheusUrl` is set on the API
  pod, and the deployed web bundle contains the tab.

### Not verified

**The rendered tab.** Signing in needs credentials, so the states above are proven by unit tests and
by the API's responses rather than by looking at the page. Worth a glance under System settings.

### Not built

Two panels from section 4 are absent rather than empty, for the same reason two dashboards were:

- **Plugin health** needs the plugin call path instrumented first. Nothing counts plugin calls,
  failures or budget today, so the panel would be decorative.
- **Storage** (PVC usage) needs kubelet metrics, which are behind cluster-scoped `nodes/metrics` -
  deliberately not granted (section 9).

## Sequencing

Each phase is useful alone, which is the test of whether the order is right.

1. ~~**Health endpoints** (section 6)~~ **done** - image 0.1.4, release 22.
2. ~~**Set `OTEL_EXPORTER_OTLP_ENDPOINT`** and deploy the collector~~ **done** - release 24,
   collector 0.161.0 (section 8). The API's existing instrumentation is now worth something.
   Nothing visible yet, by design.
3. ~~**Prometheus and Grafana** as an opt-in bundle~~ **done** - release 28 (section 9). Three
   dashboards, not four: two of them had nothing to show until phase 5.
4. ~~**The in-app System health tab**~~ **done** - release 32 (section 11). Server-side queries,
   four states with four messages, and two panels deferred to phase 5 rather than shipped empty.
5. **Companion metrics**: Keycloak and Gitea are config flags, Postgres is a sidecar, Jenkins is a
   plugin install. Do them in that order, cheapest first.
6. **Alerting**, if wanted. Deliberately last: alerts on metrics nobody has looked at yet are how
   alert fatigue starts.

## Related

- `Specs/ChartDeployment.md` - how companions are deployed and gated
- `Specs/CodeQualityReview.md` B7 - the slots a telemetry plugin would use
- `Specs/FederatedIdentity.md` - the realm Grafana would authenticate against

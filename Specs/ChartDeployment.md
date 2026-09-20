# One chart for the whole stack

> **Status:** Partial - Phases 1 and 2 done. This is the supported way to deploy.

## Status

**Phases 1 and 2 done.** `AgilePlanner.Charts/` holds three charts:

| Chart | State |
|---|---|
| `agileplanner-core` | Every template. Verified against a real k3s cluster |
| `agileplanner-plugins` | Wrapper. Plugin volume, `Plugins__Directory`, restart flag |
| `agileplanner-full` | Wrapper. Same as plugins today - companions land in phase 3 |

Phase 1: chart moved and renamed, core images published to the development ArtifactKeeper at
`0.1.0`, `global.` values so one command works for all three charts, Keycloak reachable by ingress
or NodePort, and the `RequireHttpsMetadata` parity fix without which every API request returned 500.

Phase 2: **`domain`** derives every hostname - the app, Keycloak, and the companions when they
arrive - and `keycloak.url` derives from the same place, so the setting most likely to be got wrong
can no longer disagree with the ingress serving it. **Cloudflare Tunnel** is a value away, with the
hostname/service mapping printed after install because token-based tunnels keep their routing in the
dashboard.

Phase 3: all four companions are templated; **Gitea is the one deployed and signing in against the
realm on a real cluster** -
which validates the pattern the other three copy: one generated secret reaching both the identity
provisioner and the companion, a hostname derived from `domain`, the discovery URL split between the
public authorization endpoint and the in-cluster backchannel, and hook ordering that puts the OIDC
Job after the provisioner that creates its client.

Four bugs were found by deploying it rather than by rendering it, all in hook mechanics:

- the scripts ConfigMap was an ordinary resource, so the hook Jobs mounting it hung in
  `ContainerCreating` until they timed out;
- the database Job ran `pre-install`, where the bundled Postgres and its Secret do not exist yet -
  the chart had already solved this for the migration Job and the pattern was not followed;
- the OIDC Job's weight put it before the identity provisioner, so it would have registered a login
  source for a client that did not exist - failing at somebody's first sign-in rather than at
  install;
- `keycloak.internalUrl` read raw values that had become a global flag and a derived value, so it
  resolved to an empty string.

The last one is worth a rule rather than a fix: **adding a helper means auditing for raw reads of
the value it replaced.** A script that walks every template and helper looking for them found it,
and is the check to re-run whenever another helper is added.

The other three are now templated, and each of them said something about the pattern rather than
merely repeating it:

- **Wiki.js** needs two Jobs, not one, and they are strictly ordered - the wizard has to be finished
  before there is an account the OIDC Job can authenticate as. It gets no volume, because everything
  it owns lives in its database.
- **Jenkins** needs none. Its oauth2-proxy authenticates every request in front of it, which is the
  option in "Reducing the customization" that *deletes* the configuration rather than moving it. The
  cost is a rule the chart must not break: the proxy is the only route in. Jenkins believes the
  `X-Forwarded-*` identity headers it is sent, so a second route to port 8080 would not be a
  shortcut past the proxy - it would be the authentication removed. The ingress therefore points at
  the proxy Service, and the note is in the template beside it.
- **Mattermost** needs none either, reading `MM_*` env. Its one wrinkle is that it wants a single
  connection *string* with the password inside it, where every other companion takes discrete parts
  it can read from a Secret. Rendering that string in the template would mean asking
  `agileplanner.stablePassword` for the password a second time - and on a first install, with no
  Secret to read back, that call returns a fresh random value and the datasource would carry a
  password the database does not have. Kubernetes' own `$(VAR)` expansion assembles it in the
  container instead, from the same Secret key Wiki.js and the database Jobs already use.

The near-miss is the one worth keeping: it is the same shape as the phase-3 bugs above - a template
that renders cleanly, deploys cleanly, and fails somewhere unrelated. **A helper that generates
anything must be called once per value, and the result passed around; a second call is a second
value.** The helper's own comment says so, which is how it was caught.

Phase 4: **ArtifactKeeper**, and with it the point of the exercise - enabling it also *configures*
the app to use it. `plugins.feed` and `plugins.catalog` derive from the deployed registry, because
they are the pair that has to be set together or not at all: a catalog says what exists and a feed
provides the bytes, so half-configured lists plugins that cannot be installed, or installs nothing
that can be seen. One switch rather than two more things to type.

Three things it forced that the other companions did not:

- **A companion that is three services on one origin.** The registry backend owns `/api`, `/nuget`,
  `/npm`, `/v2`, `/health` and `/metrics`; the web UI answers everything else; and `catalog.json` is
  served by a few lines of nginx, because a catalog is a static document and ArtifactKeeper hosts
  packages rather than arbitrary files. `companion-ingress.yaml` now carries a list of backends per
  route instead of one. The split fails *quietly* if it is wrong - the UI is a single-page app, so
  it answers any unmatched path with its own index.html and a 200, and a NuGet client gets HTML with
  a success code.
- **The seed has nowhere to read from.** Compose mounts a host directory; a cluster has no
  equivalent worth having. It therefore takes an *image* carrying the packages, which
  [ArtifactKeeperDeployment.md](ArtifactKeeperDeployment.md) already named as the better end state.
  That image does not exist yet, so the seed is off by default and the registry deploys empty, with
  NOTES.txt giving the `dotnet nuget push` route. **This is the one part of phase 4 that is not
  finished**, and it is finished in the other repository, not this one.
- **Nobody was reading the notes.** Helm renders only the TOP-LEVEL chart's NOTES.txt, so everything
  the chart had to say - reach it here, the registry is empty, a tunnel needs a rule per host - was
  silent for anyone installing `agileplanner-plugins` or `agileplanner-full`, which is most people.
  Checked rather than assumed, and it printed nothing at all. The text is now a named template that
  all three charts call.

Then a runtime one, found by deploying: **ArtifactKeeper exits if `JWT_SECRET` is under 32
characters, and `agileplanner.stablePassword` generates 24.** The interesting part is not the
number - it is that the fix could not be "generate more". The short secret was already STORED, and
the helper's whole purpose is to read a stored value back so upgrades do not rotate credentials, so
a longer default alone would have been a no-op on precisely the cluster that was failing.

`length` is therefore a MINIMUM as well as a size: a stored value below it is replaced. That keeps
the guarantee that matters (nothing rotates on an ordinary upgrade) while making a raised
requirement actually take effect once. An explicit `jwtSecret` under 32 now fails at install with
the value named, since that path bypasses generation entirely.

A third consequence, worth its own line: **rotating a Secret does not restart anything.** Env from a
`secretKeyRef` resolves when the container is created, so the corrected secret would have sat beside
a pod still running the old one - an upgrade that fixes the problem and appears not to. The registry
Deployment now carries a `checksum/companion-secret` annotation, which is the mechanism the API
already used for the connection string and should have been copied with the pattern.

One more from the same deployment, and the most instructive: the setup Job failed with
**"could not create repository 'nuget-local'"** and nothing else. Every distinguishable cause -
already exists, payload rejected, insufficient permissions - collapsed into that one sentence,
because `curl -sf` prints no body on an error status. The first fix was therefore not a fix at all
but a diagnostic: report the HTTP status, the response, and the request. The real cause then named
itself in one line - `missing field \`key\``, HTTP 400.

That is a rule worth keeping: **a one-shot's error message is the only thing anyone will ever see of
it.** These Jobs run unattended in a cluster; the pod log is the entire interface. Swallowing the
response to keep the happy path tidy trades a minute of writing for an unbounded amount of guessing.

The cause is worth its own note, because it will happen again: **both deployments pin ArtifactKeeper
at `latest`.** The chart had not changed; the registry had. A newer build made `key` required, and a
request that was correct when the compose bundle was written became a 400 on a chart nobody had
touched. `key` is the URL slug, so it must equal the repository name the feed URL is built from -
which is now stated where it is sent. The tag is flagged as a hazard in values.yaml and should be
pinned to a verified version; a third-party API is a contract, and tracking a moving tag is
consuming a contract that can be rewritten without notice.

## Phase 4, as deployed

The registry runs, the plugins are published, and the API can install them from inside the cluster -
verified by walking the installer's own chain from a pod: catalog 200, feed index 200 anonymously,
`PackageBaseAddress` resolving to the Service address, version list 200, and a .nupkg downloading.

Getting there took SIX failures, and every one had the same cause: **ArtifactKeeper is pinned at
`latest`, and the running build is not the one the compose bundle was written against.**

| Symptom | Cause |
|---|---|
| `missing field \`key\`` | Repository create gained a required URL-slug field |
| `missing field \`repo_type\`` | And a required local/proxy/group discriminator |
| Traefik "no server available" | The web image became Next.js on 3000; compose proxies to 80 |
| `Invalid scopes: openid,email,profile` | Scope is space-delimited; the comma form is no longer split |
| Feed 401 to the app | `public` renamed to `is_public`; unknown fields are IGNORED, default private |
| Plugin download unreachable | The service index is built from `AK_EXTERNAL_URL`, not from the request |

Three of those deserve keeping as rules rather than fixes.

**A one-shot's error message is the only thing anyone sees of it.** The setup Job failed with
"could not create repository" and nothing else, because `curl -sf` discards the body. The first
change was not a fix but a diagnostic - print the status, the response, and the request - and the
cause then named itself in one line. These Jobs run unattended; the pod log is the entire interface.

**A silent default is worse than a rejected field.** `public: true` was neither honoured nor
refused, so the repository was created successfully and privately, and the symptom surfaced in a
different service as an empty plugin list. The script now ASSERTS the outcome it wanted - it reads
`is_public` back and repairs it - because the request succeeding proved nothing. That assertion also
repairs installs made before the rename, which a create-only script never would.

**An "external URL" is not always external.** `AK_EXTERNAL_URL` decides the absolute addresses in
the NuGet service index, and the index is what the API resolves `PackageBaseAddress` from before
downloading. Set to the public host it hands every in-cluster consumer a name that does not resolve
and a certificate it would not trust - the feed reads fine and every install fails at the last step.
It is therefore set INWARD, with the browser-facing callback carried separately by
`OIDC_REDIRECT_URI`. The cost, stated in NOTES.txt, is that publishing goes through a port-forward
with the push endpoint given explicitly.

**Decided: the chart ships the registry EMPTY and fully wired, and publishes nothing into it.**

The alternative - packaging the plugins with the chart - forces a version policy the chart has no
business choosing. Newest-only removes the ability to roll back, which the pointer design exists to
support; every-version ships 53 packages and 45MB that most deployments never install. That choice
belongs to whoever publishes. So the chart provides the pipe: a registry, an anonymously-readable
feed, a catalog URL, a plugins volume, and the app already pointed at all of them.

One consequence had to be handled: with nothing published, the catalog URL 404s, and the reader
records the source as UNREADABLE WITH AN ERROR - so a correctly configured install reports a broken
catalog. The chart now places a valid EMPTY catalog when the volume has none, so the Plugins page
says "nothing published" rather than "cannot read". It is guarded by a file test, never `cp -n`,
because overwriting a real catalog would silently un-offer every plugin at the next pod restart.
Both paths were verified on the cluster: the existing 42KB catalog survived an upgrade untouched,
and a fresh volume received the empty default.

**Consequence for third parties, stated plainly:** The chart deploys the registry
empty and publishes nothing into it, which is correct - but the three ways to fill it are not
equally available. Bringing your own feed and catalog works for anyone. A seed image is the intended
answer and the chart already consumes it, but no such image is published. Building from source is
blocked for outsiders: `AgilePlanner.PluginSdk.Data`, which every plugin compiles against, is not on
nuget.org and lives only on the development feed (verified: nuget.org answers 404).

So `agileplanner-full` currently delivers a working plugin SYSTEM with an empty registry, and the
README now says exactly that rather than implying the plugins arrive with it. Closing the gap is two
pieces of work in the OTHER repositories, not this one: publish the contract packages somewhere
public, and publish a seed image carrying the plugin packages and catalog.

The certificate has TWO victims, which is worth stating together because they look unrelated. A
self-signed ingress certificate stops the registry's pods fetching OIDC discovery, AND it stops a
BROWSER making the SPA's direct-grant call to Keycloak - the latter presenting as a failed app login
with correct credentials and every pod healthy, until someone visits the Keycloak URL once and
accepts the warning. Neither failure mentions certificates anywhere. Both notes now say so.

The unresolved one is **registry SSO**. Unlike Gitea and Wiki.js, which accept the endpoints they
are handed, ArtifactKeeper validates the issuer - and the `iss` on a token is the public URL even
for a token fetched over the cluster network (measured). So the public Keycloak URL must resolve
from the pods AND present a certificate they trust. `hostAliases` solves the first half; a
hosts-file name with Traefik's self-signed certificate cannot solve the second. Local admin is the
documented way in until the ingress has a trusted certificate. This does not block the feed, which
is read anonymously.

Both ArtifactKeeper images are now PINNED BY DIGEST, which is the only durable fix for the class
above - a tag is a name the publisher may reassign, a digest is the bytes. `tag` is kept beside it
for reference and ignored while a digest is set, so tracking the tag again is a deliberate act
rather than the default. The pinned digests are the ones the stack was verified against end to end.

The single-node caveat: a digest read from a running pod is what containerd resolved for THIS
architecture. On a mixed-architecture cluster, pin the multi-arch index digest from the registry
instead, or the image will not pull on nodes of another architecture. One node, one architecture
here (Specs/Deployments.md), so this is a note rather than a problem.

The rendering bug worth recording: the seed's init container copied `/packages/. → /packages/`,
because the value naming the source path and the mount receiving it defaulted to the same thing. An
empty volume mounted over the image's own packages hides them, so the copy reads what it just wrote
and exits 0 having published nothing. Reading the rendered Job caught it; a lint would not have.

Next: phase 5 - the catalog hosted in Gitea.

## Mattermost removed (August 2026)

Gone from the charts, the compose bundle, the AppHost, the provisioner and the plugin repository.

It cost five workarounds, every one of them in identity: a numeric `mattermost_id` computed by
FNV-1a because its GitLab-style SSO demanded an integer and Keycloak's subject is a UUID; the realm
attribute backfill that existed to give that id to users the provisioner had not created; the realm's
unmanaged-attributes setting; `admin` renamed to `sysadmin` because Mattermost reserves the route;
and a scope that had to omit `openid` or it would reroute to a provider it does not register.

The judgement was that chat and calls did not justify that, particularly ahead of a public release
where the documentation would have had to explain all of it. Two things made it easier: the app's
own feature was only handle lookup and a deep link — not chat — and it authenticated as a service
account, so none of the SSO machinery was needed by the feature itself.

What went with it: the Team page's contact chips, the `IMemberContactProvider` seam (which lived in
the plugin, not the SDK), `mattermostdb`, and the sixth Keycloak client. What stayed: the attribute
backfill and the unmanaged-attributes setting, both still required by `gitea_username`.

Chat may return — see [NextcloudDeployment.md](NextcloudDeployment.md). The seam it would plug into
is a plugin implementing a provider interface, not a change to core.

## The goal, stated as a test

```
helm install agileplanner ./agileplanner -f my-values.yaml
```

should produce what this produces:

```
./install.sh --with all --tunnel
```

That is: the API and web UI, Postgres, Keycloak with the realm and every client provisioned, Gitea,
Wiki.js, Jenkins (with its oauth2-proxy), Mattermost, ArtifactKeeper seeded with the first-party
plugin packages **available but not installed**, and optionally a Cloudflare Tunnel making the lot
reachable.

The compose bundle is the specification. Where this document is vague, `compose.yaml` and
`compose.<name>.yaml` are the answer - they already encode every environment variable, volume and
dependency each service needs.

## Move the existing chart; do not rewrite it

`AgilePlanner/charts/agileplanner` is small, but what it encodes is not obvious and was paid for:

- **The Keycloak URL trap** ([Deployments.md](Deployments.md)) - the issuer a browser sees and the
  issuer the API validates must be the same string, and getting it wrong produces logins that
  half-work.
- **Startup order** - migrations before the API, identity provisioning after Keycloak.
- **Secrets generated once**, via a `lookup` of the chart's own Secret, so an upgrade does not
  rotate the Postgres password out from under the data.
- **Health probes were TCP** because `Production` turned `/health` and `/alive` off. No longer
  true as of image 0.1.4: both are served in every environment, reduced to the aggregate status,
  and `probes.type` defaults to `http` (`Specs/Telemetry.md` section 6). Kept here because the
  chart still carries the tcp path, and an image older than 0.1.4 needs it.
- Both a generic `Ingress` and a Traefik `IngressRoute`.

Rewriting from scratch re-earns those bugs one at a time. **Move it, then grow it.** Leave a short
`AgilePlanner/charts/README.md` pointing at the new location so the old path is not a dead end.

## The precondition: images must be published

The single biggest difference between the two deployments, and it is not a chart feature - it is a
prerequisite.

`compose.yaml` **builds** four images locally: `agileplanner-api`, `agileplanner-web`,
`agileplanner-migrations`, `agileplanner-identity`. Helm cannot build anything. Every image the
chart names must already exist in a registry the cluster can pull from.

The companions are already right: they reference `${AGP_COMPANION_PREFIX}agileplanner-jenkins:tag`
and friends, published from `AgilePlanner.Plugins`, precisely because a `build:` context pointing
into another repository made deploying from one checkout fail. That pattern maps directly onto Helm
values (`image.repository`, `image.tag`), so companions need no rethink.

### Where they live: the development instance, for now

**Decided: publish to the development ArtifactKeeper's `docker-local` and point the chart there.**
`image.registry` is a value, so this is a default rather than a commitment, and it unblocks every
phase below without first setting up public publishing.

What that leaves open, to be settled before anyone outside this workspace installs the chart:

- **It is not reachable from anywhere else.** The development instance is a LAN address
  (`192.168.0.194:30080`), over plain HTTP. Fine for a cluster on the same network, useless for
  anyone else, so a public or per-operator registry is still required eventually.
- **A private registry needs an `imagePullSecret`.** The chart should support one from the start
  rather than discovering it when the first authenticated registry appears.
- **The chicken and egg is real but not urgent.** ArtifactKeeper is deployed *by this chart*, so a
  chart that pulled its own images from the ArtifactKeeper it is about to create could not perform a
  first install. Using the *development* instance sidesteps it entirely - that instance already
  exists and is not the one the chart deploys. It becomes a live question only if the deployed
  ArtifactKeeper is ever made the default source, which this recommends against.

## Parity with the compose bundle

The compose `environment:` blocks are the contract this chart has to meet, so they were diffed
key-by-key rather than read. Values differ by deployment on purpose; a KEY set in one place and not
the other is either a deliberate difference or a bug, and the point of this section is that nobody
has to work out which one at three in the morning.

Diffed at phase 1. `web` and `migrations` are **identical**. The rest:

| Service | Keys only in compose | Verdict |
|---|---|---|
| api | `Plugins__Directory`, `Plugins__Feed`, `Plugins__Catalogs__0`, `Plugins__RestartSupervised` | **Gap** - the chart has no plugin support at all |
| identity | the five `Keycloak__*ClientSecret` values | Expected until phase 3, but must land with it |
| keycloak | `KC_DB`, `KC_DB_URL`, `KC_DB_USERNAME`, `KC_DB_PASSWORD` | **Gap** - the chart's Keycloak keeps its realm in dev-mode H2 |
| keycloak | `KC_HEALTH_ENABLED` | Deliberate - the chart uses a TCP probe instead |
| postgres | `KEYCLOAK_DB` | Follows from the H2 gap; no second database is needed until Keycloak uses Postgres |
| postgres | *(chart only)* `PGDATA` | Deliberate - the chart mounts a subPath, which the image needs told about |

### The api gap: no plugins

`Plugins__Directory` is unset and there is no volume for it, so **installing a plugin fails with
"No plugins directory is configured"**. Plugins that shipped in the image still load - they come
from the content root - so nothing looks broken until somebody tries to install one.

`Plugins__Feed` and `Plugins__Catalogs__0` are phase 4, and follow ArtifactKeeper. But
`Plugins__Directory` plus a small PVC is worth doing sooner: without it the chart cannot install a
plugin from any source, including a catalog someone configures by hand.

`Plugins__RestartSupervised` is the whole of
[LivePluginLoading.md](LivePluginLoading.md) Part 2 - compose sets it, the chart does not, which is
exactly why the Restart button appears in one deployment and not the other.

### The keycloak gap: an evaluation-grade identity store

The chart runs `start-dev` with the embedded H2 database; compose runs Keycloak against Postgres
with its own database, created by `create-db.sh`. `values.yaml` is honest about this
("TESTING/DEMO ONLY"), and [Deployments.md](Deployments.md) already tells option 1 not to copy it.

It is called out here because the consequence is easy to miss: **the realm lives in a container's
embedded database.** Persistence is on by default so it survives a restart, but this is not a
configuration anyone should keep users in. Bringing the chart to compose's standard means
`KC_DB=postgres` pointed at the bundled or external Postgres, plus a Keycloak database - the same
two things compose already does.

Worth deciding deliberately rather than drifting: either the chart's Keycloak is explicitly
evaluation-only and says so at install time, or it is brought to parity. The current state is the
third option, where it looks production-shaped and is not.

### How this was found, and how to repeat it

A key-set diff of the two, in `scratchpad/parity.py` during phase 1: parse `environment:` blocks
out of `compose.yaml`, render the chart with `helm template`, and compare per service. Worth
re-running whenever either side gains a variable - it took seconds and found the one bug that had
been costing hours.

That bug, for the record, was `Authentication__Schemes__Bearer__RequireHttpsMetadata`. Compose has
always set it; the chart never did. The API resolves Keycloak's metadata over the in-cluster HTTP
Service, JwtBearer refuses a non-HTTPS authority outside Development, and it throws inside the
authentication middleware - so **every** request returned 500 before reaching routing, including
unauthenticated ones and nonexistent paths. It looked like a broken API, then like a permissions
problem, and was neither. The chart now emits the flag only when the internal URL is genuinely
plain HTTP.

## Three charts, one set of templates

Wanted: three things somebody can install, each a superset of the last.

| Chart | Contents |
|---|---|
| `agileplanner-core` | The app: API, web, Postgres, Keycloak, jobs, ingress |
| `agileplanner-plugins` | Core, plus a plugin volume wired up and the restart button enabled |
| `agileplanner-full` | The above, plus the companions and a feed the first-party plugins are published to - **available, nothing installed** |

### The constraint that decides the design

**A subchart cannot modify its parent's templates, and a parent cannot patch a subchart's.** The
plugin volume, the `Plugins__Directory` variable and the volume mount all belong on the CORE API
Deployment. So `agileplanner-plugins` cannot add them by wrapping core - it can only turn on
something core already knows how to render.

That rules out the obvious reading of "three charts" (three independent template sets, each adding
resources to the last). What is left is better anyway:

- **One chart holds every template**, with each layer behind a flag - which is what the chart
  already does for `postgres.deploy`, `keycloak.deploy` and `identity.provision`.
- **The other two are thin wrappers** that depend on it and supply values.

Duplicating templates across three charts is the alternative, and it is the thing that guarantees
they drift. One template, three presets.

### Shape

```
AgilePlanner.Charts/
  agileplanner-core/        every template; plugins and companions default OFF
  agileplanner-plugins/     Chart.yaml: dependency on core. values: plugins.enabled=true
  agileplanner-full/        Chart.yaml: dependency on core. values: plugins + companions + seeding
```

`agileplanner-full` depends on **core**, not on `agileplanner-plugins`. Chaining wrappers means two
levels of value namespacing for no benefit, since the wrapper contributes values rather than
resources.

### The decision this forces: how values are named

With a dependency, a user's settings have to be addressed to the subchart:

```sh
helm install agp ./agileplanner-full --set agileplanner-core.host=planner.local
```

That prefix is ugly, and it is on every flag of every install command and every values file. Two
ways out, and this is worth deciding once because it is hard to change later:

| | How it looks | Cost |
|---|---|---|
| **A. Prefixed** (do nothing) | `--set agileplanner-core.host=…` | Honest and standard; verbose, and every doc and example carries the prefix |
| **B. `global.`** | `--set global.host=…` | Helm passes `global` to every subchart unchanged, so one name works at any layer. Needs core's templates taught to read `global.x` with a fallback to `.Values.x` |

**B is recommended.** The prefix in A is not just cosmetic: it means the install command differs
depending on which of the three charts you picked, so no example works across them and every
support answer has to ask which chart you are on first. B keeps one vocabulary for all three, at
the cost of a `coalesce` in the helpers for the handful of values a user actually sets - `host`,
`image.registry`, `keycloak.url`, and the deploy flags.

### What each layer switches on

**core** - unchanged from today, with plugins and companions off.

**plugins** - `plugins.enabled=true`, which renders:
- a PVC for installed plugins,
- `Plugins__Directory` and the volume mount on the API,
- `Plugins__RestartSupervised=true`, so the Restart button appears
  ([LivePluginLoading.md](LivePluginLoading.md) Part 2).

No feed and no catalog: this layer is for somebody who has their own, or who will configure one in
the app. It is the smallest thing that makes plugin installation *possible*.

**full** - the companions, ArtifactKeeper, and the seed Jobs, with `Plugins__Feed` and
`Plugins__Catalogs__0` pointed at the in-cluster registry. Plugins are **published, not installed**,
so the install path is exercised by whoever deploys it rather than bypassed - the same rule the
compose bundle already follows.

### One dependency worth naming early

The intent for `full` is that the catalog is served from **Gitea**, with ArtifactKeeper holding the
packages. That is the "catalog in Gitea" work described later in this document, and it is now on
`full`'s critical path rather than being a nice-to-have.

`full` should not block on it. Ship it first with the catalog as a generic artifact in
ArtifactKeeper - which works today and is what compose does - and move the catalog to Gitea when
that work lands. The values change; the layering does not.

## Shape: one chart, companions behind flags

```
AgilePlanner.Charts/
  agileplanner/
    Chart.yaml
    values.yaml
    templates/
      _helpers.tpl
      core/           api, web, postgres, keycloak, secrets, jobs, ingress
      gitea/          deployment, service, pvc, db, oidc-setup job
      wikijs/         …
      jenkins/        … plus oauth2-proxy
      mattermost/     …
      artifactkeeper/ … plus setup + seed jobs
      cloudflared/    deployment, secret
    README.md
```

Each companion is guarded by `companions.<name>.enabled`, mirroring `--with` / `--without`. Off by
default, exactly as `install.sh` treats them.

### Our own templates, not upstream subcharts

Gitea, Jenkins, Mattermost and Wiki.js all publish charts. Not using them is a deliberate choice:

| | Upstream subcharts | Thin templates of our own |
|---|---|---|
| Effort now | Lower | Moderate - but the contract is already written in `compose.<name>.yaml` |
| Surface | Large: HA, agents, autoscaling, ingress opinions - all of which we have just decided we do not want | Exactly what one node needs |
| OIDC wiring | Inject through each chart's own values shape, five different shapes | One shape, ours |
| Parity with compose | Approximate, and drifts | Exact, because it is the same environment |
| Upgrades | Theirs, and their breaking changes | Ours |

The deciding argument is parity: the goal is "the same as `install.sh --with all`", not "a
best-practice Gitea deployment". A thin Deployment + Service + PVC per companion, carrying the
environment already proven in compose, is smaller *and* closer to the target. The cost - owning
upgrades to five third-party services - is real and should be stated in the chart's README.

## Routing, and why Kubernetes changes the default

Compose offers **port routing** (one hostname, a port per companion) and **host routing** (a
hostname each). In Kubernetes, Ingress routes by Host header, so host routing is the only sensible
default and the port mode does not carry over.

- `global.domain: example.com` gives `agp.example.com`, `gitea.example.com`, `jenkins.example.com`,
  and so on, each overridable.
- **Path routing is not offered.** Jenkins and Gitea both assume they own their root or need
  matching base-URL configuration, and getting it half-right produces broken redirects rather than
  an obvious failure.

### Two ways out of the cluster, and the tunnel is the easy one

1. **Ingress** - `ingress.enabled`, a class, TLS from cert-manager or the operator. What the chart
   does today.
2. **Cloudflare Tunnel** - a `cloudflared` Deployment with the token in a Secret. It dials **out**,
   so there is no Ingress, no LoadBalancer, no port forwarding and no certificate to obtain.

The tunnel is genuinely simpler here than in compose: there is no Caddy to configure, because the
tunnel maps each public hostname straight to an in-cluster Service. For someone standing this up to
show colleagues, it is the shortest path to a working URL.

Both must be selectable and neither should be mandatory - a cluster with its own ingress controller
wants (1), and someone on a laptop k3s wants (2).

## Identity: the part that must not be hand-wired

`identityProvisioner` already creates the realm, the clients and their redirect URIs, and the chart
already runs it as a Job. What compose does with `.env` - generate five client secrets once and hand
the same value to both Keycloak and the companion - the chart must do with a Secret.

Recommendation: **pre-generate every secret in the chart's own Secret** (the existing generate-once
`lookup` pattern), then pass them to the provisioner Job and to each companion. That keeps one
source of truth and matches compose exactly, rather than having the Job invent secrets and write
them back, which is a second write path and a second failure mode.

⚠️ **`lookup` returns nothing during `helm template`.** Under Argo CD, Flux, or any
render-then-apply flow, generate-once silently becomes generate-every-time, which rotates the
Postgres password against existing data. The chart must either detect that case and refuse, or
require explicitly-supplied secrets when rendering offline. Worth solving before the first GitOps
user finds it.

## Ordering without `depends_on`

Compose has `depends_on` with health conditions. Helm has no ordering except hooks, so:

| Step | Mechanism |
|---|---|
| Postgres, Keycloak | Ordinary Deployments with readiness probes |
| Wait for them | `initContainers` on the things that need them - more robust than hook ordering, and self-healing on restart |
| Migrations | Job, `pre-install`/`pre-upgrade` hook, must complete before the API starts |
| Identity provisioning | Job after Keycloak is ready, before companions |
| Companion one-shot setup (`gitea-oidc-setup`, `wikijs-setup`, ArtifactKeeper repo creation) | Jobs, hook-weighted after their service is ready |

The compose bundle's `companions/*.sh` scripts are the logic; they should be reused as-is in
ConfigMaps rather than rewritten, so the two deployments cannot drift.

## ArtifactKeeper and the plugin feed

Three pieces, all of which exist in compose form:

1. **Deploy it** - `compose.artifactkeeper.yaml` translated, sharing the same Postgres.
2. **Create its repositories** - `artifactkeeper-setup.sh` as a Job: `nuget-local`, `generic-local`,
   `docker-local`.
3. **Seed the plugins** - `artifactkeeper-seed.sh` as a Job, publishing the six packages and the
   catalog, **available and uninstalled**, so the install flow is exercised rather than bypassed.

Then `Plugins__Feed` and `Plugins__Catalogs__0` point at the in-cluster Service DNS.

**Where the packages come from is the open part.** Compose mounts `./plugins` from the checkout. A
Job in a cluster has no checkout. Options: bake the packages into a small `agileplanner-plugin-seed`
image published alongside the others (recommended - it versions with them), or have the Job fetch a
release archive over HTTP (fewer images, one more network dependency).

## The companion setup services, and reducing them

Noted as a concern rather than a change: these are acceptable for now, and worth not accumulating
more of. Recording the shape so the direction is deliberate.

### It is three of five, and the other two show the alternatives

| Companion | How it is configured | Setup service? |
|---|---|---|
| Mattermost | `MM_*` environment variables | **None** |
| Jenkins | Plugins baked into the image; auth by an oauth2-proxy in front of it | **None** |
| Gitea | `gitea admin auth add-oauth` after boot | `gitea-oidc-setup.sh` |
| Wiki.js | First-run wizard, then a GraphQL call to add the OIDC strategy | `wikijs-setup.sh`, `wikijs-oidc-setup.sh` |
| ArtifactKeeper | Repositories created over its API | `artifactkeeper-setup.sh` |

(`artifactkeeper-seed.sh` is a different thing and should not be counted here: it publishes plugin
packages, which is *data*, not configuration. It would exist however the services were configured.)

### The root cause is the same in all three

**Those products keep their configuration in their database, not in files or environment
variables.** A Gitea login source is a row. A Wiki.js authentication strategy is a row. An
ArtifactKeeper repository is a row. There is no declarative surface to point at, so the only way to
express "this instance federates with our Keycloak" is to talk to the running service.

That is why the two without setup services do not need one: Mattermost reads env, and Jenkins gets
its plugins at image-build time and delegates auth to a proxy rather than configuring its own.

So the scripts are not incidental complexity anyone chose - but the shape of the answer is fixed by
each product, which means each option below applies to some companions and not others.

### Four ways to reduce it

**1. Environment or file configuration wherever the product supports it.** Already the policy;
Mattermost is the proof. Worth re-checking each companion on major upgrades, because products do
grow declarative configuration - Wiki.js 3.x in particular is a different shape from 2.x.

**2. Bake it into the image.** Already done for Jenkins plugins, and it does not generalise to the
other three: their configuration lives in a database on a separate volume, so an image cannot carry
it. Not a lever for Gitea or Wiki.js.

**3. Authenticate at the proxy instead of in the app.** This is the interesting one, because it
does not just move the configuration - it deletes it. Jenkins already works this way, and Gitea
supports the same pattern natively (`ENABLE_REVERSE_PROXY_AUTHENTICATION`, settable through
`GITEA__service__*` environment variables), which would replace `gitea-oidc-setup.sh` with two env
vars.

Not free, and the trade should be made with eyes open:

- The app trusts a header, so the proxy must be the **only** route to it. A second path in - a
  port-forward, another Ingress, a NodePort someone adds later - is an authentication bypass, not a
  misconfiguration.
- Identity gets thinner. Gitea uses the account for commit authorship and permissions, and
  header-based auth gives it a username rather than a full OIDC identity, so group and email
  mapping need thought.
- It changes what "log out" means, which is now the proxy's business rather than the app's.

Worth prototyping for Gitea specifically. Wiki.js has no equivalent this document can claim without
checking, and that check is part of the work rather than an assumption.

**4. Let the plugin configure its own companion.** The longest-term option, and the one that
addresses the actual irritation: *today the deployment configures a companion so that a plugin will
work, which means the plugin only really works against a companion this deployment created.*
Somebody who already runs Gitea gets a plugin that expects wiring nobody did.

[PluginInstallation.md](PluginInstallation.md) already has most of the pieces - a plugin declares
the service it needs, and "checking reachability is the plugin's job". The missing step is letting a
plugin say *what is missing* and, with an administrator's consent and credentials, *fix it*.

That would move this configuration out of the deployment entirely and make plugins work against
services they did not provision - which is the more valuable outcome, and the reason to prefer this
direction over polishing the scripts.

It also has the sharpest security question in this document: a plugin that can configure Gitea holds
Gitea admin credentials. That is a larger grant than anything in the current capability model, and it
would need to be an explicit, separately-approved capability rather than something an install
quietly acquires.

### Recommendation

**Keep the setup services for the chart's first pass.** They are idempotent, they run on every
`compose up`, and the compose bundle proves them. Porting them as Jobs is known work; replacing them
is not, and doing both at once means a chart that fails for reasons nobody can separate.

Then, in order:

1. Re-check each companion for declarative configuration on its next major version (cheap, ongoing).
2. Prototype reverse-proxy authentication for Gitea, and delete `gitea-oidc-setup.sh` if it holds.
3. Treat "a plugin can set up the service it depends on" as its own spec, with the credential
   question answered first.

**What not to do in the meantime:** add a sixth companion with a bespoke setup script shaped
differently from the other three. If another arrives, it copies the existing pattern - wait for
ready, check before writing, exit 0 when already done - so that whatever replaces them replaces one
thing rather than five.

## Later: the catalog in Gitea instead of a generic artifact

Wanted, and worth designing now even if built later.

Today the catalog is a file in ArtifactKeeper's `generic-local`, replaced by delete-then-upload
because generic artifacts are immutable. That works and has two irritations: replacing it is a
two-step dance, and there is no history of what changed.

A catalog served from a Gitea repository fixes both - it becomes a normal file with commits, diffs,
review and a raw URL - and publishing becomes a commit rather than a delete-and-upload.

What it needs:

- A repository, created and seeded by a Job (the same pattern as the other companion setup jobs).
- A raw URL the API can read. Inside a cluster a public repository is reasonable; if it is private,
  the API needs a token, and a catalog URL that requires a credential is a new thing for
  `PluginCatalogReader` to handle.
- The publishing step in `AgilePlanner.Plugins` commits instead of uploading.

Two things to weigh before committing to it:

- **A catalog is a trust boundary** ([PluginInstallation.md](PluginInstallation.md)). Moving it into
  a service where any repository writer can edit it changes who can offer this server code. That may
  be fine - it is the same people - but it should be a decision, not a side effect of convenience.
- **It couples two companions.** Browsing plugins would stop working when Gitea is down, where today
  it depends on ArtifactKeeper, which is also where the packages live. Depending on the thing that
  holds the bytes is different from depending on a second service that does not.

## Deliberately not doing

- **Multi-node or HA.** Settled in [Deployments.md](Deployments.md): one node, one replica. PVCs are
  `ReadWriteOnce` and that is sufficient.
- **Backups.** Still unsolved everywhere, and a chart that looked like it handled them would be
  worse than one that plainly does not.
- **Building images in-cluster.** See the precondition above.
- **Replacing the compose bundle.** Both stay. Compose remains the recommended starting point; this
  is for people who already have Kubernetes.

## Phasing

Each phase is installable on its own.

| Phase | Deliverable |
|---|---|
| **1** | Chart moved to `AgilePlanner.Charts`, core images published, core stack at parity (app, web, Postgres, Keycloak, jobs) |
| **2** | Cloudflare Tunnel and host-based routing, so it is reachable without an ingress controller |
| **3** | Gitea first, then Wiki.js, Jenkins + oauth2-proxy, Mattermost - Gitea first because its OIDC wiring is the pattern the others copy |
| **4** | ArtifactKeeper, its repositories, and the plugin seed - after which the app can install plugins from inside the cluster |
| **5** | Catalog hosted in Gitea |

## Open questions

1. **Which registry do the core images publish to by default?** Nothing works until this is decided,
   and it decides how someone unfamiliar installs this at all.
2. **StorageClass.** k3s ships `local-path`; a generic cluster may have none. Does the chart pin one,
   or leave it unset and let the cluster default apply?
3. **How are the companion setup scripts shipped** - ConfigMaps rendered from the files in
   `AgilePlanner.Deployments/companions/`, or copied into the chart? Copies drift; a build step that
   syncs them is more machinery than a small chart wants.
4. **Does `--upgrade` have an equivalent?** `helm upgrade` covers most of it, but install.sh also
   re-runs seeding and publishing, and it is worth being explicit about which Jobs re-run on upgrade
   and which are install-only.

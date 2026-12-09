# Code quality review

> **Status:** Reference - Findings from the pre-release read of 2026-09-18.
>
> **Every finding is now closed.** Implemented: A1, A2(1), A3, A4, A5, B1-B7, C1-C5, D1-D4.
> Specified instead of built, by decision: A2(2) (`Specs/TokenStorage.md`) and the remainder of C3
> (`Specs/DataView.md`). One item was deliberately declined with its reasoning recorded: the
> `GetDtoAsync` half of C5.
>
> The pre-1.0 set (A1, A2(1), A3, B1, B2, B3, D2) is deployed to planner.local at image tag `0.1.2`
> (release revision 16). **Everything after that is built and verified but not deployed.** A1 needed
> a two-phase rollout because the identity provisioner is a post-upgrade hook; A1 records how.

A pre-release read of all five repositories, aimed at the question "what will a third-party
developer hit when they try to build against this, and what will they think of us for it".

Every number below is measured against the tree rather than estimated, and the commands that
produced them are noted where it matters. Findings that have since been fixed are marked
**DONE** with what changed; the numbers in them describe the state at review time.

## Scope

| Repository | Source files | Lines |
| --- | ---: | ---: |
| AgilePlanner (core) | 498 | 64,398 |
| AgilePlanner.Plugins | 83 | 13,107 |
| AgilePlanner.Plugin.Template | 4 | 283 |
| AgilePlanner.Charts | 0 | (YAML and templates) |
| AgilePlanner.Deployments | 0 | (scripts and compose) |

Counts exclude `node_modules`, `obj`, `bin`, `dist` and EF migrations.

## What is already good

Worth stating first, because several recommendations below are "do this everywhere, the way you
already do it here", and because a review that only lists faults misrepresents the codebase.

- **The backend plugin security model is genuinely well built.** A capability manifest, explicit
  grants, re-approval when a plugin's request changes, an authorizer that can never exceed the
  acting user's own rights, and a call budget. It is designed, documented
  (`Specs/PluginDataAccess.md`) and tested. This is the strongest part of the codebase.
- **The markdown rendering posture is sound.** No `rehype-raw`, so react-markdown escapes raw HTML;
  mermaid runs at `securityLevel: "strict"`. The one `dangerouslySetInnerHTML` is mermaid's own
  sanitized SVG output and is commented as such.
- **Zip extraction is guarded against path traversal.** `PluginInstaller` resolves each entry with
  `Path.GetFullPath` and refuses anything escaping the destination, with a comment saying why.
- **Data protection keys are persisted to the database**, deliberately, with `SetApplicationName`
  pinned so a rename cannot orphan stored secrets.
- **One raw SQL statement exists** and it is parameterless, idempotent and commented.
- **The spec habit is an asset.** Thirty-one specs recording not just what was built but what was
  rejected and why. Most teams cannot answer "why isn't it X" six months later; this one can.
- **Backend test coverage is real**: 594 tests including a sweep that calls all 143 endpoints as an
  unauthorized caller.

## A. Security

### A1. The API accepts any token from the realm (high) - DONE

`Program.cs` sets `options.Audience = "account"`, and `KeycloakOptions.ApiAudience` defaults to the
same. `account` is Keycloak's built-in audience: essentially every token the realm issues carries
it.

The realm also contains four confidential clients for the companion services (`gitea`, `wikijs`,
`jenkins`, `artifactkeeper`). A token minted for any of them satisfies the API's audience check.
Audience validation is therefore not currently a boundary between the planner and its companions.

Nothing exploits this today, and the remaining checks (realm role for system admin, project
membership for everything else) still apply, so this is not an open door. It is a missing wall.

**Recommendation.** Give the API its own audience. Add an `agileplanner-api` client, have the SPA
and web clients request it through the existing audience mapper (`KeycloakAdminClient` already
writes `included.client.audience`), and set `ApiAudience` to it. The provisioner already does the
hard part; this is changing one default and adding a client to the four it manages.

**Implemented.** It was not quite that small, because two things the review had not looked at were
in the way.

- **The audience mapper was only ever written at client CREATION.** An existing realm would have
  kept emitting the old audience forever, so changing the default alone would have locked every
  user out of every already-provisioned deployment with no error pointing at the cause.
  `EnsureAudienceMapperAsync` now reconciles it on every run, updating a mapper that points
  somewhere else.
- **The provisioner is a post-upgrade Helm hook at weight 10**, so on an upgrade it repoints the
  mapper *after* the new API pods are already serving. The API therefore reads
  `Keycloak:Audiences` as a comma-separated list, so an operator can widen it to
  `agileplanner-api,account` for one release and narrow it again. The default is the strict one.
- **That widening was not actually reachable, and deploying found it.** The chart fed one value,
  `keycloak.apiAudience`, to both the API's accepted list and the provisioner's client name. Any
  operator following the documented advice would have created a Keycloak client literally named
  `agileplanner-api,account` and pointed the mappers at it. The two are now separate:
  `apiAudience` stays one client id, and `keycloak.additionalAudiences` (empty by default) widens
  only what the API accepts. A template guard fails the render if `apiAudience` contains a comma,
  naming `additionalAudiences` as the fix.

| Change | Where |
| --- | --- |
| The shared constant both sides use | `AgilePlanner.ServiceDefaults/IdentityDefaults.cs` (new) |
| Validate a configurable audience list | `ApiService/Program.cs` |
| Reconcile the mapper; create the audience client | `IdentityProvisioner/KeycloakAdminClient.cs` |
| Ensure the API client before the web clients | `IdentityProvisioner/ProvisionerWorker.cs` |
| `keycloak.apiAudience`, plumbed to both | `agileplanner-core` values + api/identity templates |
| `keycloak.additionalAudiences` + comma guard | `agileplanner-core` values + `api-deployment.yaml` |
| Four tests | `AgilePlanner.Tests/ApiAudienceTests.cs` (new) |

**Deployed** to planner.local on 2026-09-18 as revisions 15 and 16, in the two phases the hook
ordering forces: widen, let the post-upgrade provisioner repoint the mappers, then narrow. Verified
on the live realm rather than inferred from the templates:

- `agileplanner-api` exists and is `bearerOnly`, so it can be an audience but never mint a token.
- The `api-audience` mapper is present on exactly `agileplanner-spa` and `StoreWeb`, and on none of
  `gitea`, `jenkins`, `wikijs`, `artifactkeeper` or `mattermost`. That is the wall this item was
  about, and it is now checkable by listing mappers rather than by reading the provisioner.
- A real SPA token carries `aud: [agileplanner-api, account]` and gets 200; a realm token without
  the audience gets 401.

A companion token could not be used as the negative case without materializing a client secret, so
the exclusion above is established from the mapper distribution instead.

The audience lives in `IdentityDefaults` rather than as a literal in each project because the two
must agree exactly and neither references the other. A shared constant is stronger than a test
comparing two literals: there is only one literal.

### A2. Frontend plugins run with no boundary at all (high) - recommendation 1 DONE

This is the finding I would most want addressed before third parties arrive, because it is an
asymmetry rather than an oversight.

The backend plugin model is rigorous. The frontend model is:

```ts
const module: unknown = await import(/* @vite-ignore */ `${config.apiUrl}${manifest.entry}`);
```

A plugin frontend is an ES module executed in the app's own origin. It can read the DOM, call any
API endpoint as the signed-in user, and read `localStorage` - which is where `auth.ts` keeps the
access **and refresh** tokens. A plugin's backend half is capability-gated and cannot exceed the
user's rights; its frontend half has no gate whatsoever and can take the user's credentials.

That is defensible today, because every plugin is first-party and installed by a system admin who
is trusting the code deliberately. It stops being defensible the moment the story is "install
plugins from a catalog", which is the direction `Specs/PluginInstallation.md` points.

**Recommendation.** Not necessarily a sandbox: that is a large piece of work and iframes would
break the SDK's whole design (one registry, host components shared by reference). The cheaper
options, in order of value:

1. **Say so, explicitly, in `Specs/PluginArchitecture.md` and the install UI.** A frontend plugin
   is trusted code. The capability dialog currently implies a security boundary that only the
   backend half has, and that is worse than no dialog.
2. **Move tokens out of `localStorage`.** An in-memory access token with the refresh token in an
   `HttpOnly` cookie removes the most valuable thing a hostile plugin could take. This is a real
   change to `auth.ts` and the Keycloak flow, and it is the one that actually reduces blast radius.
3. Consider a Content Security Policy that restricts where plugin bundles may be loaded from.

**(1) implemented.** `Specs/PluginArchitecture.md` gained a "Trust model" section stating plainly
that the capability system governs the server half only, and that installing a plugin means
trusting its author with the instance.

The install panel said **"Reads and writes nothing in AgilePlanner"** for a plugin that declared no
capabilities. That was the false reassurance in its purest form: such a plugin still ships a
frontend with full access to the origin, the DOM and the user's tokens. It now reads "Asks for no
access to your projects' data", and the permissions block carries a standing note that the list
covers server code only.

(2) and (3) remain open. (2) is the one that actually reduces blast radius and wants its own spec.

### A3. CORS is fully open and not environment-gated (medium) - DONE

```csharp
policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
```

The comment says "safe for development", but unlike `RequireHttpsMetadata` directly above it, this
is not inside an `IsDevelopment()` check. It ships.

Bearer-token auth means this is not the CSRF hole that an open policy plus cookies would be, so the
severity is moderate. It is still a production default nobody chose.

**Recommendation.** Drive allowed origins from configuration, defaulting to the deployment's own
host (the chart already knows it as `global.host`). Keep the permissive policy behind
`IsDevelopment()`.

**Implemented, and the default turned out to be simpler than the recommendation.** Checking the
deployed topology first: the SPA ships with `apiUrl: ""` and calls `/api` relatively, nginx
reverse-proxies that inside the web container, and the ingress routes `<host>/api` to the API
Service on the same host. No browser ever makes a cross-origin call to this API.

So the deployed default is to allow **no** origins rather than the deployment's own host, and that
breaks nothing. `api.corsAllowedOrigins` exists in the chart for anyone hosting the SPA elsewhere;
development keeps the permissive policy, because the Vite dev server genuinely is cross-origin and
its port moves.

An earlier version of this fix fell back to `AllowAnyOrigin()` when the list was empty, which would
have meant any deployment that did not set it silently kept the open policy. Verifying the topology
is what removed the need for that fallback.

### A4. No rate limiting and no request size limits (medium)

Neither `AddRateLimiter` nor any `RequestSizeLimit` / `MultipartBodyLengthLimit` appears anywhere in
the API. The import path has a sensible `TaskTransferLimits.MaxItems = 1000` cap on *items*, but
nothing caps the bytes that arrive before that count is known, and nothing caps request rate on any
endpoint.

For an internal tool this is fine. For something installable by strangers it is the first thing a
security reviewer will ask about.

**Recommendation.** ASP.NET Core's built-in rate limiter with a permissive global policy, plus a
body size limit on the import and any other upload endpoint. Small change, removes an easy question.

**Implemented** in `Resources/RateLimiting.cs` (new), using the built-in limiter.

The limits are deliberately generous - 600 requests/minute for a signed-in user, 60 for an
anonymous caller, 10/minute for import. The goal is a ceiling on accidents and trivial abuse, not
traffic shaping. A limit a real user can reach while working normally is worse than no limit,
because it teaches people the app is broken and gets switched off wholesale rather than tuned.

Two decisions carry the weight, and both fail silently:

- **Partitioned on the signed-in user, falling back to the address.** Keying on IP alone would put
  everyone behind one office NAT or corporate proxy into a single bucket, so the busiest colleague
  throttles the rest. `UseRateLimiter` therefore sits *after* `UseAuthentication`, which is the
  only reason a user key is available to partition on.

  **That placement has a consequence, found by testing the deployed instance rather than reasoning
  about it.** A request to an authenticated endpoint without a token is refused with a 401 by the
  auth middleware before the limiter sees it, so the anonymous bucket applies only to routes that
  genuinely allow anonymous access - the OpenAPI document and the health checks. Measured on
  revision 17: 80 anonymous calls to `/api/v1/projects` gave 80 401s and **no** 429s; 80 to
  `/openapi/v1.json` gave exactly 60 and 20.

  Left as it is, deliberately. Moving the limiter earlier would catch 401 floods at the cost of
  collapsing every user behind a shared address into one bucket, and a 401 flood is cheap to serve
  - a signature check and no database work. Volumetric protection belongs at the ingress, which can
  drop traffic without deserializing it. This limiter exists to stop a runaway *authenticated*
  client, which is the case where requests are expensive.
- **429 with `Retry-After`**, not the default 503. "Slow down" and "the server is broken" call for
  different client behaviour, and a client that cannot tell them apart retries the wrong one.

Both import endpoints carry `[RequestSizeLimit]` (8MB) and the strict policy. The byte cap is far
above what the existing 1,000-item cap needs, on purpose: an oversized request is refused before
anything parses it, and the item cap then produces a message that explains itself.

`AgilePlanner.Tests/RateLimitingTests.cs` (new, 7 tests) pins the partitioning and - structurally -
that both import endpoints actually carry the attributes, since a policy can be defined, correct,
and applied to nothing. Shown to fail: partitioning on IP alone (3 red), attributes removed (1 red).

**Revised on 2026-12-09: token buckets, and limits a deployment can set.** The browser tests
failed now and then with 429s. They all run as one administrator, back to back, at about the 600
requests a minute allowed, so whichever test loaded a page as a minute's budget ran out was
refused. The traces showed a second problem, in the limiter itself: every refusal said
`Retry-After: 60`. A fixed window reports its whole length, not the time left in it, and refuses
everything until it ends.

- **Token buckets replace the fixed windows**, at the same rates. A bucket holds a minute's
  requests, so a page load's burst still goes through at once, and refills continuously: a caller
  who has spent it gets requests back within seconds and is told so (`Retry-After: 1` at 600 a
  minute). Only a caller who stays above the rate for more than a minute is refused at all. The
  refill comes in the fewest whole seconds that keep the rate exact (`RateLimiting.Bucket`).
- **The two global limits are settings**: `RateLimiting:PermitsPerMinute` (600) and
  `RateLimiting:AnonymousPermitsPerMinute` (60), read once at startup. A limit below one is refused
  at startup, since it reads like "off" and would refuse everything. The import limit stays fixed
  at 10.
- **The local stack raises the per-user limit** to 60,000 in the AppHost, which the browser tests
  run on. A deployment keeps the default.

A test drives the API's own limiter through its settings and was shown to fail against the fixed
window: a spent user was told 60 seconds, not 1.

**The web app waits out a refusal (2026-12-09).** Every request the app makes, through the store
or not, is sent again when the limiter refuses it, after the Retry-After the refusal gives, for up
to ten seconds in all (`AgilePlanner.WebReact/src/rateLimit.ts`). The limiter refuses before
anything runs, so a save is as safe to send again as a read. A plugin's quota 429 comes after its
work ran and is never sent again; the code in the body tells the two apart. CORS exposes
Retry-After, which a cross-origin page could not otherwise read. A project page the limiter keeps
refusing says to slow down, with a way to try again, where it used to say the project might not
exist.

**Plugin assets are not counted (2026-12-09).** The plugin bundles, catalogs and lists the app
asks for before anyone signs in fell under the limit for callers with no user, 60 a minute per
address, and one app load asks for about a dozen of them with three plugins. A few people behind
one address opening the app together spent it, and the app started with no plugins and said
nothing. The plugin browser tests found it, with several users' browsers on one machine.
`PluginAssetsController` is now `[DisableRateLimiting]`: it serves static files already open to
anyone, as nginx serves the SPA's own JavaScript, uncounted.

### A5. Secrets in the reference deployment (low, but fix before publishing)

`ArtifactKeeper.txt` at the repo root carries `admin/Admin123!` in plain text, and the seeded
Keycloak users use literal passwords (`Admin123!`, `Member123!`). These are documented as
development-only and `SeedMemberUsers` defaults off, which is the right design.

**Recommendation.** Make sure `ArtifactKeeper.txt` is git-ignored or removed before the repository
goes public, and have the first-run docs say in one line that the seeded credentials are for a
laptop and nothing else.

**Half of this was a false alarm.** `ArtifactKeeper.txt` is not in any repository - it sits in the
workspace directory that holds the repositories, so it was never going to be published and needs no
gitignore entry. Recorded here because "is that file tracked?" is exactly the question a later
reader would re-ask.

**Docs updated.** The README's *Default accounts* section already explained that the standard users'
passwords are literals and that a server install seeds only a generated administrator password. What
it did not say is the general rule, which now appears there as a callout: every credential in the
repository is a development credential - the seeded passwords, the companion client secrets
(`gitea-dev-secret` and friends), the sample registry login - and they are not defaults to change
later but values that must not exist on anything reachable by anyone else.

## B. The SDK and extensibility

The part the brief asked for most attention, and the part with the most to fix, because an SDK's
mistakes are the ones you cannot take back after 1.0.

### B1. Lifecycle hooks exist for cards and nothing else (high) - DONE

`ICardLifecycleHook` with `CardLifecycleEvent { Created, Updated, Deleted }` is the *only* event a
backend plugin can observe. There is no hook for:

- sprint started, sprint completed
- project created, membership changed
- requirement or test plan changes
- a test run finishing
- comments

The notification plugin on your own backlog cannot be built against this surface. Neither can
anything that reacts to a sprint closing, which is the single most obvious integration point in a
planning tool.

**Recommendation.** Generalise before 1.0, because adding events later is additive but *reshaping*
the hook interface is not. Something like `IEntityLifecycleHook` with an entity kind and an id,
with `ICardLifecycleHook` kept as the typed convenience over it. Getting the shape right matters
more than shipping every event: three well-chosen events with room to grow beats one that has to be
replaced.

**Implemented.** `IEntityLifecycleHook` in the SDK, with `EntityLifecycle` in the API doing the
dispatch. Four decisions are worth recording because they are the parts that are hard to change
later:

- **Entity kind is a string, not an enum.** An enum would mean raising an event about something
  new is a change to the contract, which is the problem being solved. A string also lets a PLUGIN
  raise events about its own entities (`"jenkins:pipeline"`), which an enum in core could never
  express. `EntityKinds` holds constants for the known ones.
- **It observes and cannot modify.** `ICardLifecycleHook` stays as-is: it is the typed,
  card-specific one, and it can WRITE (it returns plugin state merged onto the card). The general
  interface returns nothing. That is what makes it safe to raise from anywhere without each call
  site reasoning about a plugin changing the outcome.
- **`Transitioned` is a separate event from `Updated`.** The interesting integrations are almost
  all transitions: a notification plugin wants "the sprint completed", not "somebody saved the
  sprint". Making it infer one from the other would mean diffing state it was never given.
- **Details are strings.** A hook needing more reads it back through the SDK's data interfaces,
  where the capability checks apply. Handing over a rich object here would be a way around them.

The first two real events are sprint `activated` and `completed`, raised from `SprintService`.
`EntityLifecycle.RaiseAsync` carries the project gating and the failure isolation so a call site is
one line, which is the difference between "we could raise events elsewhere" and events actually
appearing.

Ten tests in `EntityLifecycleTests`. The ones that matter are the isolation guarantees: these hooks
run inline on the request thread, so a plugin that throws is one missing `try` away from failing a
sprint completion that has already written to the database. Removing the `catch` turned three of
them red, including the end-to-end one.

**Still open:** events for projects, requirements, test runs, comments and memberships. Those are
now additive - one `RaiseAsync` line each - which was the point of doing the shape first.

### B2. Core's plugin contract names a specific plugin's domain (high) - DONE

Core knows what a pipeline is. It should not.

| Where | What |
| --- | --- |
| `WebReact/src/types.ts` | `PipelineDto`, `CreatePipelineDto`, `UpdatePipelineDto`, `PipelineRunResultDto`, `usedByPipelineCount` |
| `WebReact/src/plugin-sdk/contract.ts` | `PipelineStep`, `PipelineSlotContext`, `PipelineStepPickerContext` |
| `WebReact/src/plugin-registry.ts` | `pipelineActions`, `pipelineStepPickers` |
| `WebReact/src/store/api.ts` | RTK `tagTypes` includes `"Poker"`, `"Pipelines"`, `"StageTemplates"` |

The SDK's own comment is honest about it: *"Both slots are declared in core's FrontendPlugin, which
means 'plugins extending plugins' currently routes through the core contract. Making that
first-class is a real design question and deliberately not answered here."*

It is the right question and 1.0 is when to answer it, because `SDK_MAJOR` is the promise you are
about to make. Shipping with pipeline types in the contract means either carrying them forever or
breaking the contract to remove them.

**Recommendation.** A generic slot registry: a plugin declares a named extension point, other
plugins contribute to it, and core knows only about names and payload shapes. Then Jenkins owns
`jenkins:pipeline-step` and core's contract loses four types and two registries. The RTK `tagTypes`
problem has the same answer: let `injectEndpoints` contribute tag types rather than listing them
centrally.

**Implemented, including the tagTypes half.** A slot is now a string its owner picks:

```ts
slots?: SlotContribution<any>[];            // a plugin contributes
slotContributions<TContext>(slot: string)   // its owner renders
```

Jenkins publishes `jenkins:pipeline-action` and `jenkins:pipeline-step-picker` from its own
`slots.ts` and contributes its "Run" button to its own slot, exactly as another plugin would - so
its button is no longer a special case in core's contract. Gitea contributes a step picker by
naming the same string.

**The contributor does not depend on the owner.** Gitea declares the context shape it expects and
structural typing does the rest. That duplication is deliberate and documented on both sides: the
alternative is every contributor taking a package dependency on whichever plugin owns the surface.

`enhanceEndpoints({ addTagTypes })` turned out to push into the live slice's tag array rather than
returning a copy, so a plugin can register its own cache vocabulary. That closes the coupling the
Jenkins plugin's own comment flagged as "the thing to solve before a plugin from outside this repo
can invalidate its own caches".

| Moved out of core | To |
| --- | --- |
| `PipelineDto`, `CreatePipelineDto`, `UpdatePipelineDto`, `PipelineRunResultDto`, `StageTemplateDto`, `CreateStageTemplateDto`, `UpdateStageTemplateDto` | `jenkins/web/src/pipelineTypes.ts` |
| `PipelineStep` | `jenkins/web/src/jenkinsfile.ts` |
| `PipelineSlotContext`, `PipelineStepPickerContext` | `jenkins/web/src/slots.ts` |
| `PokerVoterDto`, `PokerSessionSummaryDto`, `PokerSessionDto` | `planningpoker/web/src/pokerTypes.ts` |
| `"Poker"`, `"Pipelines"`, `"StageTemplates"` cache tags | each plugin's `endpoints.ts` |

`CardDto` stayed in core and the poker types import it, which is the line: a card is the
application's concept, and the plugin estimates one.

**`SDK_MAJOR` went 1 to 2.** A plugin built against 1 declares fields that no longer exist, and
the loader's version check turns that into a skip with a message rather than a failure inside the
plugin's own render. All five first-party plugins and the template were bumped to `^2`.

A scan of core's source for a declaration or string literal naming `Pipeline`, `Poker`,
`StageTemplate` or `Jenkinsfile` now returns nothing. Prose mentions remain where they record why
something moved.

### B3. A user-visible consequence of the same leak (low severity) - DONE

`features.ts` `PROJECT_TYPE_INFO` advertises the features of each project type, and three of the
five entries include "Poker". That text renders in `CreateProjectDialog`. If the planning poker
plugin is not installed, the project creation dialog promises a feature that does not exist.

**Recommendation.** Drop plugin names from the copy, or compose the list from installed plugins.

**Implemented.** "Poker" is gone from all three project-type descriptions, and the comment above
`PROJECT_TYPE_INFO` now says why: a project type seeds core's feature flags, and it cannot seed a
plugin that may not be installed.

### B4. No published API contract (medium)

`MapOpenApi()` and the Swagger UI are inside `if (app.Environment.IsDevelopment())`. A deployed
instance exposes no machine-readable contract, so an integrator's options are to read the
TypeScript client or the controllers.

**Recommendation.** Either serve OpenAPI in production (it is a description of endpoints that are
already authenticated, so the disclosure is minimal), or generate `openapi.json` at build time and
publish it as a release artifact. The second is probably better: a versioned contract people can
diff between releases.

**Both implemented**, because they answer different questions.

*Served everywhere.* `MapOpenApi()` and the Swagger UI moved out of the `IsDevelopment()` block. What
is published is a description of endpoints that are already authenticated - routes and shapes, not
data - and every one still refuses an unauthorized caller, so withholding it protected nothing. The
UI is served too and deliberately so: it is how someone evaluates the API without writing a client
first, and how a team builds small internal tools against it.

*Generated at build.* `Microsoft.Extensions.ApiDescription.Server` writes the document during
build, into the project directory as `openapi.json` rather than into `obj/`. That makes a contract
change show up in the diff of the commit that caused it, instead of being discovered later by an
integrator. Current document: OpenAPI 3.1.1, **116 paths, 79 schemas**.

**This uncovered a blocked build.** Adding the package failed restore with NU1301 against a private
feed that existed only in one machine's NuGet configuration. Core has no private dependencies at
all - every package is on nuget.org and everything first-party is a
`ProjectReference` - so it now has its own `nuget.config` with `<clear />` and nuget.org only. The
repository no longer inherits whatever a developer happens to have configured, and solution build
warnings dropped from 48 to 6 as a side effect.

### B5. No testing story for plugin authors (medium)

The plugins repository has tests, and core has `PluginDataSurfaceTests` and friends. But an external
author gets no harness: nothing equivalent to `CardServiceHarness`, no in-memory `IPluginData`, no
documented way to test a resource provider without a running instance.

`AgilePlanner.Plugin.Template` is 283 lines and is the natural home for this.

**Recommendation.** Ship a small `AgilePlanner.PluginSdk.Testing` package with fakes for
`IPluginData`, `IProjectAccess` and `IWorkItemAccess`, and add one worked test to the template. This
is the cheapest thing on this list that most improves the third-party experience.

**Implemented** as `AgilePlanner.PluginSdk.Testing` (new project, packable, versioned with the SDK
it doubles).

**The fakes enforce the grants.** That is the whole design, and it is what separates this from a
stub that returns data. A permissive fake would let an author write a plugin, watch every test
pass, ship it, and discover in an administrator's deployment that the manifest never declared
`workitems:write` - a failure arriving as a `PluginAccessDeniedException` from inside a request, in
a deployment they cannot see. `FakePluginData` is constructed with the capabilities the manifest
declares and throws exactly where the host throws, naming the missing capability, because "access
denied" alone sends an author to their code rather than their manifest.

It also preserves the two conventions that are easy to get backwards and expensive to get
backwards: **not found is null or false, not allowed throws**.

`FakeProjectAccess` **refuses everything by default**, for the same reason: a permissive default
lets a plugin that never checks rights pass its tests, which is the opposite of what handing it
that interface is for. `FakeWorkItemAccess` returns null for both an invisible item and a missing
one, matching the host - telling them apart would make it a way to probe for work items in projects
the caller has no rights to.

`FakeWorkItemAccess` and the seam it doubled have since been removed, so the table below records
what this review delivered rather than what ships. The null-versus-throw convention survived the
move; where the line falls did not. `IPluginData` resolves an item's owning project itself, so an
undeclared capability throws where a project-scoped miss used to come back as null.

| Change | Where |
| --- | --- |
| `IPluginData` and its four scopes, capability-enforcing | `AgilePlanner.PluginSdk.Testing/FakePluginData.cs` |
| `IProjectAccess`, `IWorkItemAccess` | `AgilePlanner.PluginSdk.Testing/FakeAccess.cs` |
| 14 tests, doubling as the worked example | `AgilePlanner.Tests/PluginTestingPackageTests.cs` |

Writing it against the real contract surfaced how much of the SDK is not guessable: the exception
takes four arguments, `WorkItemQuery` filters on `ProjectIds` rather than a single id, and
`UpdateWorkItem` uses `Patch<T>` whose `Or(current)` is what makes a partial update keep the fields
it did not mention. Every one of those is friction a plugin author hits, which is an argument for
B4's published contract as much as for this package. Shown to fail by making the fake stop
enforcing grants: 5 red.

### B6. Two different compatibility mechanisms (low)

The frontend gates on `SDK_MAJOR` compared against a manifest range. The backend gates on assembly
versions listed in `PluginContractVersions.Gated`. Both are reasonable; nothing ties them together,
and nothing documents what a plugin author should put in their manifest for a given core release.

**Recommendation.** One page in `Specs/PluginSdk.md`: the compatibility table, what a major bump
means on each side, and the deprecation policy. Deprecation policy especially - "how long does a
plugin keep working" is the first question a serious integrator asks.

**Implemented** as a *Compatibility and deprecation* section in `Specs/PluginSdk.md`: the two gates
side by side (what each compares, against what, when, and who sets it), what to declare for a given
core release, what a major bump means on each tier, and the deprecation policy.

The policy committed to: a member is marked `[Obsolete]` / `@deprecated` in the release that
supersedes it, keeps working for one full major after that (deprecated in 1.x means removed no
earlier than 3.0), and only a security fix shortens that. The practical consequence is the useful
part - a plugin that builds without warnings keeps loading across the next major, and a plugin
building with obsolescence warnings is being told by the compiler, in advance, roughly when it
stops.

The table also records that the two numbers differ (backend SDK `1.0.0`, frontend `^2`) and that
this is expected: they version different contracts that change for different reasons. Forcing one
number across both tiers would mean bumping a contract that did not change.

**Writing it found a live problem.** Tracing where the frontend version actually comes from turned
up three places - the vite config (edited), `dist/plugin.json` (written by the build, and the file
the runtime gate actually reads) and `catalog.json` (written from packed packages, used only by the
install browser). After `SDK_MAJOR` moved to 2 during B2, the configs said `^2` while every built
`dist/plugin.json` still said `^1`, so **every first-party plugin frontend was being skipped at
load**, with no symptom beyond plugin pages quietly not appearing. Both files are gitignored build
outputs, so a rebuild fixed it; the lag itself is now documented, because it is exactly the
confusion this item exists to prevent.

### B7. Missing frontend slots

For completeness, the slots that exist are: requirement tabs, requirement actions, card actions,
pipeline actions, pipeline step pickers, nav items, routes, chip colors. There is no slot for the
board, the dashboard, sprint or project settings pages. Whether those are needed depends on the
plugins you expect; worth deciding deliberately rather than by omission.

**Implemented.** Decided in favour of all four, on the principle that the application should be
extensible everywhere rather than only where a plugin owns the whole page.

Worth recording what the review missed: the generic slot mechanism from B2 shipped **with no render
sites in core at all**. Plugins could contribute to each other (`jenkins:pipeline-action`), but
`slotContributions` was never called by a core screen, so the extension points a plugin most
obviously wants were not merely incomplete - the host side did not exist.

`plugin-sdk/coreSlots.ts` (new) declares them, under a reserved `core:` prefix. Everything else must
namespace itself by plugin key, and that convention only means something if core's own names are
also namespaced - otherwise the first plugin to declare `"board-toolbar"` collides with core.

| Slot | Context |
| --- | --- |
| `core:board-toolbar` | `projectId`, `boardId`, `canEdit` |
| `core:dashboard-panel` | *nothing* |
| `core:sprint-panel` | `projectId`, `sprintId`, `canEdit` |
| `core:project-settings-section` | `projectId`, `canEdit` |

The dashboard slot deliberately carries no project: that page spans all of them, so inventing a
"current" project would be a lie a contributor would then filter on. Every other context carries
`canEdit` rather than leaving contributors to work it out, so a plugin cannot accidentally offer a
write control to a reader and does not need its own copy of core's permission rules.

**Contributions render through `SlotHost`**, which catches per contributor. An uncaught error in a
React subtree unmounts everything above it, so a third-party panel throwing during render is not a
degraded panel - it is a blank board. The backend already works this way (`EntityLifecycle` catches
per hook); this is the same rule on the other tier. It renders nothing on failure and logs the
plugin and slot, because the person looking at the board did not install the plugin and cannot fix
it.

`coreSlots.test.ts` (new, 8 tests) is structural, because the failure mode here is silence: a slot
nobody renders and a slot nobody contributes to look identical. It pins that every declared slot has
a render site, that names stay under `core:` and unique, and that nothing renders contributions
outside `SlotHost`. Shown to fail by deleting the board's render site as a refactor would.

## C. Duplication

None of this is urgent. It is the kind of thing a reader notices in the first hour and quietly
downgrades their opinion over.

### C1. Repositories hand-roll CRUD (16 of 22)

`RepositoryBase<T>` exists and provides `GetByIdAsync`, `GetAllAsync`, `AddAsync`, `UpdateAsync`,
`DeleteAsync`. Six repositories use it. Sixteen do not.

`ColumnRepository` and `SwimlaneRepository` are character-for-character identical apart from the
entity type and the lambda parameter name - same five methods, same bodies, same ordering.

Some of the sixteen are legitimately different: `AuditReader` is read-only, `ResourceRepository` is
211 lines of real logic, `MembershipRepository` has a composite key. But the small ones are pure
duplication.

**Recommendation.** Move `Column`, `Swimlane`, `LinkType`, `WorkflowState`, `TestStepTemplate` and
`SprintScopeEvent` onto the base, overriding only what differs. Note the base filters `IsDeleted`
and some of these entities are not `AuditableEntity`, so a second non-soft-delete base may be
needed; that is worth having anyway.

**Implemented, and the aside at the end of that recommendation was the whole problem.** Following
the first sentence literally would have introduced a bug. `BoardColumn`, `Swimlane`, `LinkType` and
`WorkflowState` are not `AuditableEntity` at all, so `RepositoryBase` would not compile for them -
and all four HARD delete today. Moving them onto a soft-delete base turns four `DELETE`s into
`UPDATE ... SET IsDeleted = true`: rows that never leave, quietly holding their unique keys against
the next row that wants them. Deleting a column named "Done" and creating another would stop being
possible, and nothing about the change would look like the cause.

So the second base came first. `HardDeleteRepositoryBase<T>` is constrained to `class` rather than
`AuditableEntity`, really removes the row, and is **named for the thing that differs**. These two
bases diverge in the one way that is invisible at the call site and expensive to get wrong, so the
choice is spelled out in the line that declares it rather than inferred from a constraint.

| Repository | Moved to | Kept |
| --- | --- | --- |
| `Column`, `Swimlane` | `HardDeleteRepositoryBase` | their board-scoped, position-ordered read |
| `LinkType` | `HardDeleteRepositoryBase` | `GetAllAsync` ordering, and a `DeleteAsync` override refusing built-ins |
| `TestStepTemplate`, `Requirement` | `RepositoryBase` (soft) | their project-scoped reads and `GetMaxNumberAsync` |

Hand-rolled repositories: **16 to 11**, 150 lines deleted against 48 added. `Requirement` was not
on the review's list and turned out to be a clean match; `Column` and `Swimlane` were indeed
character-for-character identical and are now 25 and 29 lines.

**Not moved, deliberately.** `WorkflowState` and `CardTypeDefinition` expose `RemoveAsync(entity)`
rather than `DeleteAsync(long)`. Only two or three methods would be shared, and inheriting would
add public API their interfaces do not declare. `SprintScopeEvent` is append-only. `AuditReader` is
read-only, `Resource` is 211 lines of real logic, and `Membership` / `ProjectFavorite` have
composite keys - as the review already said.

**Two things were unverified until tested for.** Moving `TestStepTemplate` to the hard-delete base
(what the recommendation said to do) and moving `Requirement` there both passed the entire suite:
nothing anywhere asserted that either soft-deletes, even though both depend on it to stop reusing
user-facing numbers. `RepositoryBaseTests` (new, 13 tests) now pins hard delete removing the row,
soft delete keeping it with its number, the built-in link-type refusal, and - reflectively - that
every entity on each base is eligible for it, including that the `EF.Property<long>(e, "Id")` key
name the hard base indexes by actually exists. Mutations: wrong key name 20 red, delete made a
no-op 1 red, built-in guard dropped 1 red, each soft-delete repository moved to the hard base 1 red.

One caveat worth stating: the suite runs on the in-memory provider, so it proves the key lookup
translates there, not against Postgres. `EF.Property` is the form that is documented to always
translate, which is why it was chosen over a constraint-based `e.Id`.

### C2. `defaultDescending` is exported from all six browse modules

`sprintBrowse`, `epicBrowse`, `requirementBrowse`, `testPlanBrowse`, `workItemBrowse` and
`archiveBrowse` each export a `defaultDescending`. The browse modules are otherwise a good pattern -
pure logic, individually tested - and this is the one piece of them that is genuinely shared.

**Recommendation.** One `browse.ts` with the shared helper; the six keep their subject-specific
logic.

**Implemented, and the finding was half wrong.** The six were never the same function. Each
enumerated its own columns (`key !== "name"` against
`key !== "ref" && key !== "title" && key !== "due"` against `key === "points"`), so there was no
shared body to lift. What they share is a *convention*: text ascends, amounts and dates descend.

`browse.ts` (new) names that convention once and offers it both ways round, `ascendingOn` and
`descendingOn`, so each module still states its own columns in one line and picks whichever list is
shorter. The gain is not fewer lines, it is that a DEPARTURE from the convention is now legible:
`epicBrowse` ascends on "due" because the soonest deadline is the interesting end of that column,
which reads as a decision now and read as an inconsistency before.

**The refactor was unverifiable when it was made.** Flipping `sprintBrowse`'s rule and then
`workItemBrowse`'s rule left all 191 tests green: not one of the six `defaultDescending` exports
had any coverage, despite each module having its own well-tested `filterSort` beside it. Behaviour
was established instead by running the original predicates against the new ones over every key of
every module (33 in total, all equivalent), and then pinned properly in `browse.test.ts` (new, 37
tests) as an explicit `Record<SortKey, boolean>` table per module - so adding a sort key without
deciding its direction is now a compile error. Both original mutations, plus inverting the shared
helper, now fail (3, 3 and 25 red).

### C3. The view-mode toggle is written four times

`SprintsPage`, `EpicsPage`, `RequirementsPage` and `TestPlansPage` each declare
`type ViewMode = "cards" | "table"`, a `setViewMode` that writes `localStorage` directly, and a
`chooseSort`. `Specs/QuickAdd.md` already proposes a `<DataView>` that would absorb these; this is a
second vote for it.

**Partly implemented.** The state half is done: `useListView` (`src/hooks/useListView.ts`, new)
owns `ViewMode`, the state, and the persistence, and the four pages each call it in one line. The
four local `ViewMode` declarations are gone. This came out of D1 rather than being done for its own
sake, because the four copies were four separate homes for the same storage bug, and the copy that
got fixed would not have been the copy that broke.

**Still open, and now specified.** The visual toggle, the filter bar and `chooseSort` are still
written per page. `Specs/DataView.md` (new) designs the component that absorbs them, including
the part that decides whether it earns its place: the four pages share their middle and disagree
about their top, so it owns the filter bar, toggle and both renderings, and deliberately not the
health strips or tabs.

(The `<DataView>` proposal is in `Specs/MobileLayout.md`, not `Specs/QuickAdd.md` as this item
originally said.)

### C4. Controller authorization boilerplate

- The exact pattern `projectId is null || !await members.<Check>Async(projectId.Value, User)`
  appears **17 times**.
- `ProjectIdForBoardAsync` is defined identically in `ColumnsController` and `SwimlanesController`.
- There are **142** `return Forbid()` statements.

The repetition is not itself a bug - `ControllerAuthorizationTests` now proves every one of those
gates holds - but it is a lot of surface for a reader to check by eye, and it is why a missing gate
was invisible until a sweep went looking.

**Recommendation.** Either an action filter driven by an attribute
(`[RequiresProject(Access.Edit)]`), or a small set of helpers on `PlannerControllerBase`
(`RequireProjectAccess(id)` returning `IActionResult?`). I lean toward the helpers: an attribute
hides the check, and the sweep test is easier to reason about when the gate is visible in the
method.

**Implemented, but narrower than either option.** Neither was right, because they both move the
`Forbid()` out of the action, and the reason to prefer helpers over an attribute - that the gate
stays visible where you read the method - argues just as much against a helper that returns an
`IActionResult?`.

Looking at the 17 sites, the repeated part with a failure mode is not the check and not the
`Forbid()`. It is the null guard: `projectId is null || ... projectId.Value`. Forgetting it does
not fail to compile and does not fail a test, and the two ways of getting it wrong are both bad -
`.Value` on a null turns a 403 into a 500, and quieting the compiler with `!` turns it into an
unchecked call with a garbage id.

So `ProjectAccessExtensions` (new) adds `long?` overloads of the three checks that deny when the
project could not be resolved. Every call site keeps its own visible `if (...) { return Forbid(); }`
and simply loses the null noise. Extension methods rather than interface members, so no
implementation - including a test double - can get the null case wrong, because there is only one
of it. They do not shadow the `long` overloads: C# prefers an instance method to an extension
method, which is the assumption that made applying this to 17 sites mechanically safe, and is
pinned by a test.

`ProjectIdForBoardAsync`, defined identically in `ColumnsController` and `SwimlanesController`,
moved to the same file - beside the checks it feeds, because the null it returns is the null those
checks deny on and the halves are only correct together.

| Change | Where |
| --- | --- |
| `long?` overloads that deny on an unresolved project | `Services/ProjectAccessExtensions.cs` (new) |
| 17 call sites simplified; 2 private board resolvers removed | 5 controllers |
| 7 tests | `AgilePlanner.Tests/ProjectAccessExtensionsTests.cs` (new) |

Consolidating a guard concentrates it: one wrong `is not null` is all 17 gates at once. Shown to
fail by turning the null case into a grant (1 red) and by ignoring the service's answer - which
took down 2 of the new tests **and** three rows of `ControllerAuthorizationTests`, confirming the
147-row sweep really does cover these gates end to end rather than passing them by.

**142 `return Forbid()` statements remain, and that is fine.** They are the visible half, and the
review's own reasoning says to keep them where they are.

### C5. Smaller repeats

- `ToUtc` is a private static in `CardService`, `SprintService` and `TaskImportService`.
- Seven services have an identical `GetDtoAsync` body (`x is null ? null : _mapper.Map<...>(x)`).
- Delete-confirmation dialogs are hand-rolled in six components with near-identical copy.

**`ToUtc` done, and it was hiding a bug.** The three copies were not identical - `SprintService`
called `SpecifyKind` unconditionally where the others short-circuited on an already-UTC value -
though they did agree on every input, so consolidating was safe.

What none of them handled was `DateTimeKind.Local`. All three relabelled a local time as UTC
instead of converting it, which keeps the digits and moves the instant by the server's offset. A
client sending `10:00+02:00` means 08:00 UTC; `System.Text.Json` parses that to a Local kind, and
the old code stored whatever the server's wall clock read. Reachable straight from the API, and it
surfaces as "the due date is a day early" rather than as an error.

`Resources/Timestamps.cs` (new) handles all four kinds explicitly: UTC passes through, Local is
converted, Unspecified is relabelled (date-only values mean a calendar day and have no offset to
honour, so converting would shift them across a day boundary), null stays null. 18 call sites
across the three services now use it. `AgilePlanner.Tests/TimestampsTests.cs` (new, 6 tests) pins
each kind; the local-conversion cases are stated as a property against `ToUniversalTime()` rather
than a fixed offset, so they hold on a CI agent in any timezone including UTC, where a naive test
would pass for the wrong reason. Reverting the Local case fails 2.

**Delete dialogs done, and there were seven, not six.** `TestPlansPage` had one the review missed.
`components/ConfirmDeleteDialog.tsx` (new) owns the scaffolding; each caller passes its own
consequence copy as children, because that copy is the only part a user reads carefully and it
genuinely differs ("its past runs are kept" against "permanently removed" is the whole decision).

Sharing it is not really about the lines. A destructive confirmation is a safety control, and the
useful property of a safety control is that it looks and behaves the same everywhere: same colour,
same side, same wording, cancel always in the same place. Seven copies drift, and a user who has
learned one has not learned the others. It also gives the pattern somewhere to grow - a typed
confirmation, or an "N items will also be removed" count, is now one change rather than seven and
an argument about which ones need it.

One deliberate visual change: `CardEditorDialog` rendered its consequence in `text.secondary`
where the other six used default contrast. All seven now match at full contrast, which is the
right end for text explaining what is about to be destroyed.

**`GetDtoAsync` deliberately not done.** Six of the seven are identical apart from the repository
field and the DTO type, and a generic `IRepository<T>` exists, so lifting them is mechanically
easy. It is not worth it. C# cannot partially infer type arguments, so every call site would read
`MapByIdAsync<Board, BoardDto>(id, _mapper)` - one line plus two type arguments and an indirection,
in place of four lines that say exactly what they do. No bug class goes away: there is no guard
here to get wrong, only a fetch and a map, and the repositories already own the parts that could
be (soft-delete filtering, includes). Recorded as a decision rather than left pending, so nobody
re-derives it.

## D. Structure and consistency

### D1. `localStorage` is used inconsistently, and one use can blank the app (medium)

Two problems in the same place.

**Guarding.** `localStorage` throws in a private window and when site data is blocked. `auth.ts`
knows this and wraps every access in try/catch with a comment. Five other files do not:
`ThemeModeProvider`, `AppLayout`, `BoardPage`, `SprintsPage`, `EpicsPage`, `RequirementsPage`,
`TestPlansPage`, `TimelinePage`, `ProjectDetailPage`.

`ThemeModeProvider` is the dangerous one. It reads `localStorage` in a `useState` initializer and it
wraps the entire application, so a throw there is a blank page rather than a degraded feature.

**Naming.** `prefs.ts` exists so "every localStorage key lives here so names never drift between
readers and writers". Four keys bypass it - `sprints.view`, `epics.view`, `requirements.view`,
`testplans.view` - and they also use a different convention: bare names rather than the
`agileplanner.` prefix every registered key uses.

**Recommendation.** A tiny `storage.ts` with guarded `read`/`write`, route every call through it,
and move the four stray keys into `prefs.ts`. Half a day, removes a crash class.

**Implemented.** `storage.ts` (new) is now the only module that touches `localStorage`, exposing
`readPref` / `writePref` / `removePref` / `readJsonPref` / `writeJsonPref`. All 30 call sites across
10 files go through it, `auth.ts` included, so its hand-rolled try/catch is gone and the knowledge
that storage can fail lives in exactly one place.

Three things the review had not counted:

- **`QuickAddDialog` had joined the unguarded group**, having been written during this same pass.
  That is the argument for the structural test below rather than a one-time sweep.
- **Two failure modes, not one.** The `localStorage` global throws on *property access* when site
  data is blocked, and `setItem` throws on *quota* when the store was readable a moment earlier.
  A single `withStore` helper covers both; a first draft guarded them separately, which was one
  layer too many to be testable, because deleting either left the other covering it.
- **Corrupt JSON is the same crash, more rarely.** `ProjectDetailPage` parsed stored JSON and then
  called `.filter` on the result, so a non-array value threw from an effect. `readJsonPref` falls
  back on unparseable JSON, and that call site now checks `Array.isArray` as well.

The four stray keys moved to `prefKeys.listView(page)`, which also gives them the `agileplanner.`
prefix. That resets the toggle once per user: a one-click preference on a page they are looking at.

| Change | Where |
| --- | --- |
| Guarded access, the only `localStorage` in the app | `src/storage.ts` (new) |
| `listView` key, replacing four bare names | `src/prefs.ts` |
| 14 tests, incl. blocked store, throwing getter, corrupt JSON | `src/storage.test.ts` (new) |

The last test is structural: it strips comments from every `.ts`/`.tsx` under `src` and fails if any
file other than `storage.ts` mentions `localStorage`. Typing `localStorage.getItem` is shorter than
importing a helper and reads fine in review, and nothing else would catch it, because the bug only
appears for a user who blocks site data. Shown to fail by putting a bare access back into
`ThemeModeProvider`, and by deleting the `withStore` guard (4 red).

### D2. Three different error shapes on one API (medium) - DONE

Across the controllers:

| Shape | Count |
| --- | ---: |
| `BadRequest("literal string")` | 18 |
| `BadRequest(ex.Message)` | 12 |
| `BadRequest(new { message, keys })` | 10 |
| `ProblemDetails` | 0 |

`AddProblemDetails()` is registered and `UseExceptionHandler()` is wired, so unhandled exceptions
produce RFC 7807 - but every *deliberate* 400 produces one of three other shapes. A client cannot
write one error handler. The frontend's `apiErrorMessage` already has to guess.

**Recommendation.** One shape, `ProblemDetails`, everywhere. `PluginExceptionFilter` already does
this correctly and is the model to copy. This is a breaking change for any existing client, which is
an argument for doing it *before* 1.0 rather than after.

**Implemented.** All 41 call sites now go through `Invalid(detail)` on `PlannerControllerBase`,
which returns RFC 7807 with the message in `detail` - where the SPA's `apiErrorMessage` already
looked first, so the frontend needed no change.

The structured responses became ProblemDetails **extensions** rather than bespoke bodies, so a
client that only understands the base shape still reads the message while one that knows about
`keys` can highlight them. The `installed = false` and `removed = false` flags in the plugin
install errors were dropped: the 400 already said that, and checking the SPA showed it only reads
those on the success path.

Six controllers derived from `ControllerBase` rather than `PlannerControllerBase` and so had
neither the helper nor `CurrentUser`. All of them now share the base.

**The guard for this was vacuous when first written, and the standards caught it.** A reflection
test scans controller IL for a call to `BadRequest`. Reintroducing one on purpose left it green:
almost every action is `async`, and an async method's own IL builds a state machine while the code
you wrote lives in a compiler-generated `MoveNext`. It scans both now, and the same mutation fails
it with the offending action named. Section 1.4 of CodeStandards exists for precisely this, and
this is the second time it has paid for itself.

### D3. No `Directory.Build.props` in core (low)

The plugins repository has one. Core does not, so `Nullable`, `ImplicitUsings` and `TargetFramework`
are repeated in every csproj. They currently agree; nothing keeps them agreeing.

**Recommendation.** Add one, and use it to turn on a slightly stricter analyzer level while you are
there. `AnalysisLevel` and `EnforceCodeStyleInBuild` would catch a category of thing this review had
to look for by hand.

**Implemented.** `Directory.Build.props` now owns `TargetFramework` and `Nullable`, removed from all
twelve csproj files.

Two corrections to the finding:

- **They did not "currently agree".** `ImplicitUsings` was `enable` in six projects and `disable` in
  six, and the split is not accidental: the projects forming the published contract (`PluginSdk`,
  `PluginSdk.Data`, `Dtos`, `DataAccess`) disable it, so every using a reader needs is written in
  the file. Unifying them is a decision with a real diff, so it stays per-project, with the reason
  recorded in the props rather than left to be rediscovered.
- **`EnforceCodeStyleInBuild` on its own does nothing.** There was no `.editorconfig` anywhere in
  either repository, and IDE rules stay silent until a severity is configured. Setting the property
  and stopping there would have looked like a quality gate and been decoration.

So there is now a deliberately short `.editorconfig`. Each rule was measured against the tree first
and the tree brought to zero for it:

| Rule | Found | Now |
| --- | ---: | ---: |
| IDE0005 unused using directives | 196 | 0 |
| IDE0011 braces on single-statement blocks | 4 | 0 |

Reporting IDE0005 during a build requires `GenerateDocumentationFile`, which in turn produces 4,326
CS1591 "missing XML comment" warnings - this codebase comments what needs explaining rather than
everything. Those are suppressed by name in the props, because leaving them would bury the 200 that
meant something. Net build warnings are unchanged at 48 (NuGet metadata and two pre-existing
CS8625), with ~200 real ones fixed.

Formatting is not enforced: the codebase mixes block-scoped and file-scoped namespaces, and picking
one would rewrite every file for no reader-facing benefit.

### D4. Large files

| File | Lines |
| --- | ---: |
| `CardEditorDialog.tsx` | 1,373 |
| `TaskImportService.cs` | 1,232 |
| `CardService.cs` | 1,196 |
| `types.ts` | 1,189 |
| `BoardPage.tsx` | 1,174 |
| `store/api.ts` | 1,007 |

`types.ts` and `api.ts` are the ones I would split first, because they are the files a plugin author
reads. Both are already logically sectioned by comment; turning those sections into modules
(`types/cards.ts`, `api/cards.ts`) is mechanical and makes the SDK's re-exports legible.

**Both split.** `types.ts` is 1,094 lines to 25; `store/api.ts` is 1,010 to 30. Both remain barrels,
so the ~135 files importing `../types` and the ~60 importing `../store/api` are untouched - this is
a change to where things live, not to how they are imported. Importing `./types/cards` directly
works and is clearer in new code.

| | Modules | Contents |
| --- | --- | --- |
| `types/` | 12 | 93 DTOs by domain |
| `store/endpoints/` | 13 | 128 endpoints, 129 hooks |

`api.ts` was **not** mechanical, which the finding assumed. A `createApi` call cannot simply be cut
up: the split uses RTK Query's own `injectEndpoints`, so there is still exactly one slice and one
cache - `apiBase.ts` creates it, each module injects, the barrel re-exports. That matters for
plugins, which call `api.enhanceEndpoints({ addTagTypes })` on the live slice at import time and
need there to still be one slice to enhance.

**The comment sections had drifted, which is the argument for splitting rather than against it.**
Eight card endpoints - `getCard`, `createCard`, `updateCard`, `deleteCard` among them - sat under
the `// ---- Link types ----` comment in the original file. Partitioning on those comments put core
card operations in a module called `workflow`, which would have made the file harder to search than
the flat list it replaced. They were re-homed to `cards`. Nobody notices a section comment drifting
in a thousand-line file; a filename that is wrong is noticed immediately.

Verified by comparing the surface rather than trusting the transformation: **128 endpoints before,
128 after, none missing, none added, no orphan hooks**, plus typecheck, 236 tests and a production
build. One genuine break surfaced - `useLazyGetCardQuery`, an auto-generated lazy hook the original
export list had that a naive regeneration did not.

`CardEditorDialog.tsx` (1,373) and the two large services are untouched, as the finding suggests.

`CardEditorDialog` is large because it is genuinely the app's densest screen, and it is already
factored into sub-components internally. Lower priority.

## E. Opinions

Offered as opinions, not findings.

**The specs are the most valuable thing here and they are also a liability if they go stale.**
Thirty-one of them, several now describing decisions that later changed (`NextcloudDeployment.md`
carries a superseded note; `CardTypes.md` still says "Planning. No code written yet" for work that
shipped). Before release, a status header on each - Implemented / Partial / Rejected / Superseded -
would let a newcomer know what they are reading. It is an hour of work and it is the difference
between a documentation set and an archive.

**I would not ship `SDK_MAJOR = 1` until B1 and B2 are settled.** Everything else on this list can
be fixed in a patch release. The contract cannot. If the release timeline is tight, my suggestion is
to ship the *app* at 1.0 and label the plugin SDK explicitly as preview, with the two contract
questions called out. That buys the time to get the extension model right without holding up the
product, and it is more honest than a 1.0 you intend to break.

**The frontend's logic-only test discipline is a defensible choice and should be written down.**
177 tests, no rendering, no jsdom. It is fast and it has clearly pushed logic out of components into
testable modules, which is why the browse modules and `quickAdd.ts` exist. But a newcomer will
assume it is an omission and "helpfully" add React Testing Library. One paragraph in
`CodeStandards.md` saying it is deliberate, and what the alternative is when rendering genuinely
needs a test, prevents that.

**The `agileplanner-core` / `agileplanner-full` chart split is good** and I would resist collapsing
it. A consumer who wants the planner without four companion services can have it, and that is
exactly the shape an integrator wants.

**On "clean and readable before other devs integrate":** the thing most likely to frustrate an
integrator is not any item above individually. It is D2 plus B4 together - an API with no published
contract and three error shapes. Someone integrating will spend their first afternoon discovering
both empirically. Those two are the highest ratio of "annoyance removed" to "effort".

## Suggested order

Grouped by whether it should block the first release.

**Before 1.0, because they are contracts or security:** all done.

1. ~~A1 - give the API its own audience~~ **done**
2. ~~B2 - get plugin domain out of core's contract~~ **done**
3. ~~B1 - generalise lifecycle hooks~~ **done** (shape settled; more events are additive)
4. ~~D2 - one error shape~~ **done**
5. ~~A2(1) - document the frontend plugin trust model honestly~~ **done**
6. ~~A3 - close CORS~~ **done**

**Before 1.0 if there is room, because they are cheap and visible:**

7. B4 - publish OpenAPI
8. D1 - guarded storage helper
9. ~~B3 - stop advertising Poker~~ **done**
10. B5 - plugin testing package
11. E - spec status headers

**After 1.0, because they are internal quality:**

12. C1 to C5 - the duplication cluster
13. D3 - Directory.Build.props and analyzers
14. D4 - split `types.ts` and `api.ts`
15. A4 - rate limiting

**Needs its own decision, not a fix:**

16. A2(2) - moving tokens out of `localStorage`. **Specified** in `Specs/TokenStorage.md`. The
    reason it needs one: `HttpOnly` cookies can only be set by a server, and no server-side
    component of AgilePlanner is in the token path today - the SPA talks to Keycloak directly.
    So this is a new `AuthController`, a Keycloak client change and the removal of the `/auth`
    proxy, not an edit to `auth.ts`. The spec leaves one decision open: whether to proxy the
    existing direct grant or move to authorization code with PKCE at the same time.

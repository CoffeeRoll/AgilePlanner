# Code quality review

> **Status:** Reference - Findings from the pre-release read of 2026-09-18.

A pre-release read of all five repositories, aimed at the question "what will a third-party
developer hit when they try to build against this, and what will they think of us for it".

Nothing here is implemented. Every number below is measured against the tree rather than estimated,
and the commands that produced them are noted where it matters.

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

### A1. The API accepts any token from the realm (high)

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

### A2. Frontend plugins run with no boundary at all (high, for an extensible product)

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

### A3. CORS is fully open and not environment-gated (medium)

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

### A4. No rate limiting and no request size limits (medium)

Neither `AddRateLimiter` nor any `RequestSizeLimit` / `MultipartBodyLengthLimit` appears anywhere in
the API. The import path has a sensible `TaskTransferLimits.MaxItems = 1000` cap on *items*, but
nothing caps the bytes that arrive before that count is known, and nothing caps request rate on any
endpoint.

For an internal tool this is fine. For something installable by strangers it is the first thing a
security reviewer will ask about.

**Recommendation.** ASP.NET Core's built-in rate limiter with a permissive global policy, plus a
body size limit on the import and any other upload endpoint. Small change, removes an easy question.

### A5. Secrets in the reference deployment (low, but fix before publishing)

`ArtifactKeeper.txt` at the repo root carries `admin/Admin123!` in plain text, and the seeded
Keycloak users use literal passwords (`Admin123!`, `Member123!`). These are documented as
development-only and `SeedMemberUsers` defaults off, which is the right design.

**Recommendation.** Make sure `ArtifactKeeper.txt` is git-ignored or removed before the repository
goes public, and have the first-run docs say in one line that the seeded credentials are for a
laptop and nothing else.

## B. The SDK and extensibility

The part the brief asked for most attention, and the part with the most to fix, because an SDK's
mistakes are the ones you cannot take back after 1.0.

### B1. Lifecycle hooks exist for cards and nothing else (high)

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

### B2. Core's plugin contract names a specific plugin's domain (high)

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

### B3. A user-visible consequence of the same leak (low severity, quick fix)

`features.ts` `PROJECT_TYPE_INFO` advertises the features of each project type, and three of the
five entries include "Poker". That text renders in `CreateProjectDialog`. If the planning poker
plugin is not installed, the project creation dialog promises a feature that does not exist.

**Recommendation.** Drop plugin names from the copy, or compose the list from installed plugins.

### B4. No published API contract (medium)

`MapOpenApi()` and the Swagger UI are inside `if (app.Environment.IsDevelopment())`. A deployed
instance exposes no machine-readable contract, so an integrator's options are to read the
TypeScript client or the controllers.

**Recommendation.** Either serve OpenAPI in production (it is a description of endpoints that are
already authenticated, so the disclosure is minimal), or generate `openapi.json` at build time and
publish it as a release artifact. The second is probably better: a versioned contract people can
diff between releases.

### B5. No testing story for plugin authors (medium)

The plugins repository has tests, and core has `PluginDataSurfaceTests` and friends. But an external
author gets no harness: nothing equivalent to `CardServiceHarness`, no in-memory `IPluginData`, no
documented way to test a resource provider without a running instance.

`AgilePlanner.Plugin.Template` is 283 lines and is the natural home for this.

**Recommendation.** Ship a small `AgilePlanner.PluginSdk.Testing` package with fakes for
`IPluginData`, `IProjectAccess` and `IWorkItemAccess`, and add one worked test to the template. This
is the cheapest thing on this list that most improves the third-party experience.

### B6. Two different compatibility mechanisms (low)

The frontend gates on `SDK_MAJOR` compared against a manifest range. The backend gates on assembly
versions listed in `PluginContractVersions.Gated`. Both are reasonable; nothing ties them together,
and nothing documents what a plugin author should put in their manifest for a given core release.

**Recommendation.** One page in `Specs/PluginSdk.md`: the compatibility table, what a major bump
means on each side, and the deprecation policy. Deprecation policy especially - "how long does a
plugin keep working" is the first question a serious integrator asks.

### B7. Missing frontend slots

For completeness, the slots that exist are: requirement tabs, requirement actions, card actions,
pipeline actions, pipeline step pickers, nav items, routes, chip colors. There is no slot for the
board, the dashboard, sprint or project settings pages. Whether those are needed depends on the
plugins you expect; worth deciding deliberately rather than by omission.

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

### C2. `defaultDescending` is exported from all six browse modules

`sprintBrowse`, `epicBrowse`, `requirementBrowse`, `testPlanBrowse`, `workItemBrowse` and
`archiveBrowse` each export a `defaultDescending`. The browse modules are otherwise a good pattern -
pure logic, individually tested - and this is the one piece of them that is genuinely shared.

**Recommendation.** One `browse.ts` with the shared helper; the six keep their subject-specific
logic.

### C3. The view-mode toggle is written four times

`SprintsPage`, `EpicsPage`, `RequirementsPage` and `TestPlansPage` each declare
`type ViewMode = "cards" | "table"`, a `setViewMode` that writes `localStorage` directly, and a
`chooseSort`. `Specs/QuickAdd.md` already proposes a `<DataView>` that would absorb these; this is a
second vote for it.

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

### C5. Smaller repeats

- `ToUtc` is a private static in `CardService`, `SprintService` and `TaskImportService`.
- Seven services have an identical `GetDtoAsync` body (`x is null ? null : _mapper.Map<...>(x)`).
- Delete-confirmation dialogs are hand-rolled in six components with near-identical copy.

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

### D2. Three different error shapes on one API (medium)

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

### D3. No `Directory.Build.props` in core (low)

The plugins repository has one. Core does not, so `Nullable`, `ImplicitUsings` and `TargetFramework`
are repeated in every csproj. They currently agree; nothing keeps them agreeing.

**Recommendation.** Add one, and use it to turn on a slightly stricter analyzer level while you are
there. `AnalysisLevel` and `EnforceCodeStyleInBuild` would catch a category of thing this review had
to look for by hand.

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

**Before 1.0, because they are contracts or security:**

1. A1 - give the API its own audience
2. B2 - get plugin domain out of core's contract
3. B1 - generalise lifecycle hooks (or explicitly label the SDK preview)
4. D2 - one error shape
5. A2(1) - document the frontend plugin trust model honestly
6. A3 - close CORS

**Before 1.0 if there is room, because they are cheap and visible:**

7. B4 - publish OpenAPI
8. D1 - guarded storage helper
9. B3 - stop advertising Poker
10. B5 - plugin testing package
11. E - spec status headers

**After 1.0, because they are internal quality:**

12. C1 to C5 - the duplication cluster
13. D3 - Directory.Build.props and analyzers
14. D4 - split `types.ts` and `api.ts`
15. A4 - rate limiting

**Needs its own decision, not a fix:**

16. A2(2) - moving tokens out of `localStorage`. Real work, real benefit, and it interacts with the
    Keycloak flow. Worth a spec of its own rather than a line item here.

# AgilePlanner.PluginSdk

> **Status:** Implemented - The contract a plugin is built against.

The contract assembly shared by the host and every plugin. It contains **only interfaces and
plain data types** — no host logic, no persistence types, no EF, no controllers. A plugin
references this one package, implements the interfaces it cares about, and is discovered at
startup; the host never references plugin assemblies back.

That one-way dependency is the point of the project: it is the entire surface a plugin can
see, so the host is free to change everything behind it.

> This document describes the SDK **file by file**. For the authoring workflow — how to build,
> deploy, and configure a plugin end to end — see [PLUGINS.md](../PLUGINS.md).

## How the pieces fit

There is exactly one required interface. Everything else is opt-in.

```
IAgilePlannerPlugin          ← required entry point; registers services
└── ConfigureServices(...)
    ├── IResourceProvider          reference graph (resolve / refresh / search / content)
    ├── IRepositoryProvider        source control: list repos, create branches
    ├── IPipelineRunner            CI: trigger a run of a linked job
    ├── IWikiPageProvisioner       provision external wiki pages
    ├── ICardFieldContributor      extra fields in the card editor
    ├── ICardLifecycleHook         react to card created/updated/deleted
    └── IEntityLifecycleHook       observe anything created/updated/deleted/transitioned
```

Two conventions run through every capability interface:

- **`Key`** — a stable string (`"gitea"`, `"jenkins"`) that identifies the implementation.
  It is persisted on resolved refs, namespaces stored plugin state, and matches a capability
  to its resource provider. Changing it orphans existing data.
- **Never throw for expected failures.** Unreachable services, bad credentials, and missing
  records are normal operating conditions. Return empty, null, or a result object carrying an
  error message. The host treats an exception as a bug, logs it, and moves on.

Capabilities are filtered per project by the host's `PluginGate`, so an administrator
disabling a plugin removes its providers, fields, and hooks from that project's requests
without any plugin-side involvement.

---

## File reference

### `AgilePlanner.PluginSdk.csproj`

The project definition. Three decisions matter to plugin authors:

- **`net10.0`**, `Nullable` enabled, `ImplicitUsings` **disabled** — matching the rest of the
  repo, so SDK files carry explicit `using` directives.
- **`FrameworkReference` on `Microsoft.AspNetCore.App`** rather than individual NuGet
  packages. Plugins inherit DI, configuration, options, logging, and `IHttpClientFactory`
  *from the host's runtime*. This is what lets a deployed plugin folder be nearly
  dependency-free — those assemblies are already loaded, so shipping copies would risk
  loading a second, conflicting version.
- A `Description` that points at PLUGINS.md, surfaced if the SDK is ever packed.

### `IAgilePlannerPlugin.cs`

**The one required interface.** At startup the host scans its plugins directory, instantiates
every implementation it finds, and calls `ConfigureServices(IServiceCollection, IConfiguration)`.

Members:
- `Name` — display name, used in startup logs and the system settings plugin list.
- `ConfigureServices(services, configuration)` — register providers, bind options sections,
  add typed `HttpClient`s.

Everything a plugin does flows from what it registers here. There is no manifest file, no
attribute scanning, and no second registration step — if a capability is in the container,
the host finds it via `IEnumerable<TCapability>` injection.

### `IResourceProvider.cs`

**The primary extension point**, and the plugin seam of the reference graph. A provider owns
one class of external resource: it recognizes raw user input, normalizes it into a
`ResourceDescriptor`, and optionally keeps it fresh, searchable, and readable in-app.

Identity and ordering:
- `Key` — provider key stored on every ref it resolves.
- `DisplayName` — for UI labels.
- `Priority` — resolution order, lower first; catch-all providers sit high so specific
  providers get first refusal.
- `Kinds` — the resource kinds it can produce, letting UIs stay provider-agnostic.
- `InputHint` — human text describing what input it understands.

Required behavior:
- `CanResolve(input)` — a **cheap, synchronous, no-I/O** syntactic check. The registry only
  calls `ResolveAsync` on providers that claim the input, so this is the filter that keeps
  resolution from fanning out network calls across every plugin.
- `ResolveAsync(input, projectId, ct)` — produces a descriptor, or `null` to pass the input to
  the next claiming provider. **Providers should degrade rather than fail:** if the backing
  service is down, return a descriptor built from the input alone (with `Synced = false`)
  instead of throwing, so a paste still creates a usable link.
- `RefreshAsync(snapshot, ct)` — re-reads live title/status/metadata for a stored ref. `null`
  means "nothing fetched", and the caller keeps its cached values.

Optional members, all with default implementations so existing plugins keep compiling:
- `PublicBaseUrl` — browser-facing base URL, for provider-specific UI actions.
- `SearchAsync(query, projectId, ct)` — typeahead so users can confirm a reference exists
  before attaching it. Defaults to no hits.
- `GetContentAsync(snapshot, ct)` — fetches the resource's **body**, not just metadata, for
  inline rendering (the Wiki.js provider returns page markdown so requirement docs render
  their wiki page in-app). Defaults to `null`.

Also declared in this file:
- **`ResourceSearchHit`** — a search result pairing a `Descriptor` to preview with the exact
  `Input` string that is *guaranteed* to resolve back to it. Carrying the input rather than an
  id is what keeps attach-from-search working through the same path as a manual paste.
- **`ResourceContent`** — a renderable body: `Format` (currently always `"markdown"`), `Body`,
  optional `Title` and `UpdatedAt`.

### `ResourceDescriptor.cs`

The two data types that move between host and provider.

**`ResourceDescriptor`** — the normalized result of resolving input; everything the reference
graph needs to create or update a node. `Provider`, `Kind`, `Uri`, and `Title` are required;
`Url`, `ExternalId`, `Status`, and `MetadataJson` are optional enrichment.

- **`Uri` is the canonical identity and the per-project dedupe key.** Two resolutions that
  produce the same `Uri` are the same resource, so providers must normalize aggressively —
  trailing slashes, alternate hostnames (`BaseUrl` vs `PublicUrl`), and casing all have to
  collapse to one value.
- **`Synced`** distinguishes a descriptor backed by live provider data (sets `LastSyncedAt`)
  from one assembled by parsing the input alone. This is what makes graceful degradation
  visible to the host instead of silently caching a guess as fact.

**`ResourceRefSnapshot`** — a read-only view of an already-stored node, handed to providers for
`RefreshAsync` and `GetContentAsync`. Its purpose is isolation: **plugins never see the host's
persistence types**, so entity and schema changes can't break them, and a provider cannot
mutate stored state as a side effect of a refresh.

### `ProviderEndpointOptions.cs`

A shared configuration shape for providers backed by an external service. Plugins subclass it
and bind their own section (e.g. `ResourceProviders:Gitea`).

- `BaseUrl` — API-reachable base URL, used for enrichment calls.
- `PublicUrl` — browser-facing URL when it differs from `BaseUrl`. Both exist because a
  containerized deployment reaches a service at one address while users paste links from
  another; **pasted input is matched against both**, so a link a user copied from their
  browser still resolves.
- `Token` — optional API token for authenticated enrichment.
- `Username` / `Password` — service-account credentials as an alternative for services where
  the provider logs in itself (Wiki.js uses its local admin).

### `IRepositoryProvider.cs`

**Optional capability: source-control hosting.** Powers the "create a branch from this task"
flow and repository pickers. The host fans out to every registered provider (gated per
project), so the UI never names a specific service.

Interface members: `Key`, `DisplayName`, `ListRepositoriesAsync(ct)`,
`ListBranchesAsync(repoFullName, ct)`, and
`CreateBranchAsync(repoFullName, newBranch, fromBranch, ct)`.

Supporting types:
- **`RepositoryInfo`** — `FullName` (provider-scoped, e.g. `owner/repo`), `DefaultBranch`,
  `HtmlUrl` for the browser, and `CloneUrl` for a CI agent. The two URLs are separate because
  the audiences are.
- **`CreatedBranch`** — the new branch's `Name` and, when constructible, its `Url`.
- **`BranchCreationResult`** — either a `Branch` or a user-presentable `Error` string, built
  through the `Ok(...)` / `Fail(...)` factories. This is the file's clearest expression of the
  no-throw rule: branch creation fails for *ordinary* reasons (name conflict, auth, service
  down), and each deserves a specific message rather than a generic 500. List operations
  follow the same principle by returning empty on failure.

### `IPipelineRunner.cs`

**Optional capability: triggering CI runs.** The host locates a pipeline's linked CI job
reference (a Jenkins job attached in its references panel), then hands the job URL to whichever
runner's `Key` matches that reference's provider.

Interface members: `Key`, `DisplayName`, `CanRun(jobUrl)`, and
`TriggerAsync(jobUrl, context, ct)`.

Supporting types:
- **`PipelineRunContext`** — who is triggering and what to run.
  - `UserName` for attribution.
  - `UserAccessToken` — the caller's SSO access token, forwarded verbatim. Because every
    service shares the same Keycloak realm, a runner can trigger the build **as the requesting
    user** rather than as a service account. It may be null, and runners must fall back to
    their own credentials.
  - `Definition` — the pipeline text (e.g. a Jenkinsfile). When the CI service supports it,
    runners sync this onto the job before triggering, so the stages the user edited in
    AgilePlanner are what actually execute. Null means "trigger the job as-is".
- **`PipelineRunResult`** — `Started`, a human-readable `Message` (`"Build queued"`,
  `"Jenkins rejected the request…"`), and a `Url` to watch the run or queue item. As
  elsewhere, failure is a result with `Started = false`, never an exception.

### `IWikiPageProvisioner.cs`

**Optional capability: provisioning documentation pages in an external wiki.** The
requirements editor uses the first registered implementation for its "Edit on Wiki.js" flow;
with no implementation registered, the feature stays hidden rather than erroring.

A single method, `EnsurePageAsync(path, title, markdown, ct)`, with carefully chosen
semantics: it creates the page seeded with the given markdown **only when it doesn't already
exist**, and never overwrites an existing page. That makes it safe to call repeatedly from the
UI — the seed content is a starting point, not a template the host keeps re-imposing over
someone's edits. Returns `null` when the wiki is unconfigured or unreachable.

**`WikiPageLink`** is a record of the page's `Url` and `EditUrl`, separated because a wiki's
view and edit routes differ.

### `ICardFieldContributor.cs`

**Optional capability: contributing extra fields to work items**, without touching the core
`Card` schema and — notably — **without any frontend plugin code**. The card editor renders
the declared fields generically.

Interface members: `Key` (namespaces stored values and groups the fields), `DisplayName`
(section heading in the editor), and `Fields`, which is static per contributor and computed
once at startup.

**`CardFieldDefinition`** declares one field: `Key`, `Label`, a `Type` of `"text"` (default),
`"number"`, `"date"`, or `"select"`, `Options` for a select, and an optional `Placeholder`.
Two more decide how the advanced search treats it (Specs/AdvancedSearch.md, Plugins):
`Searchable` (default true) keeps it out of search when false, and `OptionOrder` says whether a
select's options are a scale: `HighestFirst` (Critical, High, Medium, Low), `LowestFirst` (S, M,
L, XL), or `None`, the default, which is matched but never compared.

Storage is namespaced: values live in the card's plugin state under
`{contributor key}.{field key}`, so two plugins can both contribute a `priority` field without
collision. Fields are advertised per project through the plugin gate, and **disabling a plugin
hides its fields while keeping stored values** — re-enabling it restores the data rather than
having quietly discarded it.

### `ICardLifecycleHook.cs`

**Optional capability: reacting to work items being created, updated, or deleted.** The host
tells every registered hook (gated per project).

**When each event is raised.** `Created` for a card made through the API or by a plugin; `Updated` for every later write to
it, whichever screen or call made it (the editor's save, a board drag, a reorder, a change of
state, flags, dates, assignee, sprint, epic or parent, coming back from the archive, and being
handed back to the backlog when its sprint completes); `Deleted` when it is archived or
removed. A container that closes or reopens because of its children is itself updated, so
the hook hears of that too. A file import raises nothing: it carries the plugin's own stored
data with it.

Every write to a card ends in one step in core (`CardChanges`), and that step is what raises
these, so a new way of changing a card cannot leave the hook out. `Created` and `Deleted` are
raised after the card exists or has gone. `Updated` is raised just before the save, with the
card as it is about to be saved, so that what the hook returns is stored by the same save.

Interface members: `Key`, and
`OnCardEventAsync(lifecycleEvent, card, ct)` returning an optional dictionary of
JSON-serializable values, which the host merges into the card's plugin state under `Key`
(ignored for `Deleted`, where there is no card left to write to).

Supporting types:
- **`CardLifecycleEvent`** — `Created`, `Updated`, `Deleted`, with explicit numeric values.
- **`CardSnapshot`** — `Id`, `ProjectId`, `Number` (the per-project sequence behind refs like
  `AGP-42`), `Title`, `Type` (`0=Task, 1=Bug, 2=Story, 3=Epic, 4=Feature`), `State`,
  `AssignedUserId`, and `CompletedAt`. It is a **plain snapshot rather than the tracked
  entity**, so a hook cannot mutate core fields as a side effect.

Two constraints are contractual, not advisory: hooks **must be fast**, since they run inline
with the operation, and **must not throw for expected failures**. A throwing hook is logged
and skipped, and never fails the user's save, so a misbehaving plugin cannot block core card
operations.

### `IEntityLifecycleHook.cs`

**Optional capability: observing things happen across the application, of any kind.** The
general form of the card hook. It cannot write anything back: it is a notification, which is
what makes it safe to raise from anywhere.

Interface members: `Key`, `Kinds` (the kinds the hook wants; empty means all of them), and
`OnEntityEventAsync(context, ct)`.

Supporting types:
- **`EntityKinds`** - string constants, not an enum, so that a new kind is not a change to the
  contract and a plugin can raise events about its own things (`jenkins:pipeline`).
- **`EntityLifecycleEvent`** - `Created`, `Updated`, `Deleted`, and `Transitioned` for a change
  of state that is not a field edit, such as a sprint starting.
- **`EntityLifecycleContext`** - `EntityKind`, `EntityId`, `ProjectId`, `Event`, `Transition`,
  `ActorName` (whoever made the change, as the audit trail names them) and `Details`, a small
  dictionary of text that differs by kind.

**What core raises today:**

| Kind | Events | Details |
| --- | --- | --- |
| `card` | `Created`, `Updated`, `Deleted`, on the same occasions as `ICardLifecycleHook` | `number`, `title`, `state`, and `previousState` when the change moved it |
| `sprint` | `Transitioned` to `activated` or `completed` | `name`, and `committedPoints` on completion |

`EntityKinds` also names `project`, `requirement`, `testrun`, `comment` and `membership`.
Nothing raises those yet, so a hook that asks only for them hears nothing.

Card events come from the same one step in core that raises the card hook, so the two cannot
disagree about when a card changed. The same two constraints apply: a hook must be fast, and a
hook that throws is logged and skipped.

### `ILiveNotices.cs`

**Optional capability: telling open pages that something of the plugin's changed**, so they
reload it instead of polling ([SSE](SSE.md)). Since contract 3.6.

A plugin registers it with `context.Services.AddLiveNotices<MyPlugin>(context.Identity)` and
injects `ILiveNotices<MyPlugin>`, the same shape as `IPluginData<TPlugin>`: the host binds it to
the plugin's own identity, so the plugin's name on every notice is the host's word, not the
plugin's.

Interface member: `Changed(projectId, topic, id)`. A topic is the plugin's own word for what
changed (`session`, `run`); an id says which one, or is null for several. Neither should carry
anything secret, and nothing needs to: a page that hears the notice reloads through the plugin's
own endpoint, which decides what the reader may see.

- **Sent only if the request succeeds**, so a change that is rolled back tells nobody. Outside a
  request it is sent at once.
- **Not sent where the plugin is switched off** for the project.
- **Refused** (`ArgumentException`) for a topic that is not 1 to 64 letters, digits, `.`, `-` or
  `_`, or an id longer than 64 characters.

The page side is in the web SDK: `useLiveNotice(plugin, topic, handler)` calls the handler for
each of the plugin's notices on the topic, and with null whenever the stream (re)opens; and
`useLiveStatus()` says whether the stream is live, so a page keeps polling while it is not.

---

## Implementation status in this repo

The bundled plugins cover most of the surface. (Mattermost implemented `IAgilePlannerPlugin` and
the since-removed `IMemberContactProvider`; both went when it was removed in August 2026.)

| Interface | Implemented by |
| --- | --- |
| `IAgilePlannerPlugin` | Gitea, Wiki.js, Jenkins, Planning poker, Triage |
| `IResourceProvider` | Gitea, Wiki.js, Jenkins |
| `IRepositoryProvider` | Gitea |
| `IPipelineRunner` | Jenkins |
| `IWikiPageProvisioner` | Wiki.js (on the same class as its resource provider) |
| `ICardFieldContributor` | Triage (`TriageFields`) |
| `ICardLifecycleHook` | Triage (`TriageDeadlineHook`) |
| `IEntityLifecycleHook` | *none yet* |
| `ILiveNotices` | *none yet* |

The host's side of the last two: `CardService` injects `IEnumerable<ICardLifecycleHook>` and
`IEnumerable<ICardFieldContributor>`, `CardsController` serves the contributed fields for a
project, and the React card editor renders them generically.

## Compatibility and deprecation

Two gates, one on each tier, and they are checked at different moments. Nothing tied them together
or said what to put in a manifest for a given release (Specs/CodeQualityReview.md B6), which is the
first thing a serious integrator asks.

### The two gates

| | Backend | Frontend |
| --- | --- | --- |
| What is compared | Assembly versions the plugin was **compiled** against | `sdkRange` in the plugin manifest |
| Against | The host's copies of the gated assemblies | The app's `SDK_MAJOR` |
| Where | `PluginContractVersions.Gated` | `sdkIsCompatible` in `plugin-loader.ts` |
| Checked | At load, before any plugin code runs | At load, before the module is constructed |
| Set by | The compiler, from the SDK package version | The plugin author, in `plugin.json` |
| On mismatch | The plugin is refused, naming both versions | The plugin is skipped, naming both versions |

The backend gate needs no author-maintained metadata: every assembly records the version of each
assembly it referenced, so the answer is already in the plugin's reference table and is what the
compiler wrote rather than something anyone can forget to update. The frontend has no equivalent,
so its range is declared.

Both exist for the same reason. `PluginLoadContext` defers the SDK, the DTOs and the data stack to
the host so that contract types unify across the load boundary; the cost is that the version a
plugin compiled against is otherwise ignored, and skew surfaces as a `MissingMethodException` in
the middle of a request, in someone else's deployment, attributed to the wrong thing.

### What to declare

| Core release | `AgilePlanner.PluginSdk` package | Frontend `sdkRange` |
| --- | --- | --- |
| 1.x | `1.0.0` | `^2` |

The two numbers are not the same and are not expected to become the same. They version different
contracts that change for different reasons: the frontend's slot and registry shape moved to 2 when
slots became generic, while the backend interfaces did not change. Trying to keep one number across
both tiers would mean bumping a contract that did not change, which is worse than two honest
numbers.

### What a major bump means

- **Backend.** A gated assembly's major version changes when an existing interface changes shape -
  a removed member, a changed signature, a changed meaning. Adding a new interface, or a new member
  with a default implementation, is additive and does not bump it.
- **Frontend.** `SDK_MAJOR` changes when the registry contract or an existing slot's context type
  changes. Adding a slot is additive. Changing what a slot hands its component is not.

### Deprecation policy

- A contract member that is going away is marked `[Obsolete]` (backend) or `@deprecated`
  (frontend) in the release that supersedes it, with the replacement named in the message.
- It keeps working for **one full major release** after that. A member deprecated during 1.x is
  removed no earlier than 3.0 - it survives all of 2.x.
- A **security** fix may shorten this. Nothing else does.
- Removals are listed in the release notes for the major that performs them, and the deprecation is
  listed in the notes for the release that introduced it, so a plugin author reading one release's
  notes learns about both ends.

The practical consequence: a plugin that builds without warnings against the current SDK will keep
loading across the next major. A plugin building with obsolescence warnings is being told, in
advance and by the compiler, roughly when it will stop.

### Where the frontend version actually comes from

It is declared once and copied twice, and the copies lag:

1. **`vite.config.ts`** — `agilePlannerPlugin({ ..., sdk: "^2" })`. The only place a human edits.
2. **`web/dist/plugin.json`** — written by that build. **This is the file the runtime gate reads**,
   served by `GET /api/v1/plugins/frontend`.
3. **`catalog/catalog.json`** — written by `npm run catalog` from the packed `.nupkg` files, and
   used by the install browser, not by the loader.

So a bump in (1) does nothing until the frontend is rebuilt, and nothing reaches the catalog until
the plugins are re-packed and re-published. Both lags are real and were observed: after `SDK_MAJOR`
moved to 2, the configs said `^2` while every `dist/plugin.json` still said `^1` - so every
first-party plugin frontend was being skipped at load on a developer machine, with the only symptom
being that plugin pages quietly did not appear.

Both are build outputs and both are gitignored, so this is a rebuild away rather than a code change.
The rule worth remembering: **after changing `SDK_MAJOR` or a plugin's declared range, rebuild the
plugin frontends before concluding anything from what the app does.**

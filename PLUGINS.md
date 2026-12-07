# AgilePlanner extensibility

> **Where plugins live.** The first-party plugins moved to the `AgilePlanner.Plugins` repository
> and are built against the published `AgilePlanner.PluginSdk` packages. This repository holds the
> contract, not the plugins. Sections below that name a path like `AgilePlanner.Plugins.Gitea/`
> are describing the shape of a plugin, not a directory in this repo.
>
> A plugin reaches a deployment as a NuGet package installed from a catalog (see
> `Specs/PluginInstallation.md`), not by being built into the image.


AgilePlanner is built to grow into a Jira-class tool through plugins rather than core changes.
This document describes the extension points that exist today and the direction they're headed.

## The reference graph (the "common asset" model)

Everything referenceable is a **`ResourceRef`**: a project-scoped node with a canonical URI,
a provider key, a kind, and cached display metadata (title/status/JSON payload). Work items,
Gitea pull requests, Wiki.js pages, and plain URLs are all the *same node type*, connected by
labeled **`ResourceLink`** edges ("references", "implements", "is documented by", …).

```
ResourceRef (project, provider, kind, uri, title, status, metadata)
    │
    └── ResourceLink (source → target, relation)
```

- Nodes are deduplicated per project by `(ProjectId, Uri)` — attach the same PR to five tasks
  and there is one node with five edges.
- Edges are freeform-labeled and unique per `(source, target, relation)`; attaching twice is
  a no-op, so plugin code can attach idempotently.
- Cards join the graph lazily (`agileplanner://card/{id}`) the first time they reference
  something. Future entity types (requirement documents, releases, OKRs…) join the same way —
  no schema change needed.

## Plugin assemblies (dynamic loading)

External integrations are **out-of-tree plugin assemblies**, loaded dynamically at startup —
the API has no compile-time reference to them. The pieces:

- **`AgilePlanner.PluginSdk`** — the contract: `IAgilePlannerPlugin` (the entry point),
  `IResourceProvider`, `ResourceDescriptor`/`ResourceRefSnapshot`, `ProviderEndpointOptions`,
  and optional capabilities like `IWikiPageProvisioner`. Plugins reference ONLY this.
- **A plugin project** (`AgilePlanner.Plugins.Gitea` / `.WikiJs` / `.Jenkins`
  are the shipped examples): implements `IAgilePlannerPlugin.ConfigureServices(services,
  configuration)` and registers its providers, options bindings, and HTTP clients there.
- **The loader** (`PluginLoader` in the API): at startup it scans `plugins/<Name>/` folders
  (probing the content root and the binary directory), loads each plugin in its own
  `AssemblyLoadContext` — so plugins can carry private dependencies without clashing — and
  calls its `ConfigureServices`. A broken plugin is logged and skipped, never fatal.

Deployment = drop a plugin folder in `plugins/` and restart. In-repo plugins are wired for
the dev inner loop: each project post-builds into `AgilePlanner.ApiService/plugins/`, and the
API csproj carries build-order-only references (no assembly dependency). Two rules keep the
load-context sane: the plugin's csproj references the SDK with `Private="false"` (the host's
copy must be the only one), and framework/`Microsoft.*` assemblies always resolve from the
host.

**Enable/disable**: system administrators (Keycloak realm role `admin`) toggle loaded plugins
on the **System settings page** (`/system`, backed by `GET/PUT api/v1/system/plugins`). State
persists in the `SystemSettings` table, and toggling takes effect immediately — the
`PluginGate` filters a disabled plugin's providers (and capabilities like the wiki page
provisioner) per request, so its references stop resolving/searching/enriching and its UI
actions disappear without a restart. Existing references are kept; they just stop refreshing.

## Resource providers (the provider interface)

A **provider** teaches the graph about one class of resources. It's a single interface in
`AgilePlanner.PluginSdk/IResourceProvider.cs`:

| Member | Purpose |
| --- | --- |
| `Key`, `DisplayName`, `Kinds`, `InputHint` | Identity + capability advertisement (drives generic UIs) |
| `Priority` | Resolution order; catch-alls use high values |
| `CanResolve(input)` | Cheap syntactic claim check (no I/O) |
| `ResolveAsync(input, projectId, ct)` | Turn pasted input into a normalized `ResourceDescriptor` |
| `RefreshAsync(ref, ct)` | Re-read live metadata for a stored ref |
| `SearchAsync(query, projectId, ct)` *(optional)* | Typeahead hits, each with a ready-to-attach input string |
| `PublicBaseUrl` *(optional)* | Browser-facing base URL of the backing service, for provider-specific UI actions |
| `GetContentAsync(ref, ct)` *(optional)* | The resource's live body (markdown) for in-app rendering |

**To add a provider:** create a plugin project referencing the SDK, register the provider in
your plugin's entry point, and drop the build output in `plugins/`:

```csharp
public sealed class MyPlugin : IAgilePlannerPlugin
{
    public string Name => "My integration";
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        => services.AddScoped<IResourceProvider, MyProvider>();
}
```

That is the entire integration. The `ResourceProviderRegistry` fans input out by priority; the
`/api/v1/resources/providers` endpoint advertises the new provider; the React UI renders it
generically (name from the endpoint, colors fall back gracefully). No backend or frontend core
changes are required. (The app's own entities — cards, requirements, pipelines, plain links —
are built-in providers inside the API, since they need database access.)

**Design rules for providers**

1. *Degrade gracefully.* If your backing service is down, resolve from input parsing alone
   (`Synced = false`) rather than failing — referencing must never depend on availability.
2. *Canonical URIs are identity.* Pick a stable scheme (`gitea://owner/repo/pull/7`) so the
   same resource pasted in different URL shapes dedupes to one node.
3. *Cache display data, not truth.* `Title`/`Status`/`MetadataJson` are cached copies; the
   source of truth stays in the provider's system. `RefreshAsync` reconciles on demand.
4. *Claim narrowly.* `CanResolve` should only claim input you genuinely own (e.g. URLs on your
   configured host) so the catch-all link provider can handle the rest.

### Built-in providers

| Key | Claims | Enrichment |
| --- | --- | --- |
| `card` | Work item refs (`AGP-42`), same project | Live title/state from the DB |
| `requirement` | Requirement refs (`REQ-7`), same project | Live title/status from the DB |
| `pipeline` | Pipeline refs (`PL-3`), same project | Live title from the DB |
| `gitea` | URLs on the configured Gitea host: PRs, issues, commits, repos | Gitea REST API (optional token) |
| `jenkins` | URLs on the configured Jenkins host: jobs (incl. folders), builds | Jenkins JSON API (optional user+token); job color → status, build result |
| `wikijs` | URLs on the configured Wiki.js host: pages | GraphQL (self-service admin login or API token) |
| `link` | Any http(s) URL (fallback, priority 1000) | none |

Jenkins runs as a companion container (host port 8090, `Jenkins/DockerFile`): Jenkins LTS with
the pipeline/git/gitea plugins preinstalled and configuration-as-code — no setup wizard.
Sign-in is **Keycloak SSO** (same realm as everything else, via the oic-auth plugin; the
plugin no longer offers a local escape-hatch login, so Jenkins is anonymous-read-only if
Keycloak is down). The companion Gitea is registered as a Gitea server for org-scanning/multibranch jobs,
and checkouts use `http://gitea.dev.internal:3000/{owner}/{repo}.git`. The AppHost wires
`ResourceProviders__Jenkins__BaseUrl` automatically; the provider reads anonymously
(anonymous read is enabled), so no token setup is needed. Point `BaseUrl` elsewhere (or clear
it to make the provider inert) for external Jenkins instances.

Configuration (`ResourceProviders` section / env):

```
ResourceProviders__Gitea__BaseUrl    (AppHost wires localhost:3000; https when the dev cert exists)
ResourceProviders__Gitea__PublicUrl  (only if pasted URLs differ from BaseUrl)
ResourceProviders__Gitea__Token      (optional, for private repos)
ResourceProviders__WikiJs__BaseUrl   (AppHost wires localhost:3001; https when the dev cert exists)
ResourceProviders__WikiJs__Token     (optional, enables title enrichment)
```

URL matching compares host + port only (scheme-agnostic), so links pasted as http keep
resolving after a service moves to https.

## HTTP API

```
GET    /api/v1/resources/providers                 registered plugins (key, name, kinds, hint, public base URL)
GET    /api/v1/resources/search?projectId=&q=      typeahead across all providers (hits carry attach input)
GET/POST /api/v1/resources/pipelines/{id}          a pipeline's references / attach to a pipeline
POST   /api/v1/resources/resolve                   { projectId, input } → preview (nothing persisted)
GET    /api/v1/resources/cards/{cardId}            the card's references (both edge directions)
POST   /api/v1/resources/cards/{cardId}            { input, relation? } → resolve + attach (idempotent)
GET    /api/v1/resources/requirements/{id}         same, for a requirement document
POST   /api/v1/resources/requirements/{id}         same, for a requirement document
DELETE /api/v1/resources/links/{linkId}            detach
POST   /api/v1/resources/{refId}/refresh           re-sync cached metadata via the provider
```

All endpoints enforce project membership (read for GET/refresh, edit for attach/detach). The
subject ("cards", "requirements") is just a route segment; the frontend `ReferencesPanel`
component and the `getEntityResources`/`attachEntityResource` RTK endpoints take it as a
parameter, so a future entity type needs only its two routes plus an `Ensure…RefAsync`.

## Requirements editor (built on the graph)

`/projects/{id}/requirements` — requirement documents (`Requirement` entity, refs `REQ-{n}`,
statuses draft → in-review → approved → implemented / obsolete, markdown body). Each
requirement is a graph node (`agileplanner://requirement/{id}`): its editor embeds the same
`ReferencesPanel` used by cards, so a requirement links to the Wiki.js pages that elaborate it
and the work items / Gitea PRs that implement it — and any card can reference a requirement by
typing `REQ-7` in its own References box. CRUD API: `api/v1/requirements` (member-gated).

The editor renders the markdown body (GitHub-style Write/Preview; react-markdown + GFM), and
the **wikijs provider plugin** powers the deep wiki integration:

- **"Edit on Wiki.js"** (`POST resources/requirements/{id}/wiki-page`): the server *creates*
  the wiki page — seeded with the requirement's markdown, under a per-project root node
  (`{project-key}/requirements/req-{n}`) — links it ("is documented by"), and the UI opens the
  wiki editor. Idempotent: an existing page is never overwritten.
- **Inline wiki view** (`GET resources/{refId}/content` → the provider's `GetContentAsync`):
  once a wiki page is linked, the editor gains a "Wiki page" tab rendering the page's live
  markdown, and defaults to it — the wiki becomes the document's source of display.
- **Auth is self-service**: the provider logs into Wiki.js with the local admin credentials
  the AppHost wires (`ResourceProviders__WikiJs__Username`/`Password`), caching the JWT. A
  `ResourceProviders__WikiJs__Token` API key takes precedence when configured.

## Reaching core data (`IPluginData`)

A plugin that needs core records — work items, comments, sprints, the reference graph — goes
through `IPluginData<TPlugin>`. Full design in `Specs/PluginDataAccess.md`; what a plugin author
needs:

**1. Declare what you need.** Implement `IPluginCapabilityDeclaration`. Nothing is implicit, and a
capability you don't declare can never be granted:

```csharp
public PluginCapabilityManifest Capabilities => new()
{
    Required = [PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsWrite],
    RequiresSystemActor = false,
    Rationale = "Shows the task being estimated and writes the agreed story points to it.",
};
```

**2. Register data access** from `IAgilePlannerPluginWithContext.ConfigureServices` — the identity is
issued by the host, so it can't be borrowed or self-declared:

```csharp
context.Services.AddPluginData<MyPlugin>(context.Identity);
```

**3. Say who you are acting as.** There is no ambient caller:

```csharp
var card = await _data.AsUser(User).WorkItems.GetAsync(cardId, ct);   // capped by that person
var card = await _data.AsPlugin().WorkItems.GetAsync(cardId, ct);     // needs the project's opt-in
```

Areas: `WorkItems`, `Comments`, `Sprints`, `Graph`. Updates are patches — `new UpdateWorkItem
{ StoryPoints = 5 }` touches nothing else. **Denied throws** `PluginAccessDeniedException`;
**not found returns null/false**. Ceilings live in `PluginDataLimits`.

Two things that catch people out:

- **Your `Required` set is granted when the plugin first loads** — installing it is the consent, since
  it was already running in-process with its own schema. Two exceptions: `workitems:delete` and
  `projects:admin` always need an admin's explicit yes, and `Optional` is off until someone turns it
  on. If you later **add** a capability, what you had keeps working and the new one is denied until
  approved — so ship the addition expecting it to be dormant at first.
- **Authority follows the record's owning project**, not the project your plugin is working in.
  Seeing a card via a program, a public project, or a graph link never confers rights over it — so
  check `card.ProjectId` yourself if your feature requires the record to be *yours*.

Writing a lifecycle hook or field contributor? Inject `IChangeOrigin` to tell your own plugin's
writes from a person's, and decline to react to your own.

**Removed:** `IWorkItemAccess` and `IEstimateWriter` are gone, along with their host adapters
and the `FakeWorkItemAccess` test double. They trusted the calling plugin to have checked.
Use `IPluginData<TPlugin>` instead: `data.AsUser(User).WorkItems`, which resolves the item's
owning project and checks for itself.

**Superseded:** `IResourceGraph` is `[Obsolete]` and still registered. It attaches links with
no permission check, so do not inject it; reach the graph through `data.AsUser(User).Graph`.
It stays because the authorized graph surface above is what runs on it.

## Existing extension-adjacent seams

- `Card.PluginState` / `Board.Settings` / `Board.PluginConfig` (jsonb) — per-entity plugin
  storage already in the schema. Writing plugin state needs no capability: that slice is already
  your own namespace.
- `LinkType` — user-defined relation vocabularies for card↔card dependency links (the
  planning-level "blocks / is blocked by" system). The resource graph complements it for
  cross-system references; the two may converge later.

## Pipeline editor (built on the graph)

`/projects/{id}/pipelines` — CI/CD pipeline definitions (`Pipeline` entity, refs `PL-{n}`,
Jenkinsfile body seeded from a starter declarative template). Each pipeline is a graph node
(`agileplanner://pipeline/{id}`) with its own references panel: link the Jenkins job that runs
it (via the jenkins provider), the Gitea repository it builds, and the requirements / work
items it delivers. CRUD API: `api/v1/pipelines` (member-gated). `POST api/v1/pipelines/{id}/run`
triggers the pipeline's first "job"-kind reference through the matching `IPipelineRunner`
plugin (see below).

The visual editor edits stages/steps as structured UI, and a per-project **stage library**
(`api/v1/stagetemplates`, refs `ST-{n}`) makes stages reusable across pipelines: bookmark any
stage to save it, insert library stages via "From library", and sync explicitly — pull the
library version into a pipeline or push local edits back (updating every pipeline that pulls
it). The link is a `// shared: ST-{n}` marker inside the generated Jenkinsfile's stage, so it
survives code-view edits and round-trips. Build-status webhooks and pushing the Jenkinsfile
into the repo are natural next steps on this foundation.

## Source control, CI & contact capabilities (optional plugin interfaces)

Beyond `IResourceProvider`, the SDK defines optional capabilities a plugin can register
in `ConfigureServices`; the host fans out to every registered implementation, filtered per
project through the plugin gate, so controllers and UIs stay provider-agnostic:

- **`IRepositoryProvider`** (implemented by the Gitea plugin) — `ListRepositoriesAsync` /
  `ListBranchesAsync` / `CreateBranchAsync`. Powers `api/v1/repos` (list, `repos/branches`
  GET/POST): the Jira-style **"Create branch" flow on tasks** (repository dropdown, base
  branch, name pre-filled `{REF}-{slug}`) and the pipeline editor's repository picker.
  A created branch is attached to the card as a reference (relation "has branch") — the Gitea
  resource provider parses `/src/branch/{name}` URLs as a first-class "branch" kind.
  Repository visibility is that of the plugin's configured token. All methods degrade to
  empty/null when the service is down — never throw.
- **`IPipelineRunner`** (implemented by the Jenkins plugin) — `CanRun(jobUrl)` +
  `TriggerAsync(jobUrl, PipelineRunContext)`. Powers `POST api/v1/pipelines/{id}/run`
  (edit-gated): the host finds the pipeline's first jenkins "job" reference and triggers it,
  passing the clicking user's name, raw SSO bearer token, and the pipeline's **definition**
  in the context. Before triggering, the runner **syncs the definition onto the job's inline
  script** (config.xml read → swap the CpsFlowDefinition `<script>` → write back), so the
  stages edited in AgilePlanner are what actually executes; jobs whose definition comes from
  SCM are left untouched (the result message says so), and a failed sync aborts the trigger
  rather than running stale stages. The Jenkins
  runner tries identities most-specific first: (1) the **user's Keycloak token** as
  `Authorization: Bearer` — the companion stack fronts Jenkins with an **oauth2-proxy SSO
  gateway** (AppHost `jenkins-proxy`, public :8090) that validates realm JWTs
  (`skip-jwt-bearer-tokens`) and forwards `X-Forwarded-Preferred-Username` to Jenkins'
  reverse-proxy security realm, so the build is recorded as that user; (2) the configured
  service account (Username + API token); (3) anonymous. Every attempt fetches a CSRF crumb
  with its own identity and carries the session cookie to the POST (crumbs are
  session-bound; the trigger HttpClient is deliberately cookie-less so sessions never bleed
  between users). 401/403/404 falls through to the next identity; parameterized jobs fall
  back to `buildWithParameters`. The result message says which identity started the build.
  The stack seeds a `demo-pipeline` job — paste `http://localhost:8090/job/demo-pipeline/`
  into a pipeline's references to verify the whole path.
- **`ICardFieldContributor`** — contribute **custom fields to work items**. Declare
  `CardFieldDefinition`s (key, label, type: text/number/date/select, options, placeholder,
  and for the advanced search `Searchable` and a select's `OptionOrder`);
  the host advertises them per project (`GET api/v1/cards/fields?projectId=`, plugin-gated)
  and the card editor renders them **generically** — no frontend plugin code needed. Values
  round-trip through `UpdateCardDto.PluginFields` and are stored in the card's `PluginState`
  jsonb, namespaced by contributor key, so the core Card schema is never touched. Only fields
  advertised by an enabled contributor are accepted on save; disabling a plugin hides its
  fields but keeps stored values.
- **`ICardLifecycleHook`** - react to work items being **created, updated, or deleted**. The
  host tells every hook enabled for the card's project, passing a `CardSnapshot` (id, ref
  number, title, type, state, assignee, completion). A hook may return a dictionary that the
  host merges into the card's `PluginState` under the hook's key (ignored for deletes). Hook
  failures are logged and swallowed: a plugin can never break card operations.

  `Created` for a card made through the API or by a plugin; `Updated` for every later write to
  it, whichever screen or call made it (the editor's save, a board drag, a reorder, a change of
  state, flags, dates, assignee, sprint, epic or parent, coming back from the archive, and being
  handed back to the backlog when its sprint completes); `Deleted` when it is archived or
  removed. A container that closes or reopens because of its children is itself updated, so
  the hook hears of that too. A file import raises nothing: it carries the plugin's own stored
  data with it.

## Frontend plugins

The React app mirrors the pattern with an auto-discovered plugin registry: every
`web/src/index.tsx` default-exporting a `FrontendPlugin` FACTORY is loaded at runtime
via Vite's glob import — adding frontend support for a provider is adding a folder, with no
core edits. A frontend plugin decorates its backend provider (reference chip color) and can
contribute UI slots: the requirements editor exposes **header actions** (the wikijs
plugin's "Edit on Wiki.js" button) and **body view tabs** (its live "Wiki page" view, which
also declares itself the preferred default view when a page is linked); the card editor
exposes **card actions** (`CardAction` — gitea's "Create branch"); the pipeline editor
exposes **pipeline actions** (`PipelineAction` — jenkins' "Run") and per-stage **step
pickers** (`PipelineStepPicker` — gitea's "Clone from Gitea", which inserts a
`git url: …, branch: …` step). Slot components decide their own visibility, typically by
checking the project-scoped `GET resources/providers?projectId=` list, so a plugin disabled
for a project hides its UI there. A frontend plugin can also contribute **project navigation
items** (`navItems` — label, icon, project-relative path, and an order slotted between the
core items' 10/20/…/120): the `pipelines` plugin owns the "Pipelines" menu entry this way
rather than the app shell hardcoding it. A plugin that needs a desk's screen sets `hideOnPhone`,
on itself or on one nav item and its route, and phones leave it out (see
`Specs/FrontendPlugins.md`, Phones). Discovery is at build
time — loading remote plugin bundles at runtime is a deliberate non-goal for now (security +
complexity) and would slot into the same registry if ever needed.

## Translating a plugin

A plugin's words ship in its own package and load into a namespace of their own, named after
its package id (`AgilePlanner.Plugins.Gitea`). The plan is `Specs/Internationalization.md` in
the AgilePlanner.Plugins repository; contract 3.2 has the mechanism.

- **The catalog** is `locales/<locale>.json` at the package's root, beside the assembly and not
  in `web/`, so a plugin without a frontend ships one the same way. en-US is the source.
- **In a component**, `useTranslation()` and `Trans` from `@agileplanner/plugin-sdk`: core's own,
  bound to the plugin's namespace. Plurals (`_one` and `_other` with a `count`), nesting, and the
  `lowercase` and `day` formatters work as in core's catalogs. `Trans` follows core's rules: text
  from data goes in as a tag's children, and no tag is named after an element HTML keeps empty.
- **Outside a component**, `host.t(key, values)` and `host.locale`. A label the host renders can
  be a function, which is what lets it follow a change of language:
  `label: () => host.t("nav.pipelines")`.
- **Dates and lists** go through `formatDate` and `formatList` from the SDK, never
  `toLocaleString()`, which writes in the browser's language rather than the app's.
- **Labels the host draws for a plugin** come from fixed keys in its catalog, and fall back to
  the English its backend declared:
  - settings fields: `settings.<field>.label`, `settings.<field>.help`, `settings.<field>.options.<value>`
  - card fields: `fields.title` (the section heading), `fields.<field>.label`,
    `fields.<field>.placeholder`, `fields.<field>.options.<value>`
- **Refusals** go through `PluginControllerBase.Invalid(ApiError)`, or `Problem(ApiError, status)`
  for one that is not a 400 (a 404, or a 503 while the plugin's database gets ready), with a code
  of the form `<package id>:<name>`. The web client reads `errors.<name>` from the plugin's
  catalog, and shows the error's English when the catalog does not have it.
- **A message inside a successful response** is a `MessageDto` (code, args, English) beside the
  English member it codes, and the frontend shows it with `apiMessageText` from the SDK.

## Roadmap (not yet built)

- **Webhook ingestion** — Gitea webhooks flip PR refs to "merged" in real time instead of
  on-demand refresh (and could auto-transition referencing cards).
- **Reference explorer** — project-wide graph view over `ResourceRefs`.
- **Requirement coverage views** — per-requirement implementation status rollups from its
  linked work items (the edges already exist).
- **More frontend slots** — rich reference cards rendering `MetadataJson`, board/card slots,
  and (if ever needed) runtime-remote plugin bundles.
- **Plugin distribution** — packaging/versioning conventions for third-party plugin folders
  (the loading mechanics already exist).

# Plugin architecture: self-contained feature plugins with owned data

> **Status:** Implemented - How a plugin is loaded, isolated and registered.

> **Historical note.** Mattermost was removed from the product in August 2026. It is still named below;
> those mentions are history, not current state. The five bundled plugins are Gitea,
> Jenkins, Wiki.js, Planning poker and Triage.

**Status:** IMPLEMENTED (Aug 2026) — see the per-step ✅ markers near the end. (The line here said
DRAFT long after the work landed; the step markers were the accurate record.)

> **Superseded in part.** `IResourceGraph`, the SDK contract this document introduces, is now
> `[Obsolete]` for plugins. It performs no permission check of its own — it was written to trust the
> calling plugin's controller — so plugins reach the graph through `IPluginDataScope.Graph`, gated by
> `graph:read`/`graph:write`. `IResourceGraph` remains the implementation that runs underneath.
> See `Specs/PluginDataAccess.md`. Everything here about owned schemas, self-migration, application
> parts and identity is unchanged.

## Goal

Make a whole *feature* — its HTTP API, business logic, and **database tables** — deliverable as a
drop-in plugin assembly, not baked into the core API. The **Pipeline** feature is the first mover and
the reference implementation: today `PipelinesController`, `PipelineService`, `PipelineRepository`,
`StageTemplateService/Repository`, the `Pipeline` / `PipelineStageTemplate` entities, their EF
migrations, and the `PipelineResourceProvider` all live in `AgilePlanner.ApiService` /
`AgilePlanner.DataAccess.PlannerContext`. The end state: they live in
`AgilePlanner.Plugins.Pipelines`, and the core API has **zero** compile-time knowledge of pipelines.

Each data-owning plugin gets its **own PostgreSQL schema** (`pipelines`, `jenkins`, …) with its own
tables and its own EF migration history, so plugins never collide and can be versioned/removed
independently of core.

> PLUGINS.md today: "the app's own entities — cards, requirements, pipelines, plain links — are
> built-in providers inside the API, **since they need database access**." This spec removes that
> caveat by giving plugins first-class database access.

## Trust model: what a plugin is allowed to do

Stated plainly because the two halves of a plugin are governed very differently, and the
difference is not obvious from either the code or the install screen.

**The backend half is confined.** A plugin declares the capabilities it wants in a manifest, a
system admin grants them, and `PluginAuthorizer` enforces them on every call. A plugin acting for
a user can never exceed that user's own rights, authority follows the record's owning project, and
a plugin whose capability request changes needs re-approval. That is a real boundary and it is
tested (`Specs/PluginDataAccess.md`).

**The frontend half is not confined at all.** A plugin's UI is an ES module loaded with a dynamic
`import()` into the application's own origin:

```ts
const module: unknown = await import(/* @vite-ignore */ `${config.apiUrl}${manifest.entry}`);
```

There is no sandbox, and by design: the SDK hands plugins the host's own component instances and
its single registry, so an iframe would break the thing that makes the SDK work. The consequence
is that a plugin frontend can read and write the DOM, call any API endpoint as the signed-in user,
and read anything in `localStorage` - which today includes the access and refresh tokens.

**So: installing a plugin is trusting its author with the instance.** Not "trusting it with the
capabilities it asked for" - that is only true of its server half. The capability dialog describes
the backend grant and nothing else, and reading it as a security boundary for the whole plugin is
a mistake this document exists to prevent.

This is defensible while plugins are first-party and a system admin installs them deliberately. It
stops being defensible if plugins are ever installed from an open catalog, and the honest options
then are: move the tokens out of `localStorage` so the most valuable thing is no longer reachable,
add a Content Security Policy restricting where bundles may load from, or accept the model and say
so at the point of install. See `Specs/CodeQualityReview.md` A2.

## Guiding constraint: "third-party plugin, no core access"

The design is held to one test. **Pretend the Pipelines plugin is written by a third-party developer
who cannot edit a single line of the main app** — not `Program.cs`, not the migration service, not the
AppHost, not the SDK (they only *reference* it). Everything the plugin needs must flow through the SDK
and its own assembly. **The pass/fail test: once the generic seams below exist, does adding a *new*
plugin require any core edit? It must not.**

This forces a distinction between two things people both call "centralized," only one of which is the
enemy:

1. **Generic, one-time host seams** — the plugin loader, registering plugin assemblies as MVC
   application parts, and the SDK contracts (`IResourceGraph`, `IProjectAccess`, `AddPluginDbContext`).
   A plugin *cannot* bootstrap these itself; the host has to provide the sockets. This is fine — it is
   the extension surface, authored **once**, and every future plugin reuses it with zero core edits.
2. **Per-plugin coupling in core** — core code that names pipelines, or a migration service that
   enumerates specific plugin `DbContext`s. **This is what breaks the model, and this spec removes it.**

A consequence, decided in this revision: **plugins own and run their own schema migrations** (see §D).
A central migrator that enumerates plugin contexts would be category-2 coupling — and worse, since the
core migrator `Exit(1)`s on failure, a broken third-party migration would block the *entire* API,
violating the system's founding rule that *one bad plugin never takes the host down*.

**Honesty caveat — trust, not security.** An in-process plugin loaded into the host is a *trust*
boundary, not a *security* one: a plugin holding the shared connection string can touch any schema, and
arbitrary plugin code runs with the host's privileges. Schema-per-plugin is **organizational** isolation
(clean ownership, independent migrations, drop-a-schema removal), **not a sandbox**. Genuinely untrusted
third-party code would need process/network isolation (out-of-process plugins) — a much larger design,
explicitly out of scope here.

## What already works (don't rebuild it)

The extensibility spine is mature — this spec extends it, it does not replace it:

- **Dynamic loading.** `PluginLoader` scans `plugins/<Name>/`, loads each into its own
  `PluginLoadContext` (`AssemblyLoadContext`), and calls `IAgilePlannerPlugin.ConfigureServices(services, configuration)`. A broken plugin is logged and skipped. `PluginCatalog` records `(name, assembly)`.
- **DI from plugins.** `ConfigureServices` receives the host `IServiceCollection` + `IConfiguration`,
  so a plugin can register services, options, `HttpClient`s — and, per this spec, a `DbContext` and
  controllers.
- **Framework types unify.** `PluginLoadContext.Load` returns `null` for `AgilePlanner.PluginSdk`,
  `Microsoft.*`, and `System.*`, deferring them to the host so contract/framework types are identical
  across the ALC boundary. Plugin csprojs already set `EnableDynamicLoading=true`, `FrameworkReference
  Microsoft.AspNetCore.App`, and reference the SDK with `Private="false"`.
- **Enable/disable per project.** `PluginGate` filters a disabled plugin's providers/capabilities per
  request; toggled from `/system` (`SystemSettings` table).
- **The reference graph.** `ResourceRef` + `ResourceLink` are the shared "common asset" model; the
  generic edge/upsert helpers already exist inside `ResourceService`
  (`UpsertRefAsync` / `AttachAsync` / `GetForSubjectAsync`).
- **Frontend plugin registry.** `src/plugins/<name>/index.tsx` auto-discovered via Vite glob;
  `pipelines` already contributes its nav item there.

## Current couplings to break (Pipeline → core)

```mermaid
graph TD
    subgraph core["AgilePlanner.ApiService (core)"]
      PC[PipelinesController]
      PS[PipelineService]
      PR[PipelineRepository]
      PRP[PipelineResourceProvider]
      RS[ResourceService]
      RC[ResourcesController]
      RR[IResourceRepository]
    end
    subgraph data["DataAccess.PlannerContext (core)"]
      DB[(ApplicationDbContext<br/>public schema)]
      PE[Pipeline / PipelineStageTemplate entities + migrations]
    end
    PC --> PS --> PR --> DB
    PRP --> PR
    RS -->|IPipelineRepository| PR
    RS --> PRP
    RC -->|pipelines/{id} routes| RS
    RR -->|GetLinkedJobRefsForPipelinesAsync<br/>GetRefsByUrlsAsync| DB
```

Concretely, core references pipelines in these places (all must move or generalize):

| Location | Coupling | Resolution |
| --- | --- | --- |
| `Program.cs` | Registers `IPipelineRepository/Service`, `IStageTemplate…`, `PipelineResourceProvider` | Delete; plugin registers its own |
| `ApplicationDbContext` | `DbSet<Pipeline>`, `DbSet<PipelineStageTemplate>` + `OnModelCreating` config | Move entities to the plugin's `DbContext`/schema |
| `PipelineResourceProvider` | Built-in `IResourceProvider` depending on `IPipelineRepository` | Move into plugin; it uses the plugin's repo |
| `ResourceService` | `IPipelineRepository _pipelines`; `GetProjectIdForPipelineAsync`, `GetForPipelineAsync`, `AttachToPipelineAsync` | Delete; replace with generic `IResourceGraph` (below) |
| `ResourcesController` | `pipelines/{id}` GET/POST routes | Delete; plugin owns its own graph routes via `IResourceGraph` |
| `IResourceRepository` | `GetLinkedJobRefsForPipelinesAsync`, `GetRefsByUrlsAsync` | Generalize to subject-URI/URL forms on `IResourceGraph` |
| `PipelinesController.Run` | `IEnumerable<IPipelineRunner>`, `PluginGate` | Keep — both are SDK/host types available to plugins |

## Target architecture

```mermaid
graph TD
    subgraph plugin["AgilePlanner.Plugins.Pipelines (drop-in)"]
      XPC[PipelinesController]
      XSC[StageTemplatesController]
      XPS[PipelineService]
      XPR[PipelineRepository]
      XPRP[PipelineResourceProvider]
      XDB[(PipelinesDbContext<br/>schema: pipelines<br/>own __EFMigrationsHistory)]
      XPC --> XPS --> XPR --> XDB
      XPRP --> XPR
    end
    subgraph host["Host services exposed via SDK (generic, one-time)"]
      IRG[IResourceGraph]
      IPA[IProjectAccess]
      APDB["AddPluginDbContext&lt;T&gt;()<br/>auto-schema + self-migrate"]
      GATE[PluginGate]
      RUN[IPipelineRunner*]
    end
    XPS --> IRG
    XPC --> IPA
    XPC --> GATE
    XPC --> RUN
    XDB --> APDB
```

A data-owning plugin brings four things the SDK must newly support: **(A)** its own `DbContext` in a
**dedicated PG schema** with independent migrations that **the plugin runs itself**, **(B)**
**controllers** discovered from the plugin assembly, **(C)** **host-context services** it can consume
(project access, the resource graph), and **(D)** **self-migration** (no central migrator). Each is
below.

---

### A. Plugin-owned data (PostgreSQL schema per plugin)

**Model.** Each data plugin defines a normal EF `DbContext` (e.g. `PipelinesDbContext`) that:

- Pins its tables to an **auto-derived schema** (below) — the author never types a schema name.
- Uses an **isolated migrations history table** in that same schema, so `dotnet ef` and runtime
  `Migrate()` track this plugin's migrations independently of core and of other plugins.
- Owns its migrations **inside the plugin project** (`AgilePlanner.Plugins.Pipelines/Migrations/…`),
  generated with its **own** `IDesignTimeDbContextFactory<PipelinesDbContext>` (mirrors the existing
  `DesignTimeDbContextFactory` for core). `dotnet ef migrations add … --project
  AgilePlanner.Plugins.Pipelines --startup-project AgilePlanner.Plugins.Pipelines`.

**Auto-derived schema names (no collisions, no author choice).** The schema is generated from the
plugin's **assembly identity**, not chosen by the author — so two plugins can never pick the same
name, and nobody has to coordinate. `PluginSchema.For(contextType)` produces a **stable** (derived
from the immutable assembly name, so it survives restarts and never orphans data), **unique** (a
readable sanitized prefix + a stable 8-hex FNV hash of the full assembly name, so even names that
sanitize alike stay distinct), **valid** PG identifier — e.g. `AgilePlanner.Plugins.Pipelines` →
`agileplanner_plugins_pipelines_1a2b3c4d`. Crucially it is derived from the **concrete DbContext
type** (never `GetType()`, which may be an EF proxy in a different assembly), so all three sites that
must agree — `OnModelCreating`'s `HasDefaultSchema`, the design-time factory's history table, and
`AddPluginDbContext` — compute the identical name (the name is baked into the generated migration, so
they *must* match). **Validated in the HelloPoc throwaway** (schema created + fully isolated from
`public`; runtime derivation matched the migration's baked name).

**Registration** (in the plugin's `ConfigureServices`): the plugin registers its context and its
services. The physical database is the same one the host uses; **schema**, not database, is the
isolation boundary. The SDK's `AddPluginDbContext<T>()` (see §D) is the one call that wires the
connection, the auto-derived schema + its history table, **and** self-migration — the plugin never
names a schema, reads the connection string, or touches a central migrator:

```csharp
public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
{
    services.AddPluginDbContext<PipelinesDbContext>();   // auto-schema + connection + self-migrate
    services.AddScoped<IPipelineRepository, PipelineRepository>();
    services.AddScoped<IPipelineService, PipelineService>();
    services.AddScoped<IResourceProvider, PipelineResourceProvider>();
    // … stage templates, controllers are discovered via application parts (§B)
}
```

**Why schema-per-plugin (not database-per-plugin):** one physical DB keeps a single Aspire resource,
one connection pool, and lets read-only cross-schema *queries* work if ever needed; but each plugin's
DDL, migration history, and table namespace are fully separated. Dropping a plugin = dropping its
schema.

**Cross-schema references.** `Pipeline.ProjectId` points at `public."Projects"`. To keep the plugin's
migrations independent of core's schema, **drop the database-level FK** and keep `ProjectId` as a
**soft reference** (a `long`, no navigation property). Projects are **soft-deleted** (`IsDeleted`), so
orphaned plugin rows are harmless (they become unreachable, never dangling against a hard delete). If
hard cleanup is ever wanted, add an SDK **project-deleted lifecycle event** the plugin subscribes to.
*(Decision D3.)*

**Packaging note (critical — settled by the PoC).** With `EnableDynamicLoading=true`, a plugin's NuGet
deps are copied next to it and resolved by `AssemblyDependencyResolver`. EF Core + Npgsql **must
resolve from the host** so `DbContext`/provider types unify with the host's EF. Two facts drove the
final approach:
- **`ExcludeAssets="runtime"` (the "don't copy" trick) breaks `dotnet ef`** — the migration tool needs
  Npgsql/EF present in the plugin's `bin` at design time to build the model. So the packages are
  referenced **normally** (copied), and…
- **the host's `PluginLoadContext.Load` defer-list is broadened to include `Npgsql*`** (EF Core is
  already `Microsoft.*`). At runtime the plugin's local EF/Npgsql copies are ignored and the host's win
  → types unify. The local copies are harmless dead weight.
- **The SDK reference must NOT be `Private="false"` for a *data* plugin.** A plugin with migrations
  needs `AgilePlanner.PluginSdk` in its `bin` at design time (the DbContext derives its schema via
  `PluginSchema`). Copying it is safe for the same reason: `PluginLoadContext.Load` already defers
  `AgilePlanner.PluginSdk` to the host, so the host's copy is always the one loaded. (Non-data plugins
  can keep `Private="false"`.)

Net: **the ALC defer-list — not `Private`/`ExcludeAssets` — is what guarantees unification.** Both host
changes (the `Npgsql*` defer + MVC application parts) are already in place, validated by HelloPoc.

---

### B. Controllers from plugin assemblies (MVC Application Parts)

ASP.NET Core discovers controllers from **application parts**. Plugin assemblies load *after*
`AddControllers()` today and aren't auto-discovered. The fix is small and localized to the host:

- After `PluginLoader.LoadPlugins(builder)` (which already runs before `Build()`), add each catalogued
  plugin assembly as an application part:
  ```csharp
  var mvc = builder.Services.AddControllers();
  foreach (var asm in PluginCatalog.Assemblies)
      mvc.PartManager.ApplicationParts.Add(new AssemblyPart(asm));
  ```
  (`PluginCatalog` already stores assemblies; expose them.)

**Feasibility / caveats:**

- Plugin controllers inherit `ControllerBase` and use `[ApiController]`/`[Authorize]`/routing
  attributes — all from `Microsoft.AspNetCore.*`, which the ALC already resolves from the host, so the
  MVC `ControllerFeatureProvider` recognises them and model binding/filters behave normally.
- Constructor DI resolves against the host container (the plugin registered its own services there).
- **Routing stays identical:** the plugin's `PipelinesController` keeps `[Route("api/v1/pipelines")]`
  and `StageTemplatesController` keeps `api/v1/stagetemplates`, so the **frontend is unchanged**.
- **Auth base class:** `PlannerControllerBase.CurrentUser` lives in core. Promote a minimal equivalent
  into the SDK (`PluginControllerBase` exposing `CurrentUser` from `User`), so plugin controllers get
  the same audit-name plumbing without depending on core.

---

### C. Host-context services exposed to plugins (SDK additions)

Plugin controllers/services need a few host capabilities that must not require a core reference. Add
these **host-implemented, SDK-declared** contracts (the host registers the implementations; the ALC
already unifies SDK types):

| New SDK contract | Purpose | Replaces today |
| --- | --- | --- |
| `IProjectAccess` | `CanAccessAsync(projectId, principal)` / `CanEditAsync(...)` membership gates | `IProjectMemberService` (core-only) |
| `IResourceGraph` | Generic graph ops for any subject URI (see below) | `ResourceService`'s pipeline methods + `IResourceRepository` pipeline queries |
| `AddPluginDbContext<T>(schema)` | One-call registration of a schema-scoped `DbContext` **plus** self-migration (advisory lock + readiness + fail-safe) — see §D | ad-hoc `configuration.GetConnectionString` + central migrator |
| `PluginControllerBase` | `CurrentUser` for audit fields; `Invalid(ApiError)` for a coded refusal | `PlannerControllerBase` |

**`IResourceGraph`** is the important one — it generalizes the pipeline-specific graph coupling so
*any* subject (pipeline, and future plugins) can join the graph with no per-subject core code. It
wraps the helpers that already exist inside `ResourceService`:

```csharp
public interface IResourceGraph
{
    // Ensure the subject's own node exists, then attach a resolved input to it (idempotent).
    Task<ResourceLinkDto?> AttachAsync(long projectId, ResourceDescriptor subject,
                                       AttachResourceDto input, string createdBy, CancellationToken ct);
    // Edges hanging off a subject node (both directions).
    Task<IReadOnlyList<ResourceLinkDto>> GetForSubjectAsync(long projectId, string subjectUri, CancellationToken ct);
    // Re-resolve a ref's live status/metadata (used by pipeline freshness).
    Task<ResourceRefDto?> RefreshAsync(long refId, CancellationToken ct);
    // Batched status lookups the pipeline browse needs, keyed generically.
    Task<IReadOnlyDictionary<string, ResourceRefDto>> GetRefsByUrlsAsync(long projectId, IReadOnlyCollection<string> urls, CancellationToken ct);
}
```

With this, the plugin:

- Registers its **own** `PipelineResourceProvider` (moved verbatim; it already only needs
  `IPipelineRepository`, now the plugin's).
- Replaces `ResourceService.AttachToPipelineAsync/GetForPipelineAsync` with
  `IResourceGraph.AttachAsync(projectId, PipelineResourceProvider.Describe(p), …)` /
  `GetForSubjectAsync(projectId, "agileplanner://pipeline/{id}")`.
- Replaces `IResourceRepository.GetRefsByUrlsAsync` / `GetLinkedJobRefsForPipelinesAsync` with
  `IResourceGraph.GetRefsByUrlsAsync` (the Phase-2 freshness path). `GetLinkedJobRefsForPipelinesAsync`
  was a graph traversal keyed by pipeline URIs — expose it generically as
  "`GetLinkedRefsForSubjects(subjectUris, kind)`" or drop it in favour of the `JobUrl` path already in
  place.
- Owns its **graph routes** in its own controller (`GET/POST api/v1/resources/pipelines/{id}`) using
  `IResourceGraph`, so those routes leave the core `ResourcesController`. *(Or keep the routes under
  the pipelines controller — decision D4.)*

Core keeps `ResourceRef`/`ResourceLink`, `ResourceRepository`, the generic `ResourceService` (cards,
requirements, test plans stay built-in for now), the provider registry, search fan-out, and
`/resources/providers|search|resolve|{refId}/refresh|links/{id}`. The pipeline `IResourceProvider`
still participates in search/resolve because it's registered as `IResourceProvider` — just from the
plugin.

---

### D. Migrations: each plugin owns and runs its own

Today `AgilePlanner.ApiMigrationService` migrates **only** `ApplicationDbContext` and does **not** load
plugins. **It stays that way** — core owns core's migration; each plugin owns its own. A central
migrator that enumerated plugin contexts would be category-2 coupling (see the guiding constraint), and
because that migrator `Exit(1)`s on any failure, one broken third-party migration would block the whole
API. Self-migration contains the blast radius to the offending plugin.

**Why this is safe to decentralize:** plugin tables soft-reference `ProjectId` with **no cross-schema
FK**, so there is no "core must migrate first" hard dependency to coordinate. (And core-before-plugin
still holds *for free*: the API `WaitFor`s the core migrator, and the plugin only self-migrates once the
API process boots — after core's schema already exists.)

**The mechanism — one SDK helper does everything:** a data plugin calls, in `ConfigureServices`:

```csharp
services.AddPluginDbContext<PipelinesDbContext>();   // schema auto-derived from the assembly
```

`AddPluginDbContext<TContext>()` (new SDK/host API) wires all of:

- the `DbContext` on the shared connection with the **auto-derived schema** (see §A) as its default
  schema and `MigrationsHistoryTable("__EFMigrationsHistory", <derived>)`;
- a **startup `IHostedService`** that, on `StartAsync`: takes a **Postgres advisory lock** keyed on a
  stable hash of the (per-plugin, unique) schema name — so with N API replicas exactly one migrates
  and the rest no-op, and distinct plugins never share a lock — runs `Migrate()`, releases the lock,
  and flips the plugin's **readiness** flag;
- **fail-safe behavior:** a migration failure is logged and marks the plugin **unavailable** — it does
  **not** throw or crash the host. The plugin's own endpoints return `503` until ready; core and every
  other plugin are unaffected (consistent with "a broken plugin is logged and skipped, never fatal").

The plugin author writes the one line; the locking, readiness, and fail-safe are the framework's job —
so plugins get the robustness the dedicated migrator gave core, with none of the coupling.

> **Note (from the PoC):** EF Core 10 *already* takes an exclusive migration lock while applying
> (`"Acquiring an exclusive lock for migration application"`), which by itself makes concurrent
> `Migrate()` across instances safe. So the explicit `pg_advisory_lock` above is partly
> belt-and-suspenders; the real helper could lean on EF's own lock and drop the hand-rolled one. The
> readiness flag + fail-safe are still the helper's job either way.

> **First-run log noise (from the PoC — benign).** On the *very first* migration into a fresh schema,
> EF probes its history table before it exists, so Postgres answers *"relation does not exist"* (42P01)
> and EF logs it once at **Error** (event `20102`) — then catches it, creates the schema + history
> table, and applies the migration. It is **not** a failure (verified: the schema, tables, and the
> applied-migration row all landed) and does **not** recur once the table exists. Options: leave it
> (recommended — a known EF cosmetic), or, if a red line on first deploy is unacceptable, run the
> migration on a **migration-scoped** context that downgrades `RelationalEventId.CommandError` to Debug
> (scoped so runtime query errors keep normal logging). Not worth engineering for the PoC.

**Readiness / the startup window.** Hosted-service `StartAsync` ordering doesn't strictly guarantee the
plugin migrates before Kestrel accepts the first request, so the helper gates the plugin's *own* routes
on its readiness flag (a `503` for the brief window, and permanently if migration failed). Core and
other plugins never wait on it. *(This is the plugin's concern to manage, which is the point.)*

**Trade-off acknowledged.** The core `ApiMigrationService` exists so app instances start
already-migrated and never race. Plugins opt out of that pattern in favor of self-containment; the
advisory lock makes the race safe, and readiness-gating makes the window observable. An operator who
wants a pre-migrate step for a plugin can run the plugin's `dotnet ef database update` in CI against its
schema — but no core process is required to.

**One-time data move for the existing `public` pipeline tables.** Pipelines already have live data in
`public."Pipelines"` / `public."PipelineStageTemplates"` (+ the `JobUrl` column, sequences, indexes).
This move is a **migration-time concern owned by the plugin's baseline migration** (it runs inside the
plugin's own `Migrate()` above), not the core migrator. Two options:

1. **Move in place (recommended).** The plugin's **baseline migration** runs `ALTER TABLE
   public."Pipelines" SET SCHEMA <derived>;` (and the stage-template table + sequences) when it sees the
   old tables, otherwise creates them fresh — an idempotent "adopt-or-create" baseline. `<derived>` is
   the plugin's auto-derived schema (§A), so the target is deterministic. Preserves all rows and ids.
   Because the plugin holds the shared connection (a trust boundary, per the caveat), it can perform
   this cross-schema move itself — **no core migration involved.**
2. **Create-and-copy.** The plugin's baseline creates fresh tables in its schema, copies rows from
   `public`, and drops the old `public` tables — all within the plugin migration. More moving parts;
   larger lock/downtime on big tables.

`SET SCHEMA` is transactional and instant in PG. Recommend option 1, inside the plugin's own baseline
migration (guarded so the adopt-branch only fires when the `public` tables still exist). *(Decision
D1.)* The now-defunct core EF migrations that created these tables can stay as history (the move
supersedes them) — no new core migration is required to complete the handoff.

---

## Cross-plugin dependencies — RESOLVED by consolidation

Originally, the Pipelines feature and the Jenkins runner were **separate plugins** wired through an
SDK `IPipelineRunner` contract. That was revisited: **a feature and its integration belong to ONE
plugin**, so the Pipelines feature merged into `AgilePlanner.Plugins.Jenkins` and `IPipelineRunner`
became plugin-internal (the SDK carries no pipeline concepts at all — see the phasing section).

**Design rule going forward:** the SDK holds only *generic* host capabilities (`IResourceProvider`,
`IResourceGraph`, `IProjectAccess`, `IPluginGate`, `AddPluginDbContext`, …), never feature-shaped
contracts. If two plugins ever genuinely need to share a capability (e.g. a second CI provider
serving the same pipelines feature), that sharing mechanism gets its **own design session** first —
it is deliberately out of scope now.

## Enable/disable semantics for a data plugin

`PluginGate` today filters *providers/capabilities* per request. A **data plugin also owns
controllers and a schema**, which changes the meaning of "disabled":

- **Recommended:** disabling a data plugin hides its **UI/nav** (frontend already gates on
  `providers?projectId=`) and its **capabilities** (its `IResourceProvider` stops resolving/searching),
  but its **controllers remain routable** and its **schema/data remain intact** (mirrors "existing
  references are kept; they just stop refreshing"). Fully unloading controllers at runtime isn't
  supported by MVC without a restart, so "disabled" = dormant, not unloaded.
- The plugin's own endpoints should still honor `PluginGate.IsEnabledForProject` where it makes sense
  (e.g. refuse `Run` when disabled), reusing the existing gate. *(Decision D5.)*

## The Pipelines plugin — concrete inventory to move

| From (core) | To (`AgilePlanner.Plugins.Pipelines`) |
| --- | --- |
| `Controllers/PipelinesController.cs`, `StageTemplatesController.cs` | Plugin controllers (same routes) |
| `Services/PipelineService.cs`, `StageTemplateService.cs` (+ interfaces) | Plugin services |
| `Repositories/PipelineRepository.cs`, `StageTemplateRepository.cs` (+ interfaces) | Plugin repos (over `PipelinesDbContext`) |
| `Resources/Providers/PipelineResourceProvider.cs` | Plugin provider (registered as `IResourceProvider`) |
| Entities `Pipeline`, `PipelineStageTemplate` (+ `OnModelCreating` config, migrations) | Plugin entities + `PipelinesDbContext` + plugin migrations (`pipelines` schema) |
| DTOs `PipelineDtos`, `StageTemplateDtos` | Plugin DTOs (or a shared `AgilePlanner.Contracts` if the frontend codegen needs them) |
| `Program.cs` registrations for the above | Deleted (plugin self-registers) |
| `ResourceService`/`ResourcesController`/`IResourceRepository` pipeline members | Deleted / generalized into `IResourceGraph` |

**Stays in core:** `ResourceRef`/`ResourceLink` + graph infra, `IProjectMemberService`/`ProjectService`
(exposed to plugins via `IProjectAccess`), AutoMapper for core, auth. **Frontend:** unchanged
(`pipelines` frontend plugin already registers the nav item; pages call the same routes). Fully moving
the React pages into `src/plugins/pipelines` is a **separate, optional** follow-up — out of scope here.

## SDK surface added by this spec (summary)

- `IProjectAccess`, `PluginControllerBase` — host access + audit user for plugin controllers.
- `IResourceGraph` — generic graph attach/list/refresh/lookup (subject-URI based).
- `AddPluginDbContext<T>()` — one-call `DbContext` with an **auto-derived per-plugin schema**
  (`PluginSchema.For`) **and** self-migration (advisory lock + readiness + fail-safe); the plugin never
  names a schema or touches the core migrator.
- *(Optional, future)* project-deleted lifecycle event for hard cross-schema cleanup.

Host-side (generic, one-time — no per-plugin edits, no SDK change): expose `PluginCatalog.Assemblies`;
add plugin assemblies as MVC application parts (guarded per plugin); register `IProjectAccess` /
`IResourceGraph` / `AddPluginDbContext` implementations. **The `ApiMigrationService` is left untouched**
— it never learns about plugins.

## Phasing (each shippable)

1. **SDK + host seams — ✅ IMPLEMENTED (Aug 2026).** `IProjectAccess`, `IPluginGate`,
   `PluginControllerBase`, `IResourceGraph` (implemented by `ResourceService`), application-part
   registration, and `AddPluginDbContext<T>()` (auto-derived schema + self-migration: advisory lock +
   readiness + fail-safe). The `HelloPoc` throwaway proved controllers-across-ALC, the `Npgsql*` ALC
   defer, auto-derived schemas, and self-migration on a scratch DB before the real plugin was moved.
   Still to exercise on the live stack: the advisory lock with two concurrent instances, and a
   deliberately-failing migration leaving the host up.
2. **Stand up `AgilePlanner.Plugins.Pipelines` + delete the core pipeline code — ✅ IMPLEMENTED
   (Aug 2026, done as one cutover rather than side-by-side).** As built:
   - **SDK seams:** `IProjectAccess` + `IPluginGate` (host adapters over `IProjectMemberService` /
     `PluginGate` in `Resources/PluginHostAdapters.cs`), `PluginControllerBase`, and `IResourceGraph`
     — implemented by `ResourceService` itself (one instance registered under both `IResourceService`
     and `IResourceGraph`), so the graph internals stayed in one place.
   - **DTO decision:** the pipeline-specific DTOs (`PipelineDto`, `StageTemplateDto`,
     `PipelineRunResultDto`, create/update shapes) **moved into the plugin** (same JSON shapes — the
     frontend contract is unchanged). `AgilePlanner.Dtos` keeps only the shared graph DTOs
     (`ResourceLinkDto` etc.) the SDK's `IResourceGraph` speaks; the SDK references that project and
     the ALC defer-list includes `AgilePlanner.Dtos`, so those types unify across the boundary.
   - **The plugin** owns repos, services (`PipelineService` incl. the status-freshness pass, now via
     `IResourceGraph.GetRefsByUrlsAsync`/`RefreshAsync`; `StageTemplateService`), the
     `PipelineResourceProvider`, and three controllers at the **exact routes core served**
     (`api/v1/pipelines`, `api/v1/stagetemplates`, `api/v1/resources/pipelines/{id}` — D4: plugin
     owns its graph routes). Controllers gate on readiness (503 until the schema migrated), use
     `IProjectAccess` for membership, and `Run` honors `IPluginGate`. **Frontend unchanged.**
   - **Core removals (complete):** 11 pipeline files (controllers/services/repos/provider) deleted;
     `ResourceService`/`IResourceService`/`ResourcesController`/`IResourceRepository` pipeline
     members removed; DI registrations dropped; pipeline DTOs moved out of `AgilePlanner.Dtos`; the
     `Pipeline` / `PipelineStageTemplate` **entities and `DbSet`s removed from core's model** via the
     hand-written **no-op migration `RemovePipelinesFromCoreModel`** (EF's scaffolded DropTables were
     replaced — the plugin's adopt migration owns the tables in every scenario: already-adopted,
     not-yet-adopted with data, and fresh where history creates them for adoption). Historical core
     migrations remain, as immutable history that fresh installs replay.
   - **ONE plugin, not two (consolidation, Aug 2026):** the interim standalone
     `AgilePlanner.Plugins.Pipelines` project was **merged into `AgilePlanner.Plugins.Jenkins`** — a
     feature and its integration belong to a single plugin. The Jenkins plugin now owns the Jenkins
     resource provider + runner **and** the whole Pipelines feature (`Pipelines/**` folder: data,
     repos, services, DTOs, provider, controllers) under one `IAgilePlannerPlugin` entry point
     ("Jenkins" — one enable/disable switch for all of it). Consequences:
     - **`IPipelineRunner` left the SDK.** With runner and consumer in the same assembly there is no
       cross-plugin contract to host; `IPipelineRunner`/`PipelineRunContext`/`PipelineRunResult` are
       now plugin-internal (interface kept for testability). The SDK now has **zero** pipeline
       concepts. *Cross-plugin capability sharing (a future second CI plugin) is deliberately
       deferred to a proper design session.*
     - **Schema follows the assembly**, so the derived schema changed to
       `agileplanner_plugins_jenkins_12512409`. The regenerated baseline is a **three-way
       adopt-or-create**: (1) adopt from the interim plugin's schema
       (`agileplanner_plugins_pipelines_b73395a8`, then drop it), else (2) adopt from core's
       `public` tables (dropping their FKs), else (3) create fresh. All three paths + idempotent
       re-run verified on scratch Postgres (rows/JobUrl preserved, identity sequences continue,
       unique indexes enforced, old schema/orphan history removed).
     After the sweep, the only place that knows pipelines exist is the **Jenkins plugin** (plus its
     tests and the immutable migration history); the SDK and core are pipeline-free.
   - **Same treatment applied to Wiki.js (Aug 2026):** `IWikiPageProvisioner` — the last
     feature-shaped SDK contract — was **deleted**; its vocabulary (`WikiPageLink`) and the whole
     "Edit on Wiki.js" flow moved into the Wiki.js plugin, which now serves the endpoint itself
     (`POST api/v1/wikijs/requirement-page`, replacing core's
     `resources/requirements/{id}/wiki-page`). Core lost `PublishRequirementToWikiAsync`,
     the route, and `WikiPageLinkDto`. The plugin never touches core requirement data: the **client**
     (the requirement editor, which holds the document) supplies ref/title/markdown, the server
     validates the ref shape and resolves it through the graph before creating anything, and the link
     is attached via a new **generic** `IResourceGraph` pair — `ResolveAsync(projectId, input)` and
     `AttachAsync(projectId, subjectInput, …)` (subject resolved through the provider registry) — so
     any plugin can link subjects owned elsewhere without describing them. Core and the SDK are now
     **wiki-free** (comments included); Wiki.js has no owned data, so no schema/migration was needed.
   - **Same treatment applied to Gitea and Mattermost (Aug 2026):** the SDK's last two capability
     contracts, `IRepositoryProvider` and `IMemberContactProvider`, moved into their plugins as
     internal interfaces, and the core endpoints that consumed them moved too:
     - **Gitea** now serves `api/v1/repos` (+ `/branches` GET/POST) itself — same routes core owned.
       The "create branch" card link is attached by **card ref** ("AGP-42", client-supplied, resolved
       through `IResourceGraph`'s subject-input attach) instead of the old CardId + core
       `AttachToCardAsync`; the repo DTOs moved into the plugin. A disabled plugin answers an empty
       repo list / provider-not-found, matching the old gate-filtered fan-out.
     - **Mattermost** served the Team page's contact chips at `POST api/v1/mattermost/contacts`
       (both the plugin and that endpoint are gone as of August 2026)
       (replacing core's `projects/{id}/members/contacts`): the client supplies the member emails it
       already holds from the members list (member-gated, bounded, still resolved live and never
       persisted); `MemberContactDto` moved into the plugin. Disabled → empty list, chips just hide.
     With this, **the SDK contains only generic host capabilities** (`IAgilePlannerPlugin`,
     `IResourceProvider`, `IResourceGraph`, `IProjectAccess`, `IPluginGate`, `AddPluginDbContext`/
     `PluginSchema`, `PluginControllerBase`, and the still-generic `ICardFieldContributor` /
     `ICardLifecycleHook` card-extension seams) — zero feature- or vendor-shaped contracts — and
     core/SDK code is free of every plugin's name (docs use neutral "mytool" examples).
   - **Adopt-or-create baseline** (`InitialPipelines`, raw SQL): if `public."Pipelines"` exists, it
     dynamically drops the two tables' FK constraints and `SET SCHEMA`-moves them (rows, identity
     sequences, indexes travel); otherwise creates fresh with `IF NOT EXISTS`. **Verified on scratch
     Postgres, both branches:** adopt against a DB built by all 35 real core migrations + seeded rows
     (rows/JobUrl preserved, `public` tables gone, FKs dropped, identity continued at Id=3, unique
     index still enforced) and fresh/empty (tables created; re-run no-ops).
   - **Behavior change (accepted):** the browse-list fallback to a *manually linked* CI job
     (`GetLinkedJobRefsForPipelinesAsync`) was dropped — status now comes only from the pipeline's
     own provisioned job (`JobUrl`). A pipeline never run through provisioning shows "Not run yet"
     until its first Run; correct under the per-pipeline-jobs model (the shared job's status was the
     original bug).
3. **Docs + template — ⏳ pending.** Update PLUGINS.md; capture the "data plugin" recipe so the next
   feature (e.g. Test Plans, Requirements) can follow the same path. (The `HelloPoc` throwaway has
   been **deleted** after the Pipelines plugin validated end-to-end on the live stack; its two
   leftover test schemas in the dev database — `hello_poc` and `agileplanner_plugins_hellopoc_…` —
   can be dropped whenever: `DROP SCHEMA … CASCADE`.)

## Risks & open questions

- **R1 — Controllers across an ALC.** Application parts from a custom `AssemblyLoadContext` is the
  least-exercised path here. Validate early (Phase 1): route discovery, model binding, `[Authorize]`,
  filters, and OpenAPI generation for a plugin controller. Fallback if problematic: load plugins into
  the **default** ALC (lose per-plugin dependency isolation) — acceptable for first-party plugins.
- **R2 — EF/Npgsql/SDK type unification. ✅ RESOLVED (PoC).** Reference EF/Npgsql/SDK normally (copied);
  the host `PluginLoadContext` defer-list (`Microsoft.*`, `System.*`, `Npgsql*`, `AgilePlanner.PluginSdk`)
  makes the host's copies win at runtime so types unify, while the local copies satisfy `dotnet ef` at
  design time. Data plugins therefore do **not** use `Private="false"` on the SDK. See the packaging note.
- **R3 — The one-time data move.** The `public → pipelines` `SET SCHEMA` handoff is a one-way,
  data-bearing step; author and test it on a scratch DB (the project's established scratch-Postgres
  verification) before rollout. Have a documented rollback (`SET SCHEMA public`).
- **R6 — Self-migration correctness.** The advisory lock (only one replica migrates; others no-op after)
  and the readiness gate (own routes `503` until migrated; permanent `503` on failure without crashing
  the host) are the load-bearing parts of §D. Test with two concurrent instances against one DB in
  Phase 1, plus a deliberately-failing migration to confirm the host and other plugins stay up.
- **R4 — DTO sharing with the frontend.** If OpenAPI/type-gen drives the SPA, moving DTOs into a plugin
  must keep them in the generated schema. Confirm the codegen picks up plugin controllers (it will if
  they're application parts and OpenAPI includes them).
- **R5 — Design-time migrations for plugins.** Each plugin needs its own `IDesignTimeDbContextFactory`
  and a documented `dotnet ef … --project <plugin>` workflow (the repo already hand-authors/reviews
  migrations, so this fits).

### Decisions

- **D2 — Who migrates plugin schemas: DECIDED → the plugin does.** Self-migration via the
  `AddPluginDbContext` helper (advisory lock + readiness + fail-safe); the core `ApiMigrationService` is
  never touched. Rationale: no hard cross-schema dependency to order around, and a central migrator's
  `Exit(1)`-on-failure would let a broken third-party migration block the whole API — violating "one bad
  plugin never takes the host down." (See the guiding constraint and §D.)

### Still to confirm

- **D1 — Existing data:** `ALTER … SET SCHEMA` move-in-place inside the plugin's baseline migration
  (recommended) vs create-and-copy.
- **D3 — Cross-schema project link:** soft reference + rely on soft-delete (recommended) vs a
  project-deleted lifecycle event for hard cleanup vs a real cross-schema FK.
- **D4 — Pipeline graph routes:** plugin owns `resources/pipelines/{id}` in its own controller
  (recommended) vs keep them generic in core `ResourcesController` dispatching by subject URI.
- **D5 — "Disabled" for a data plugin:** dormant (controllers routable, data intact; recommended) vs
  route-gated 404 when disabled.
- **D6 — Scope now:** Pipelines-only reference implementation (recommended) vs also move Test
  Plans/Requirements in the same pass.
```

# Plugin data access: capabilities, caller context, and enforcement

> **Status:** Implemented - Capabilities, grants and the authorizer.

**Status:** DRAFT — for review. No code changes yet.

## Goal

Give plugins a **general** way to read and write core data, replacing today's single hard-coded
mutation (`IEstimateWriter.SetStoryPointsAsync`), **without** letting a plugin become a hole in the
project permission model.

Those two halves pull against each other, and the second is the hard one: **AgilePlanner enforces
authorization exclusively in controllers.** Every service and repository is unguarded. So the moment
a plugin can call a service-level seam, it is *outside* the only place permissions are checked. This
spec is mostly about closing that gap in a way that stays usable.

## What exists today

| Seam | Direction | Enforcement |
| --- | --- | --- |
| `IWorkItemAccess.GetAsync(projectId, cardId)` | read one card | project-scoping only ("is this card in that project?") |
| `IEstimateWriter.SetStoryPointsAsync(...)` | write ONE field | project-scoping only |
| `IUserDirectory` | display identity | none needed (no secrets) |
| `IResourceGraph` | reference graph | project-scoping only |
| `IProjectAccess` | ask about permissions | n/a — this *is* the check |
| `ICardFieldContributor` / `ICardLifecycleHook` | plugin's own slice of a card | writes confined to `Card.PluginState`, namespaced by plugin key |

**The honest gap:** none of the data seams take a caller. `IEstimateWriter` trusts the `projectId`
the plugin passes and writes. Today that is *safe in practice* only because the one caller (the
poker plugin's controller) gates on `IProjectAccess` first — an **honor system**. A plugin could
call the same seam from a background service, for any project, with no user involved, and the host
would comply.

Scaling that honor system to "read and write anything" is not acceptable. Note also that
`AuditEntry` exists as a table and a `DbSet` but **is never written by anything** — there is
currently no audit trail to fall back on.

## The enforcement problem, precisely

```mermaid
graph LR
    U[User] --> C["Core controller<br/>CanAccess / CanEdit / IsAdmin"] --> S[Core service] --> R[(DB)]
    P["Plugin code"] -.->|"today: seams enter HERE<br/>past every check"| S
```

Core's model, as actually implemented:

- **Authorization is project-scoped and role-based**, not row-level: `CanAccessAsync` (member, or
  public project, or program-subtree membership), `CanEditAsync` (direct member whose role isn't
  Observer), `IsAdminAsync`, plus the special `CanPlanViaProgramAsync` for program-level planning.
- **Every check happens in a controller.** `CardService.UpdateAsync` will happily update any card;
  it has never needed to care, because nothing could reach it unauthenticated.

So a plugin data API must **re-apply those same checks itself**. There is no lower layer to inherit
them from.

### Trust vs. security — stated plainly

Everything below is enforced for plugins that use the SDK, and it makes least privilege the default,
makes intent declarable, and makes actions attributable. It is **not** a sandbox. An in-process
plugin runs with the host's privileges and could reflect its way to the `DbContext` regardless of
this design — the same caveat `Specs/PluginArchitecture.md` already records. Real isolation for
untrusted code means out-of-process plugins, which stays out of scope.

**What this design actually buys:** a plugin cannot *accidentally* exceed a user's rights, cannot
quietly acquire new powers (grants are declared and approved), and cannot act invisibly (everything
is attributed and audited). That is the right bar for first-party and reviewed third-party plugins.

## Design

### A. The host establishes plugin identity — it is never self-declared

If a plugin passed its own name (`"Jenkins"`) with each call, any plugin could borrow another's
grants. Identity must come from the host.

`PluginLoader` already knows exactly which plugin it is instantiating when it calls
`ConfigureServices`. So the SDK hands that identity to the plugin instead of asking for it:

```csharp
public interface IAgilePlannerPlugin
{
    string Name { get; }
    void ConfigureServices(IServiceCollection services, IConfiguration configuration);
}

// NEW: an optional richer entry point. The loader supplies the context; the plugin cannot forge it.
public interface IAgilePlannerPlugin2 : IAgilePlannerPlugin
{
    void ConfigureServices(PluginSetupContext context);
}

public sealed class PluginSetupContext
{
    public IServiceCollection Services { get; }
    public IConfiguration Configuration { get; }
    /// <summary>The loader's own handle for this plugin — the key its grants are stored under.
    /// Opaque and unforgeable: pass it back to obtain data accessors.</summary>
    public PluginIdentity Identity { get; }
}
```

Data accessors are then **minted against that identity** (`services.AddPluginData(context.Identity)`),
so every call the host receives already knows, structurally, which plugin is asking. This also
retires the `GetType().Assembly` reflection `PluginGate` uses today — workable for "is this service
from a disabled plugin?", but too weak to hang authorization on.

*(Backwards compatible: existing plugins implementing only `IAgilePlannerPlugin` keep working and
simply get no data accessors.)*

### B. Every call carries a caller context

The centerpiece. There is no ambient/implicit caller — the plugin must say who it is acting as, and
the host validates that claim.

```csharp
public interface IPluginData
{
    /// <summary>Act as the user behind the current request. The host re-runs the SAME checks core
    /// controllers use; the plugin can never exceed what this user could do in the UI.</summary>
    IPluginDataScope AsUser(ClaimsPrincipal principal);

    /// <summary>Act as the plugin itself — for background work with no user (schedulers, webhook
    /// receivers). Bounded strictly by the plugin's granted capabilities, and audited as such.</summary>
    IPluginDataScope AsPlugin();
}
```

**The enforcement rule:**

> **effective rights = plugin's granted capabilities ∩ plugin enabled for that project ∩**
> **( `AsUser` → the acting user's own rights | `AsPlugin` → project has opted in to system-actor )**

Every operation resolves the target's project id first, then evaluates that intersection. Three
consequences worth stating:

- `AsUser` is **capped by the user**: a plugin granted `workitems:write` still cannot write in a
  project where the user is an Observer. The plugin can only ever be a *narrower* path than the UI.
- `AsPlugin` is **capped by the grant and requires per-project opt-in** (decided — see below). It is
  the riskier mode because no human bounds it, and it is always audited as a system action.
- **Reads are gated too.** A read is `CanAccessAsync`; without this a plugin could exfiltrate a
  private project's contents on behalf of a user who cannot see it.

**Why `AsPlugin` needs its own switch, and `AsUser` doesn't.** The two modes fail differently. An
`AsUser` call is *self-limiting*: the worst a compromised or buggy plugin can do is exactly what the
human in front of it could already do, in a project they already belong to — so "the plugin is
enabled here" is a sufficient decision. `AsPlugin` removes that ceiling entirely: the plugin acts on
its own authority, at any hour, with nobody's rights to bound it. That is a different question from
"do I want this plugin's features", and it deserves a different answer — **default deny, opted into
per project by that project's admin.**

System-level enablement stays the outer gate: a system admin who doesn't want a plugin available at
all still turns it off globally, and no project can opt in to something that was never granted
system-wide. The per-project switch only ever *narrows*.

#### What `AsPlugin` may reach: ownership, not visibility

Opting a project in raises an immediate question: **what is "the project's data"?** A project can
*see* plenty it does not *own*, and for `AsUser` that never mattered — core already computes the
distinction per user. `AsPlugin` has no user, so the boundary has to be drawn explicitly.

The cases that exist today:

| Relationship | Project P can see… | Owned by |
| --- | --- | --- |
| **Program subtree** | cards in child projects (a program's members read the whole subtree) | the child project |
| **Program planning** | …and may even *edit* child epics — `CanPlanViaProgramAsync` grants scheduling + Program Epic assignment on epic-like cards | the child project |
| **Public projects** | every project with `IsPublic` is readable by any authenticated user | that project |
| **Reference graph** | linked cards in other projects, PRs, wiki pages, jobs | elsewhere / external |
| **Cross-project card links** | blocks / is-blocked-by across projects | the other project |
| **Program epics** | the Program Epic a child card is assigned to | the parent program |
| **Inherited card types** | type definitions inherited from a parent project | the parent |

**The governing principle: consent does not travel across the link.** A project admin flipping the
system-actor toggle is consenting about *their* project's records. They have no standing to consent
on behalf of a linked project, a parent program, a child project, or a public project belonging to
someone else. So:

- **Writes follow OWNERSHIP, never visibility.** Every writable record resolves to exactly one
  owning project (`Card.ProjectId`, `Sprint.ProjectId`, …). An `AsPlugin` write is permitted only if
  **that owning project** has opted in — plus capability, plus plugin-enabled-there. That another
  opted-in project can see the record is irrelevant.
- **Program planning is NOT inherited.** Core lets a program's editors schedule child epics; a
  plugin opted in *at the program* does **not** get that reach, because the child project's admin
  never agreed. If that automation is wanted, the child project opts in too. (This is the case most
  likely to surprise someone, so it deserves to be explicit in the toggle's help text.)
- **Reads default to the opted-in project's own records.** "Everything P can see" would include every
  public project in the instance — an unattended, unaudited-by-a-human sweep of the whole tenant.
  Not a reach an admin thinks they're granting when they enable background automation.
- **Cross-project things reachable through the graph are readable as REFERENCES only** — the cached
  `ref code / title / status` the graph already stores — never as full records, and never writable.
  That is usually exactly what automation needs ("is the thing blocking me still open?"), and it
  keeps the blast radius at one project.
- **Records with no owning project** (users, system settings, link-type vocabularies) are out of
  reach for `AsPlugin` entirely. `IUserDirectory` stays display-only, as today.

**`AsUser` needs none of this**, and that is the payoff of the two-mode split: core already answers
"visible or editable?" per user through `CanAccessAsync` / `CanEditAsync` / `CanPlanViaProgramAsync`,
so `AsUser` inherits the correct answer in every row of that table — *including* program planning,
which is right, because a real human genuinely holds that right.

**Implementation note.** This makes an `OwningProjectOf(record)` resolution mandatory and **total**
for every entity the API supports: a record whose owner cannot be resolved is denied, never
default-allowed. The write path already resolves a project id for its permission check; this just
makes that resolution the explicit authority boundary rather than an incidental lookup.

**Impersonating a *stored* user** (e.g. "run this nightly as Alice") is deliberately **not**
supported in v1. It is the classic privilege-escalation shape, and no current use case needs it.

### C. Declared capabilities, granted by an admin

A plugin declares what it needs, an administrator can see it, and the destructive parts wait for a
yes. Installing the plugin grants the rest — see **D3** for why withholding it from something already
running in-process protected nothing.

```csharp
public sealed class PluginCapabilityManifest
{
    public IReadOnlyList<string> Required { get; init; } = [];   // refuse to load without these
    public IReadOnlyList<string> Optional { get; init; } = [];   // degrade gracefully

    /// <summary>Whether the plugin needs to act with no user present (background work). Declaring
    /// this does NOT grant it: system-actor mode is off by default and must be opted into per
    /// project by a project admin. A plugin that declares it should still work — with its
    /// background behaviour dormant — in projects that haven't opted in.</summary>
    public bool RequiresSystemActor { get; init; }
}
```

Capabilities are **coarse and operation-shaped**, not per-field — per-field grants become
unmanageable and users can't reason about them:

| Capability | Covers |
| --- | --- |
| `workitems:read` | read cards, their fields, search/query within permitted projects |
| `workitems:write` | create + update cards (title, description, estimate, dates, flags, tags) |
| `workitems:transition` | change workflow state — separate because it drives process, reports, completion |
| `workitems:assign` | change assignee — separate because it reassigns *people's* work |
| `workitems:delete` | delete cards — separate, destructive, and rarely needed |
| `comments:write` | post comments (attributed to the acting user or the plugin) |
| `sprints:read` / `sprints:write` | sprint membership and scheduling |
| `graph:write` | attach/detach references (today's `IResourceGraph` attach) |
| `projects:admin` | project configuration — expected to be rare and heavily scrutinised |

`PluginState` writes need **no** capability: that jsonb slice is already the plugin's own namespace,
and `ICardFieldContributor` already governs it.

**Where grants live and surface.** Alongside the existing switches rather than a new subsystem, in
two tiers that can only ever narrow:

| Tier | Who | Stored | Decides |
| --- | --- | --- | --- |
| System | System admin | `SystemSettings`: `plugin:{Name}:enabled` (exists) + `plugin:{Name}:grants` (new) | Is this plugin available at all, and which capabilities may it *ever* use — the ceiling |
| Project | Project admin | per-project plugin settings (today's `Project.DisabledPlugins`, generalised) | Is it on for this project · optional capability narrowing · **system-actor opt-in (default off)** |

The System settings page already lists loaded plugins, so system grants render there as a
review-and-approve step with the manifest's rationale shown. The project's plugin settings gain the
system-actor toggle, worded for the decision being made rather than the mechanism — something like
*"Allow this plugin to act on its own, without a user (needed for background automation)"*, with the
capabilities it would use listed underneath.

A project admin can never grant what the system withheld, and the system-actor toggle is inert for
plugins whose manifest doesn't declare `RequiresSystemActor` (it simply isn't shown).

**Asking for more requires a look.** A plugin upgrade that starts wanting `workitems:delete` must not
silently inherit yesterday's consent: the new capability is denied until approved and the plugin
degrades without it. What it already had keeps working — revoking the rest as collateral would make a
plugin that asked for more able to do less (D3).

### D. The data API: a scope, then typed operations

**Implemented.** One chokepoint for enforcement, typed surfaces for ergonomics:

```csharp
public interface IPluginDataScope
{
    IWorkItemData WorkItems { get; }
    ICommentData Comments { get; }
    ISprintData Sprints { get; }
    // …grows by area, each gated by its capability
}

public interface IWorkItemData
{
    Task<CardDto?> GetAsync(long cardId, CancellationToken ct);
    Task<WorkItemPage> QueryAsync(WorkItemQuery query, CancellationToken ct);
    Task<CardDto> CreateAsync(CreateWorkItem command, CancellationToken ct);
    Task<CardDto?> UpdateAsync(long cardId, UpdateWorkItem command, CancellationToken ct);
    Task<IReadOnlyList<CardDto>> UpdateManyAsync(IReadOnlyList<long> ids, UpdateWorkItem command, CancellationToken ct);
    Task<bool> SetStoryPointsAsync(long cardId, int points, CancellationToken ct);
    Task<bool> TransitionAsync(long cardId, string state, CancellationToken ct);
    Task<bool> AssignAsync(long cardId, Guid? userId, CancellationToken ct);
    Task<bool> DeleteAsync(long cardId, CancellationToken ct);
}
```

- **Commands are explicit objects with only-set-what-you-mean semantics**, so a plugin updating one
  field can't blank the rest by round-tripping a stale DTO — the failure mode a "give them the DTO
  and call Update" API invites. `Patch<T>` carries the "leave it alone" / "set it to null"
  distinction a plain nullable can't: `{ StoryPoints = 5 }` touches nothing else,
  `{ DueDate = (DateTime?)null }` clears the date, and an omitted `DueDate` keeps it.
  `UpdateWorkItem` has **no State or AssignedUserId field at all** — routing them through
  `TransitionAsync`/`AssignAsync` is what makes "may edit a title" structurally unable to include
  them.
- **Every method resolves the project, evaluates the intersection, and throws
  `PluginAccessDeniedException` on refusal** — a *thrown* denial, not a `false`, so ignoring the
  result can't silently continue. (Not-found stays `null`/`false`.)
- `QueryAsync` is **automatically scoped** and a plugin cannot widen it. Naming projects narrows and
  is checked strictly — an explicit ask gets an explicit refusal. Naming none searches everything the
  caller can already see, silently excluding what it can't, because a search is scoped rather than
  refused. **`AsPlugin` must name its projects**: system-actor mode is granted per project, so an
  unscoped search would be the host guessing. Returns a `WorkItemPage` (page + pre-paging total) so a
  capped result can't be mistaken for the whole answer.

**Not built.** Reaching a cross-project record was to return a **graph reference** rather than a full
record (`ResourceRefDto` for what you can merely see). Today such records are simply excluded from
results. Worth doing when a plugin actually needs to act on what it can see but not own.

### E. Writes go through core services, never repositories

**Implemented.** Plugin writes call `ICardService`, `ICommentService`, `ISprintService` — the same
path controllers use — never a repository or the `DbContext`. This is what keeps invariants intact:
workflow-state validity, card-type capability rules, sprint scope events, program planning rules,
ref-number sequencing, and the existing `ICardLifecycleHook` fan-out.

Because `ICardService.UpdateAsync` takes a whole DTO and replaces what it's given, `WorkItemData.Merge`
folds the patch onto the card's current values. That method is the only thing standing between "set
the estimate" and "blank the description", which is why the fields it carries across are listed
explicitly rather than mapped.

**Re-entrancy is guarded.** A plugin write fires lifecycle hooks; a hook that writes fires more.
`PluginCallBudget` carries a depth counter (limit 2) and a per-request write count, **shared across
every scope the plugin obtains** — otherwise a runaway loop escapes the ceiling by asking for another
scope. Both turn a loop into a clean, logged error.

Hooks can see a plugin caused the change through **`IChangeOrigin`**, which reads the same actor the
audit trail records — so what a hook sees and what the trail says can't drift apart:

```csharp
if (origin.PluginName == Key) return null; // don't react to our own writes
```

### F. Attribution and audit — universal, not plugin-only

**Implemented.** Audit covers **every** mutation, by anyone — users, plugins, and the system — not
just plugin-originated ones. A trail that only records plugin writes can't answer "who changed this?",
which is the question people actually ask; and a plugin row is only meaningful next to the user rows
around it.

It hangs off the one chokepoint every write already passes through — `ApplicationDbContext.SaveChanges`
— rather than each service, so the trail cannot be bypassed by forgetting to call something:

| Piece | Role |
| --- | --- |
| `AuditActor` | Who is responsible: `User`, `PluginForUser`, `PluginAlone`, `System`. |
| `ApplicationDbContext.AuditActor` | Request-scoped, defaults to `System` — an unattributed write is never blamed on a leftover user. |
| `AuditWriter` | Reads the change tracker into rows: only properties that really changed, before/after, redaction, soft-delete → `Deleted`, store-generated keys resolved after the insert. |
| `AuditAttributionMiddleware` | Stamps the request's user, once, after authentication. |

`AuditEntry` gained `Source` (User/Plugin/System), `PluginName`, `EntityKey` (composite/non-long keys),
and `ProjectId` (so a trail can be read per project). A plugin write records **both** facts — the
plugin carried it out, on this person's behalf; attributing it to only one would misrepresent what
happened. `PluginDataService` sets the actor for the duration of its write and restores it after, so
the rest of the request isn't blamed on the plugin.

Two rules worth stating because they are easy to lose:

- **The audit log is never audited.** Otherwise every write doubles and recurses.
- **Sensitive values are redacted, keyed off the property name** (`password`, `token`, `secret`,
  `apikey`, `credential`). No core entity has such a property *today* — which is exactly why the rule
  is pinned by a test: the first one added must not leak into a table that more people can read than
  the one it describes.

Audit is the compensating control for a trust boundary that isn't a security boundary: if a plugin
does something surprising, it is attributable.

Ordinary attribution stays truthful too: `CreatedByName`/`UpdatedAt` reflect the acting user for
`AsUser`, and the plugin's display name for `AsPlugin`, so the UI never implies a human did
something a robot did.

### G. Safety rails

**Implemented**, with the ceilings in `PluginDataLimits`:

| Rail | Limit | Behaviour |
| --- | --- | --- |
| Query page size | 200 | Clamped, not refused — the page comes back with a truthful total so callers page properly |
| Writes per request | 200 | `PluginQuotaExceededException` — an error, never a silent truncation |
| Batch size | 100 | Refused before anything is written |
| Write nesting depth | 2 | The re-entrancy guard (§E) |

- **Batch operations** (`UpdateManyAsync`) make bulk work one authorized, audited call rather than a
  thousand. The **whole batch is authorized before any of it lands** — half a batch is worse than
  none, because the caller has no way to know what took effect.
- **Denials and quota breaches are logged** with plugin, capability, project, and who it was acting
  as — a plugin repeatedly failing checks or hitting ceilings is either misconfigured or doing
  something it shouldn't. Surfacing them on the System page is still outstanding.

**Partly built.** Cancellation is checked at each operation boundary, but the core services take no
`CancellationToken`, so it cannot flow deeper than that; and there is no timeout on `AsPlugin`
background work. Both need core signatures to change, which is a bigger, separate job.

## Worked examples

**Poker applying points (today's only writer).** Its controller already gates on `IProjectAccess`,
then calls `IEstimateWriter` with no caller. Rewritten:

```csharp
await data.AsUser(User).WorkItems.UpdateAsync(cardId, new UpdateWorkItem { StoryPoints = points }, ct);
```

The controller's own check stays (fail fast, good errors), but is no longer load-bearing: the host
re-checks. Poker needs exactly `workitems:write`, and nothing it does can exceed the facilitator's
own rights.

**A hypothetical auto-triage plugin** watching a webhook: needs `workitems:read`,
`workitems:transition`, `comments:write`, and `RequiresSystemActor` (no user is present). Two
approvals, by two different people, for two different questions:

1. a **system admin** grants those three capabilities — "this plugin may do this kind of thing here";
2. each **project admin** who wants automated triage flips the system-actor toggle on their project —
   "…and it may do it in *my* project without anyone asking."

Until step 2, the plugin loads, its endpoints work, and its background triage simply does nothing in
that project — `AsPlugin()` is denied and logged. It can never delete anything or touch project
settings, and every transition it does make is audited as performed by the plugin.

## Migration from the current seams

**Done, and the work-item seams have since been deleted.** `IWorkItemAccess` and
`IEstimateWriter` were `[Obsolete]` for a while, with messages naming what to use instead, on
the argument that an out-of-tree plugin built against them should get a compiler warning
telling it where to go rather than a DI failure at startup. That argument assumed out-of-tree
plugins; there are none yet, the in-tree ones never used these seams, and the shims were left
carrying nothing but their own `CS0618`. So they are gone, with their adapters and the
`FakeWorkItemAccess` double.

`IResourceGraph` stays `[Obsolete]` and registered, for a reason that is not about migration
at all: it is the implementation `IGraphData` runs on. It goes when that is collapsed into the
authorized surface, which is a change to live code rather than a deletion.

They differed from the replacement in ways worth naming, since "use the new one" is not
self-evidently better, and the table is the record of what was retired:

| Seam | What it actually did |
| --- | --- |
| `IWorkItemAccess` | Trusted the CALLING plugin to pass a project it had already authorized |
| `IEstimateWriter` | Wrote through the repository — bypassing card-service invariants and lifecycle hooks — and took the actor as a *string*, with no principal to check against |
| `IResourceGraph` | Attached links with **no permission check at all** |

Rather than "keeping its shape and taking a caller context", the graph moved onto the scope as
`IPluginDataScope.Graph`. It had to: `IResourceGraph` is injected directly from DI with no plugin
identity attached, so the host cannot tell *which* plugin is calling — and without that there is
nothing to check a capability against. `IResourceGraph` remains the implementation `IGraphData` runs
on, now behind the authorizer.

All four in-tree plugins moved and now declare manifests:

| Plugin | Capabilities | Why |
| --- | --- | --- |
| Planning poker | `workitems:read`, `workitems:write` | Shows the task being pointed; writes the agreed estimate |
| Jenkins | `graph:read`, `graph:write` | Reads each pipeline's CI-job status; attaches references to pipelines |
| Wiki.js | `graph:read`, `graph:write` | Checks the requirement exists; links its wiki page back |
| Gitea | `graph:write` | Links a created branch back to its task |

None declares `RequiresSystemActor`: every one of these happens because a person clicked something.

**Operational consequence, stated plainly.** As first shipped, all four went dark: their capabilities
resolved to the empty set until a system admin approved each manifest, and the refusal surfaced as a
500. Both halves of that were wrong — see **D3** (installing is the consent, so these are granted on
load) and `PluginExceptionFilter` (a refusal is a 403 naming the plugin, the capability and the
reason). None of the four asks for an irreversible capability, so none needs an approval to work; an
admin can still narrow any of them at any time.

## Phasing

1. **Identity + context plumbing.** `PluginSetupContext`/`PluginIdentity`, `IPluginData` with
   `AsUser`/`AsPlugin`, the intersection check, and the **total `OwningProjectOf` resolution** — with
   **only the operations that exist today** (`WorkItems.GetAsync`, an estimate update). No new
   powers; prove enforcement in isolation. The ownership boundary (D2) needs tests built on a
   program + child + public-project fixture, asserting that `AsPlugin` opted in at one project
   cannot write a sibling's, a child's, a parent program's, or a public project's records — and that
   `AsUser` still can wherever the user legitimately could.
2. **Capability manifest + grants.** Declaration, storage, the System-page approval UI, per-project
   narrowing, the **per-project system-actor opt-in (default off)**, and review on manifest change.
   Originally specified as deny-by-default from this point; **superseded by D3** — the baseline is
   the install grant, and only the irreversible capabilities, `Optional`, and newly-added asks start
   off. `AsPlugin()` is still denied — loudly and legibly, with a message naming the toggle — in
   every project that hasn't opted in.
3. **Audit.** Write `AuditEntry` for every mutation — **users, plugins, and the system alike**, at the
   `SaveChanges` chokepoint (§F). Scope widened from the original "plugin mutations only": a trail
   that records only plugin writes can't answer the question people actually ask. Surfacing a
   filtered view for admins is still outstanding.
4. **Broaden the surface.** Work-item create/update/transition/assign/delete, batch updates, comments,
   sprint membership, guarded queries — each with its capability, tests, and rails. Two things named
   here are still open: cross-project **graph references** (§D) and **cancellation reaching the core
   services** plus an `AsPlugin` timeout (§G). The sprint surface is reads plus membership; creating,
   activating and completing sprints is not exposed.
5. **Migrate + deprecate.** Done — see *Migration from the current seams*. Poker, Jenkins, Wiki.js
   and Gitea all moved onto `IPluginData`; `IWorkItemAccess` and `IEstimateWriter` are deleted
   and `IResourceGraph` is obsolete but still registered; the graph gained its caller context as
   `IPluginDataScope.Graph` rather than by changing `IResourceGraph`'s signature.

## Decisions

- **D1 — `AsPlugin` (system-actor) mode is opt-in PER PROJECT, default off.** System-level
  enablement remains the outer gate — a system admin can still make a plugin unavailable outright,
  and nothing can be opted into that wasn't granted system-wide — but "this plugin may act without a
  human **in my project**" is a separate, affirmative decision belonging to the project admin.
  Rationale: `AsUser` is self-limiting (bounded by a real person's rights), so plugin-enablement
  covers it; `AsPlugin` has no such ceiling, so it gets its own switch. See §B and §C.
- **D2 — For `AsPlugin`, authority follows OWNERSHIP, not visibility.** A project can see records it
  doesn't own (program subtree, public projects, graph links, cross-project card links, inherited
  types). Consent doesn't travel across those links: a write is allowed only where the *owning*
  project opted in; reads default to the opted-in project, with cross-project items visible as graph
  references only. Notably, core's program-planning right (`CanPlanViaProgramAsync`) is **not**
  inherited by a plugin opted in at the program — the child project must opt in itself. `AsUser` is
  unaffected: it inherits core's per-user answers, program planning included. See §B.
- **D3 — Installing a plugin is the consent. Capabilities are granted on first load.**

  *(This reverses an earlier version of D3 that required manual approval for everything. That
  position lasted about as long as it took to notice it was incoherent — recorded here rather than
  quietly edited away, because the reasoning is the useful part.)*

  A plugin is **enabled the moment it loads**: it serves HTTP routes, contributes controllers, owns
  its own Postgres schema, and runs in-process. Nobody approves any of that. Denying the same plugin
  `workitems:read` therefore protects nothing — as §"Trust vs. security" already says, an in-process
  plugin *"could reflect its way to the `DbContext` regardless of this design"*. Against a hostile
  plugin the denial is theatre; against a cooperative one it is just a broken feature. The install —
  today filesystem access to the server, later a runtime install flow that shows the manifest — is
  where the trust decision genuinely happens.

  So `SystemApprovedAsync` resolves as:

  | State | What the plugin holds |
  | --- | --- |
  | Never reviewed | `manifest.GrantedOnInstall` — `Required`, minus the irreversible set |
  | An admin decided | Exactly what they stored, never recomputed |
  | Manifest grew | The stored set; the newly-declared capability is denied until approved |

  Always intersected with the current manifest, so a capability the plugin stopped asking for stops
  being granted.

  Three things this keeps:
  - **`Optional` is not granted on install.** Otherwise the required/optional distinction means
    nothing and there is no dial left to turn.
  - **`workitems:delete` and `projects:admin` always need an explicit yes**
    (`PluginCapabilities.RequireExplicitApproval`), even when declared `Required`. The line is
    **recoverability**, not how powerful something sounds: a wrong transition can be undone, a
    deleted work item may not be. A guard against *accidents* needs exactly one thing — a human pause
    before the irreversible.
  - **`RequiresSystemActor` is unaffected** (D1). It is the only mode with no human ceiling, and it
    is a per-project decision anyway.

  **The fingerprint stopped being load-bearing.** It flags "this changed since review" for the UI; it
  no longer gates enforcement. A new capability is denied because it is absent from the stored grant,
  not because a hash differs. Making the hash the enforcement meant one added capability revoked all
  the others — a plugin asking for *more* ended up able to do *less*, which is how four working
  plugins went dark simultaneously and is nobody's idea of failing closed.

  **Accepted cost:** an unreviewed plugin that upgrades silently widens to its new `Required` set,
  because its baseline is recomputed rather than stored. That is bounded — never the irreversible
  capabilities, never `Optional` — and it only applies while nobody has expressed an opinion. One
  approval or revocation pins it forever. The UI marks these "Not reviewed" rather than letting them
  read as approved.

## Risks and open questions

- **R2 — Enforcement must not be re-implemented.** The intersection check has to call the very same
  `IProjectMemberService` methods controllers use; a parallel copy will drift and become a bypass.
  This argues for a single `PluginAuthorizer` that is the only thing plugins can reach.
- **R3 — Ergonomics vs. safety.** If the API is tedious, plugin authors will reach around it (raw
  `DbContext` is right there). The scoped-accessor shape is chosen to be *pleasant* for that reason;
  it should be reviewed by writing a real plugin against it before phase 4 broadens it.
- **R4 — Lifecycle-hook recursion** (see §E) is a real deadlock/livelock risk; the depth guard needs
  a test, not just a comment.
- **Q1 — Capability granularity.** Is the table in §C the right cut? Specifically: should
  `workitems:write` be split further (dates/tags vs. title/description), or is that over-fitting?
  *Recommend the coarse cut, revisited once two or three real plugins exist.*
- **Q2 — Should `AsUser` accept a resolved user id** as well as a `ClaimsPrincipal`, for plugins
  processing a queue of user-initiated work items? It is convenient and it weakens the "a live
  request proves the user is present" property. *Recommend no in v1.*
- **Q3 — Do we need row/field-level rules at all,** or is project-scoped enough forever? Core has no
  row-level model today; adding one *for plugins only* would be strange. *Recommend staying aligned
  with core, and revisiting if core ever gains them.*
- **Q4 — Cross-project plugins** (a portfolio report over many projects): under `AsUser`,
  `QueryAsync` scoped to the user's accessible projects handles reads. Under `AsPlugin` the answer is
  now explicitly "opt each project in" (D2) — correct for safety, but it means a genuinely
  portfolio-wide automation needs N toggles. Is a *program-level* opt-in that cascades to the subtree
  worth adding later, given the program admin arguably does have standing over their own subtree?
  *Recommend not in v1 — cascade is exactly the "consent travels" shortcut D2 exists to prevent, and
  it should only be reconsidered with an explicit, visible-to-the-child indication that it is in
  force.*

## Out of scope

- **Out-of-process / sandboxed plugins** — the only true security boundary, and a much larger design.
- **Direct database access** for plugins (their own schema aside, per `Specs/PluginArchitecture.md`).
- **Impersonating stored users** for background work (§B).
- **A public/remote plugin API** — this is an in-process SDK surface only.

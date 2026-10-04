# Planning poker as a feature plugin

> **Status:** Implemented - Ships as a plugin.

> **Historical note.** Mattermost was removed from the product in August 2026. It is still named below;
> those mentions are history, not current state. The five bundled plugins are Gitea,
> Jenkins, Wiki.js, Planning poker and Triage.

**Status:** IMPLEMENTED (Aug 2026). See "As built" at the end for the three places the
implementation deviated from this draft.

> **Superseded in part.** The `IWorkItemAccess` / `IEstimateWriter` seams this document designs
> have since been removed. Poker reaches core data through `IPluginData<PlanningPokerPlugin>` and declares
> a capability manifest (`workitems:read`, `workitems:write`) that a system admin must approve —
> see `Specs/PluginDataAccess.md`. The reasoning below about *why* the seams were narrow still holds;
> the mechanism moved. This document is kept as the record of what was built, not as current guidance.

## Goal

Planning poker is a **ceremony**, not part of the planning domain: teams that don't point stories
never touch it, and the app is complete without it. It should ship as a plugin
(`AgilePlanner.Plugins.PlanningPoker`) that owns its API, logic, schema, and UI — following the
pattern proven by the Jenkins/Pipelines cutover (`Specs/PluginArchitecture.md`).

**This is the first extraction of a feature that reads and writes CORE domain data.** Pipelines,
Wiki.js, Gitea, and Mattermost all owned self-contained data; poker's whole purpose is to put a
number on a *card*. That difference is the entire substance of this spec — everything else is a
repeat of a path we've walked four times.

## What exists today

| Piece | Files |
| --- | --- |
| API | `Controllers/PlanningPokerController.cs` (`api/v1/poker/sessions`, 9 endpoints) |
| Logic | `Services/PlanningPokerService.cs` + `IPlanningPokerService` |
| Data | `Repositories/PlanningPokerSessionRepository.cs`, `PokerVoteRepository.cs` (+ 2 interfaces) |
| Entities | `PokerSession`, `PokerVote` (+ 2 `DbSet`s, 3 historical migrations) |
| DTOs | `Dtos/Planner/PokerDtos.cs` |
| Feature flag | `Project.EnablePoker` + `ProjectDto`/`UpdateProjectDto` + `ProjectService` defaults |
| UI | `pages/PokerPage.tsx`, `components/poker/PokerBacklog.tsx`, nav item in `AppLayout.tsx` |

Behaviour worth preserving verbatim: one room per user per project (creating twice rejoins);
only the facilitator selects the task, reveals, clears, applies points, and ends; ending
**hard-deletes** the room and its votes; the deck is Fibonacci 0–21 plus `coffee` and `?`, validated
server-side; votes are masked until revealed; the room polls (3s room / 5s lobby).

## The hard part: poker needs core data

`PlanningPokerService` depends on **`ICardRepository`, `ICardService`, and `IUserRepository`** —
none of which a plugin may reference. Four distinct needs:

| # | Need | Used by | Today |
| --- | --- | --- | --- |
| 1 | **Read a card** (ref, title, description) to show what's being pointed | room state, lobby summaries | `ICardService.GetDtoAsync` |
| 2 | **Validate a card belongs to the project** before selecting it | `SelectCardAsync` | `ICardRepository.GetByIdAsync` |
| 3 | **Write story points to a card** | `ApplyPointsAsync` | `ICardRepository.UpdateAsync` (narrow field write) |
| 4 | **Resolve voters to display name + avatar** | room state | `IUserRepository.GetByIdsAsync` |

Needs 1 and 2 are *reads of a work item*; 3 is a *narrow write*; 4 is *user presentation*.

### Proposed SDK additions (generic, not poker-shaped)

Following the rule established in `Specs/PluginArchitecture.md` — **the SDK holds only generic host
capabilities, never feature-shaped contracts** — poker gets no `IPokerHost`. Instead, two small
generic seams that any future plugin would want:

```csharp
/// Read-only view of work items for plugins that reference them.
public interface IWorkItemAccess
{
    /// The card's display summary, or null when it doesn't exist / isn't in the project.
    Task<WorkItemSummary?> GetAsync(long projectId, long cardId, CancellationToken ct);

    /// Cards in a project, for pickers. Bounded; ordered by ref.
    Task<IReadOnlyList<WorkItemSummary>> ListAsync(long projectId, WorkItemQuery query, CancellationToken ct);
}

/// A work item as plugins see it: identity + presentation, never the full entity.
public sealed record WorkItemSummary(long Id, long ProjectId, string RefCode, string Title,
                                     string? Description, int? StoryPoints, string? State);

/// Narrow, audited estimate write — the ONE mutation poker needs.
public interface IEstimateWriter
{
    /// Sets a work item's story points (clamped ≥ 0). False when the card doesn't exist or
    /// isn't in the project. Touches nothing else on the card.
    Task<bool> SetStoryPointsAsync(long projectId, long cardId, int points, string actor, CancellationToken ct);
}

/// Display identity for users a plugin has ids for (name + avatar) — no emails, no roles.
public interface IUserDirectory
{
    Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);
}
public sealed record UserSummary(Guid Id, string DisplayName, string? ProfileImageUrl);
```

Plus one addition to the existing `IProjectAccess` (poker gates on the *caller's user id*, which
`IProjectAccess` doesn't expose today):

```csharp
Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal);
```

**Why these and not "give plugins the DbContext":** the seams stay narrow and auditable —
`IEstimateWriter` can only touch story points, `IUserDirectory` can only return display identity
(deliberately *not* email — Mattermost's contacts flow proved the client can supply emails when it
legitimately has them). Host implementations are thin adapters over existing core services, exactly
like `ProjectAccessAdapter`/`PluginGateAdapter`.

> **Alternative considered — client-supplied card data** (the pattern used for the Wiki.js and
> Mattermost extractions, where the browser passes what it already has). **Rejected here:** poker's
> card selection and points-apply are authority decisions in a *shared, multi-user room*; trusting
> a facilitator's browser to say "card 42 is in this project, set it to 8 points" would let a
> crafted request point a card in another project. The reads could be client-supplied, but the
> writes cannot, and splitting the two would be more confusing than the seams above.

## Plugin ownership

| Concern | Where it lands |
| --- | --- |
| `api/v1/poker/sessions` (all 9 endpoints, unchanged routes) | plugin controller via application parts |
| `PlanningPokerService` + repositories | plugin services over its own `DbContext` |
| `PokerSession` / `PokerVote` entities | plugin entities; **`ProjectId`/`CurrentCardId`/`FacilitatorUserId` become soft references** (no cross-schema FKs) |
| `PokerDtos.cs` | plugin DTOs (same JSON shapes) |
| Schema | auto-derived (`PluginSchema.For`) via `AddPluginDbContext<PokerDbContext>()`, self-migrating |
| Frontend | `src/plugins/planningpoker/` — nav item + route, using the existing frontend plugin registry |

**Adopt-or-create baseline migration**, exactly like the pipelines one: move `public."PokerSessions"`
and `public."PokerVotes"` into the plugin schema (dropping their FKs) when they exist, else create
fresh. A companion **no-op core migration** removes the entities from core's model without dropping
tables (the `RemovePipelinesFromCoreModel` precedent — the plugin's migration owns the tables in
every scenario).

*Note: rooms are ephemeral by design (ending hard-deletes). If a simpler cutover is preferred, the
plugin could create empty tables and let in-flight rooms die with the deploy — **not recommended**,
since it's gratuitous data loss for no saved effort. Adopt-or-create is already a proven pattern.*

## The `EnablePoker` flag — the one core change that isn't deletion

`Project.EnablePoker` is a **core column** driving a core settings toggle, the nav item, and
`ProjectService` defaults. A plugin shouldn't own a column on `Projects`, and core shouldn't know
the word "poker". Three options:

1. **Retire it; use the existing plugin gate (recommended).** `PluginGate` already supports
   per-project enable/disable (`Project.DisabledPlugins`), which is *precisely* this feature with a
   generic name. Project admins toggle "Planning poker" in the plugins section instead of the
   features section; the frontend plugin's nav item already gates on the providers list. Migration:
   for every project with `EnablePoker = false`, append the plugin name to `DisabledPlugins`, then
   drop the column. **One-way data transform — must be verified on a scratch DB.**
2. **Keep the column, ignore it.** Zero migration risk, but leaves a poker-shaped column in core
   forever, contradicting the sweep we just completed.
3. **Generic plugin settings blob.** Over-engineering for one boolean.

*Recommend option 1* — it deletes core knowledge and reuses a mechanism already in place. Flag for
review: it **moves the user-visible toggle** from Project settings → Plugins, which is a small UX
change worth confirming.

## Frontend

`PokerPage.tsx` + `PokerBacklog.tsx` move to `src/plugins/planningpoker/`, and the nav entry moves
from `AppLayout.tsx`'s hardcoded `features.poker` branch to the plugin's `navItems` contribution
(the pattern the `pipelines` frontend plugin already uses; `order: 80` preserved).

**`PokerBacklog` reads core card/sprint data** through `useGetProjectCardsQuery` / `useGetSprintsQuery`.
That's fine and needs no change: those are the app's own authenticated endpoints, and frontend
plugins are compiled into the SPA (build-time discovery, per PLUGINS.md) — the ALC/assembly
boundary that governs backend plugins has no frontend equivalent. Only the *backend* needs seams.

## Phasing (each shippable)

1. **SDK + host seams.** `IWorkItemAccess`, `IEstimateWriter`, `IUserDirectory`,
   `IProjectAccess.ResolveUserIdAsync`, and their host adapters. No behaviour change; core still
   owns poker. Ship and verify the adapters against existing core services.
2. **Stand up the plugin.** New project, `PokerDbContext` (auto schema), entities, repos, service,
   controller — all consuming only SDK contracts. Adopt-or-create baseline; verify **all three
   paths** (adopt-from-public with live rooms, fresh, idempotent re-run) on scratch Postgres.
3. **Delete core poker.** Controller/service/repos/entities/DTOs/`DbSet`s + the no-op core
   migration; sweep comments so core says nothing about poker.
4. **Frontend move + flag retirement.** Pages into `src/plugins/planningpoker/`, nav via `navItems`,
   `EnablePoker` → `DisabledPlugins` migration, drop the column and its DTO/service references.
5. **Verify.** Builds, both test suites, and a live click-through: create room, two browsers vote,
   reveal, apply points (confirm the card updates), end room, and the enable/disable toggle.

## Risks & open questions

- **R1 — the seams are the whole design.** If `IWorkItemAccess`/`IEstimateWriter` feel poker-shaped
  in review, the extraction is wrong; they should read as capabilities *any* plugin might use (a
  future "story sizing bot" or an external estimation tool would want exactly these).
- **R2 — `EnablePoker` retirement is a one-way data transform.** Verify on a scratch DB; document
  rollback (re-add column defaulting true).
- **R3 — polling across the ALC.** The room polls every 3s; the plugin's endpoints now cross the
  application-part boundary. No reason to expect a problem (the pipelines browse polls the same
  way), but confirm under two concurrent browsers.
- **Q1 — Ceremony or integration?** This is the first *ceremony* plugin, whereas every existing
  plugin fronts an external service. Confirm the plugin system is the right home for in-app
  features (this spec assumes yes — it's the stated goal).
- **Q2 — Should the nav item stay at `order: 80`,** or do plugin-contributed items sort after core
  items? (Pipelines already slots in via `order`, so precedent says keep it.)
- **Q3 — Scope check:** Test plans and Requirements are equally "not core" by the same argument.
  Is poker a one-off, or the first of a series? If a series, the seams in phase 1 should be reviewed
  with those in mind (test plans would need the same work-item reads).

## Out of scope

- Real-time transport (SignalR/WebSocket) to replace polling — worth doing, unrelated to plugin-ness.
- Estimation history / velocity analytics from past rounds (rooms are deleted on end today).
- Async ("hidden until everyone votes") or multi-round modes.

---

## As built (Aug 2026)

All five phases shipped. `AgilePlanner.Plugins.PlanningPoker` owns the entities, `PokerDbContext`
(auto-derived schema `agileplanner_plugins_planningpoker_19e43239`, self-migrating), repositories,
service, DTOs, and the controller at the **unchanged** `api/v1/poker/sessions` routes. Core keeps no
poker code: controller, service, repos, entities, `DbSet`s, DTOs, and DI registrations are gone, and
a hand-written **no-op** core migration (`RemovePokerFromCoreModel`) removes the entities from core's
model without dropping the tables — the plugin's baseline adopts them.

**Three deviations from the draft above, all discovered by reading the code:**

1. **`IWorkItemAccess` returns `CardDto`, not a trimmed `WorkItemSummary`.** The room hands
   `session.currentCard` straight to the shared `CardEditorDialog` (so participants see blockers,
   references, and comments while estimating), which needs the whole card. A narrower projection
   would have forced the client to re-fetch it. `AgilePlanner.Dtos` is already the contract assembly
   both core and plugins share (and is ALC-deferred to the host), so this costs nothing
   architecturally and keeps the poker wire shape **byte-identical**. `WorkItemSummary` was dropped;
   `UserSummary` survives as designed.
2. **`IProjectAccess` gained `IsAdminAsync` as well as `ResolveUserIdAsync`** — the "end someone
   else's abandoned room" path needs the admin check, which the draft missed.
3. **No new endpoint was needed for nav gating.** `ProjectDto.DisabledPlugins` is already returned to
   every member, and `ProjectNavItem` already had an `isVisible(project)` hook, so the frontend
   plugin gates its own menu entry — the concern raised against option 1 in the flag discussion
   turned out to be a non-issue.

**Verified on scratch Postgres**, seeded pre-cutover with a live room (2 votes) and a project whose
poker was off *and* which already had another plugin disabled:
- `EnablePoker` → `DisabledPlugins` transform: `''` stayed `''`; `'Gitea'` became
  `'Gitea,Planning poker'` (append, not overwrite); column dropped.
- Core's removal migration **left the poker tables in place**; the plugin then adopted them with all
  rows intact, and `public` came out clean.
- The intra-plugin `PokerVotes → PokerSessions` cascade **survived the move** (verified by deleting a
  session and watching its votes go); **zero** FKs point out of the plugin's schema.
- Fresh-install path creates the tables; re-run is a no-op.

Plus: all 10 projects build, 76/76 backend tests, `tsc` clean, 67/67 frontend tests.

**One behaviour change worth knowing:** core's `ProjectService` used to force `EnablePoker = false`
for the Waterfall, IssueTracker, and Program project types. Core no longer decides which plugins a
project type disables, so **new** projects of those types now get poker enabled and can turn it off
per project (Project settings → Plugins). Existing projects are unaffected — their old flag was
migrated faithfully.

**Frontend:** `PokerPage` + `PokerBacklog` moved to `src/plugins/planningpoker/`, the nav entry moved
from `AppLayout`'s hardcoded `features.poker` branch to the plugin's `navItems` (order 80 preserved),
and the `poker` project-feature flag is gone. The route registration in `App.tsx` and the RTK
endpoints in `store/api.ts` stay where they are — matching how the pipelines plugin left things, since
frontend plugins compile into the SPA and have no assembly boundary to respect.

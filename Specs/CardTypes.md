# Card Types, Capabilities, and Containment — Design & Plan

> **Status:** Implemented - Custom types, capabilities and subtasks all shipped.
> `CardHierarchy.md` (Design) proposes replacing the containment model and the subtasks.

## Status

**Implemented.** All three goals below shipped: `CardTypeDefinition` is the source of truth,
custom per-project types exist, and Subtask is a built-in type. The plan below is kept as the
record of the design and the decisions (D1-D6) it settled.

This spec turned three related goals into a sequenced, shippable plan:

1. **Behavior driven by role, not scattered type checks** — today ~105 sites filter epics /
   milestones / program-epics out of something (`isWorkItem`, `type !== Epic`, …), and nothing
   stops an invalid state like an Epic assigned to a sprint (`CardService.AssignToSprintAsync`
   sets `SprintId` with no type guard).
2. **User-defined custom card types** in addition to the built-ins (Task, Bug, Story, Feature,
   Epic, ProgramEpic, Milestone).
3. **Subtasks** — a Task can contain child cards, making it *container-like* while remaining
   real work (on the board, in a sprint). "Container" is therefore a *capability*, not a kind.

The unified "everything is a `Card` with a type" model is kept — both new features would be
far harder with separate `Epic`/`Milestone` entities, and the mature tools (Jira, Linear,
Azure DevOps) all use a unified work-item-with-type model. The fix is to move the *type's
behavior into data* and enforce it at the boundaries.

## Decisions to confirm before Step 1

These shape the migrations; worth locking first.

| # | Decision | Options | Recommendation |
|---|---|---|---|
| D1 | **Type scope** | Per-project, inherited down the program ancestor chain (like `WorkflowState`) vs application-global (like `LinkType`) | **Per-project inherited.** Types feel project-scoped, and `WorkflowState` — which is keyed by card type — is already per-project. |
| D2 | **Containment model** | (A) keep `EpicId`, add a separate subtask parent; (B) one same-project `ParentId` that folds in epic membership + subtasks, with legality from type levels | **(B) unified `ParentId`**, given custom types + subtasks will keep growing the hierarchy. `ProgramEpicId` stays separate (it's a distinct *cross-project* program relationship). Higher risk — see Step 3. |
| D3 | **Capability representation** | Free-form capability flags vs a fixed `kind` enum | **Flags on the type row** (below), with a `baseKind` that seeds sensible defaults so the UI stays simple. |
| D4 | **Custom-type authoring** | Users set arbitrary capabilities vs pick a base kind (Work item / Container / Marker) that presets them | **Pick a base kind**, advanced flags optional later. Prevents nonsensical types (a schedulable marker). |
| D5 | **Subtask depth** | Single level (task → subtask) vs arbitrary nesting | **Cap by type level** (D2); built-ins give one subtask level. Custom levels can deepen it. |
| D6 | **Parenting strictness** | Level-monotonic (any lower level under any container — allows skip-level, e.g. subtask directly under epic) vs strict adjacency (subtask *only* under task, task *only* under epic) | **Level-monotonic now; defer strict adjacency.** Enforce the cheap invariants (below); skip-level is odd but not corrupting, and strict adjacency needs per-type allowed-children config that's awkward for custom types. Tightenable later via ONE validator + an *additive* migration — no lock-in, so don't build it speculatively. |

## Target model

### `CardTypeDefinition` (new table)

Replaces the `CardType` enum as the source of truth. Built-ins are seeded rows (the
`LinkType` / `WorkflowState` precedent: fixed IDs, `IsBuiltIn`, undeletable).

```
CardTypeDefinition
  Id              long   (built-ins get fixed IDs 1..7 so existing Card.Type ints map cleanly)
  ProjectId       long?  (null = built-in/global; set = a project's custom type)   [D1]
  Name            string ("Task", "Spike", …)
  Color           string (hex; replaces the hardcoded cardTypeColor switch)
  Icon            string?(optional icon key for the chip)
  IsBuiltIn       bool
  SortOrder       int
  BaseKind        enum   { WorkItem, Container, Marker }   [D4] — seeds the flags below
  -- capabilities (the behavior the ~105 filters currently encode ad hoc) --
  Schedulable       bool  (eligible for backlog / sprint / board)
  TimelineMarker    bool  (single-date, timeline-only; never backlog/board)  -- Milestone
  CanContainChildren bool
  RollUpCompletion  bool  (completion derives from children)
  Level             int   (nesting rank; a type may parent types of a LOWER level)  [D2/D5]
```

Built-in seeds:

| Type | BaseKind | Schedulable | TimelineMarker | CanContain | RollUp | Level |
|---|---|---|---|---|---|---|
| Task | WorkItem | ✓ | | ✓ (subtasks) | optional | 10 |
| Bug / Story / Feature | WorkItem | ✓ | | | | 10 |
| Subtask *(new built-in)* | WorkItem | ✓ | | | | 5 |
| Epic | Container | | | ✓ | ✓ | 20 |
| Milestone | Marker | | ✓ | | | — |
| ProgramEpic | Container | | | ✓ | ✓ | 30 |

> Note: `Task` both schedules *and* contains — this is why a single `kind` was too coarse and
> capabilities are separate flags.

### `Card` changes

- `Card.Type` (enum) → `Card.CardTypeId` (FK to `CardTypeDefinition`). Existing int values map
  1:1 to seeded built-in IDs.
- `Card.ParentId` (self-ref, same project) — **[D2-B]** unifies `EpicId` (epic membership) and
  the new subtask parent. Migration: `ParentId = EpicId` where set. `EpicId` removed after.
- `Card.ProgramEpicId` — **unchanged** (cross-project program relationship stays its own thing).
- `Card.Color` — stays as a per-*instance* override (an individual epic tinted differently);
  the *type* now carries the default color.

### DTO / API shape

- `CardDto` keeps a numeric `type` for compatibility but gains the resolved type info the UI
  needs without a second lookup: `typeName`, `typeColor`, and the capability flags (or a
  compact `typeCapabilities` object). The frontend stops switching on a hardcoded enum.
- New `GET projects/{id}/card-types` → the effective type list (built-ins + inherited customs),
  cached with a `CardTypes` RTK tag.

## The classification seam (used everywhere)

A single helper on each side replaces the ~105 ad-hoc checks. Backend: a
`CardTypeCatalog`/service that resolves `CardTypeId → definition` (from the per-request project
graph cache, like `ProjectGraphCache`). Frontend: type info arrives on the DTO, plus small
predicates `isSchedulable(card)`, `isMarker(card)`, `canContainChildren(card)`.

Every current filter maps to a capability:

| Today | Becomes |
|---|---|
| `type !== Epic && type !== Milestone` (work-item counts) | `def.Schedulable` |
| milestone excluded from backlog/board | `!def.TimelineMarker` on those queries |
| epic excluded from backlog; shown in epic column | `def.CanContainChildren` |
| "epic can hold children" | `def.CanContainChildren` |
| sprint eligibility (currently unguarded) | `def.Schedulable` (server-enforced) |

---

## Step 1 — Capability model + catalog (foundation, **no schema change**)

**Goal:** types become *addressable data with capabilities* — but as **code, not a table** —
plus the service seam Step 2 routes behavior through. **Zero behavior change, zero migration.**

> **Sequencing note (revised):** the original plan put the `CardTypeDefinition` table + the
> `Type`→FK swap + the `WorkflowState` re-key in Step 1. They're deferred to **Step 4**, because
> only custom types actually need persistence + FK storage; built-ins are immutable and live in
> code. This keeps Steps 1–3 schema-light and consolidates all the risky migration into one
> place. Step 2 (behavior) needs only the catalog, which serves from code.

**Backend**
- `CardTypeInfo` + `BuiltInCardTypes` (in `DataAccess`, next to the `CardType` enum): the 7
  built-ins with the capability table above, in code. Single source of truth for built-ins.
- `ICardTypeCatalog` / `CardTypeCatalog` (scoped service, DI-registered): `Resolve(CardType)`,
  `GetForProject(projectId)`, and the capability predicates `IsSchedulable` / `IsMarker` /
  `CanContainChildren` / `RollsUpCompletion`. Serves built-ins from `BuiltInCardTypes`; Step 4
  extends it to merge per-project customs from the DB.
- `CardTypeDefinitionDto` + `GET projects/{id}/card-types` (access-gated) returning the
  effective type list (built-ins for now).

**Frontend**
- `CardTypeDefinitionDto` type + `getCardTypes(projectId)` RTK query + `CardTypes` tag — proves
  the endpoint and sets up Steps 2/4. The pervasive `cardTypeLabel`/`cardTypeColor`/type-picker
  repoint is deferred to **Step 4** (it needs the per-project custom-type design and touches the
  chip color model, which is more than "foundation").

**Risk / done-when**
- Low — additive code only, no DB touch.
- **Done when:** the catalog resolves every built-in's capabilities; `GET card-types` returns
  them; the frontend query is wired. A repo test asserts the built-in capability table. Nothing
  behaves differently yet.

## Step 2 — The behavioral fixes + the capability plumbing (**DONE, Aug 2026**)

**Scope note (revised):** the two user-visible fixes (sprint guard, completion rollup) landed
here, plus the DTO/frontend capability plumbing. The **mechanical conversion of the ~105 filter
sites and the EF query filters was deferred to Step 4** — those enum literals work correctly for
built-ins today, and Step 4's `Type`→FK swap rewrites the SQL queries anyway, so converting them
now would be throwaway work done twice. Custom types (the only thing the conversion enables)
don't exist until Step 4.

**Backend (done)**
- **Sprint guard:** `CardService.AssignToSprintAsync` throws (→ 400) when `!IsSchedulable`;
  `AddAsync`/`UpdateAsync` defensively null a non-schedulable card's `SprintId` (both DTOs carry
  it). `CardService` now injects `ICardTypeCatalog`. → an epic/milestone can't be put in a sprint
  by any path.
- **Completion rollup:** `RollUpParentCompletionAsync` — a `RollsUpCompletion` container closes
  when all children (epic → `EpicId` members; program epic → `ProgramEpicId` members) are closed
  and reopens when any child opens; recurses up (epic → program epic); empty container never
  auto-closes. Called from Add / Update / Move / AssignToSprint (reopen) / AssignToEpic (both
  ends) / Delete. Pure decision in `CardRollup.ResolveState` (unit-tested); new repo method
  `GetByEpicAsync`.
- **DTO enrichment:** `CardDto` gains `Schedulable` / `TimelineMarker` / `CanContainChildren`
  from the catalog in `EnrichAsync`.

**Frontend (done)**
- `CardDto` gains the three capability flags. `DashboardPage.isWorkItem` now = `c.schedulable`.
  (The broad `type !== Epic` → predicate conversion across planning/board/timeline rides with
  Step 4, since those are type-specific and custom types are never those types.)

**Done when (met):** an epic cannot be sprint-assigned via API or UI; an epic auto-closes when
its children all close (and reopens otherwise); capabilities are on the DTO. Tests:
`CardRollupTests`, plus `CardTypeCatalogTests` from Step 1.

## Step 3 — Subtasks (**DONE, Aug 2026**)

**Decision made: D2-A, not D2-B.** Implementing this confirmed the spec's warning — `EpicId` is
woven through the epic pages, buckets, timeline model, color enrichment, program validation, and
rollup, so folding it into `ParentId` is a large, regression-prone refactor of *working* features
that subtasks don't require. So `EpicId` was kept as-is and a **separate `Card.ParentId`** added
for subtasks. It's a strict subset of D2-B — a future unify becomes just a data migration.
Elegant upshot: scoping `ParentId` parents to **schedulable containers** (Tasks) means epics
(not schedulable) can't be `ParentId` parents, so "subtasks can't be parented to an epic" falls
out for free — no strict-adjacency config (D6) needed.

**What shipped**
- `Card.ParentId` (nullable, same-project) — a plain column like `EpicId` (no FK constraint;
  code validates). New built-in **`CardType.Subtask`** (Level 5, WorkItem, **not schedulable**,
  can't contain children) so subtasks stay off the backlog/board and out of sprints.
- **Legality** (`CardHierarchy.CanParent`, unit-tested): parent must be a schedulable container
  and `child.Level < parent.Level` — so only a Subtask (5) may sit under a Task (10); never under
  an epic/milestone/bug, and a task can't nest under a task.
- Narrow **`PUT cards/{id}/parent`** (throws→400 on an illegal pairing); create-path validation
  drops an invalid parent (like `ValidateEpicAsync`). `GET cards/{id}/subtasks`. Deleting a card
  cascades to its subtasks (they can't outlive the parent). Narrow **`PUT cards/{id}/state`** added
  (check a subtask off without a full-replace update). Backlog query switched to
  `BuiltInCardTypes.SchedulableTypes` so subtasks are excluded too. `CardDto` gains
  `ParentId`/`ParentTitle`.
- **Frontend:** `CardSubtasks` component in the card editor (shown on saved container cards) — a
  checklist with progress, add, check-off (via the state endpoint), and delete. `Subtask` is
  deliberately kept OUT of the type pickers (subtasks are created only under a parent).

**Not done (by design):** the EpicId→ParentId unification (D2-B) — deferred, becomes a pure data
migration if ever wanted. Subtask→task completion rollup is OFF (`Task.RollUpCompletion` false) —
subtasks are decomposition, the task's own completion stays manual.

<details><summary>Original D2-B plan (deferred)</summary>

**Backend**
- Introduce `Card.ParentId` (same-project self-ref) and **migrate `EpicId` into it**
  (`ParentId = EpicId`; epic membership becomes "parent is an Epic"). Remove `EpicId`.
- **One validator, cheap invariants (D6).** All parent assignment goes through a single narrow
  endpoint `PUT cards/{id}/parent`, which enforces: same project · `parent.CanContainChildren` ·
  `child.Level < parent.Level` · child is not a marker · no cycles. This is the *only* place
  parent legality is decided, so the policy can be tightened later without hunting call sites.
- **Policy = level-monotonic, not strict adjacency (D6).** The rule above permits skip-level
  (e.g. a subtask directly under an epic) — that's allowed for now. Strict adjacency ("subtask
  only under task") is a deferred, *additive* extension: a nullable per-type `AllowedChildTypeIds`
  (empty = any lower level) checked in the same validator. Don't add it until there's a concrete
  need — it's fiddly for custom types and carries no lock-in.
- **"Tasks can't be parented to a program epic" is handled by construction**, not by this
  hierarchy: `ProgramEpicId` stays a separate cross-project relationship set only through the
  program-assign flow (which operates on epics and is validated by `ValidateProgramRulesAsync`).
  A task never enters that flow, so it can't acquire a program-epic parent. Keep the two
  relationships separate to preserve this for free.
- Subtask completion participates in the same `RollUpCompletion` logic (Step 2).

**Frontend**
- `EpicsPage`, epic buckets, `childrenOfEpic`, epicColor enrichment, and the timeline model all
  read `ParentId` instead of `EpicId` (rename + generalize).
- Card editor: a "Subtasks" section on containing work items (add / list / check off), mirroring
  the epic children UI. A subtask shows its parent ref.

**Risk / done-when**
- **This is the riskiest step** — `EpicId` is load-bearing (EpicsPage, buckets, timeline,
  color enrichment). Consider the **[D2-A] fallback** (keep `EpicId`, add a dedicated
  `ParentTaskId` for subtasks only) if the unification proves too invasive; the capability model
  still works, you just carry two parent columns.
- **Done when:** a Task shows and manages subtasks; epics still group their children (now via
  `ParentId`); nesting obeys type levels; no cycles possible.

</details>

## Step 4 — Persistence + custom type definitions (**DONE, Aug 2026**)

**Chose fully-independent custom types (the FK swap), not the lower-risk "skin over a base type"
alternative** — the user wanted customs with their own workflow + capabilities. The key move that
de-risked the swap: **built-in `CardTypeDefinition` ids are seeded equal to their `CardType` enum
value (0..7)**, so the existing `Cards.Type` ints map 1:1 to `Cards.CardTypeId` with no data
remap — the migration is a value-preserving rename + widen, not a drop/recreate. Verified on a
throwaway Postgres: existing card/workflow values preserved, 8 built-ins seeded, FK rejects orphan
type ids and blocks deleting an in-use type, and the identity sequence starts customs at 1000.

**What shipped**
- **`CardTypeDefinition` table** (Id, ProjectId?, Name, Color, Kind, IsBuiltIn, SortOrder, +
  capability flags + Level). Built-ins seeded with fixed ids 0..7 in the migration (`InsertData`),
  then `setval(…, 1000)` so customs never collide. `Card.Type` (enum) → **`Card.CardTypeId`**
  (bigint FK, `OnDelete.Restrict`); `WorkflowState.CardType` → **`CardTypeId`**. One migration,
  `CardTypeDefinitions`, with hand-written value-preserving Up (EF's scaffold would have dropped
  the data).
- **`Card.BuiltInType`** (`[NotMapped]`, `CardTypeId` in 0..7 → the enum, else null) keeps the
  in-memory epic/program/milestone checks readable and makes custom cards correctly "not an
  epic/milestone/programepic" everywhere. EF queries compare `CardTypeId`; the backlog/board
  queries now `EXISTS`-join `CardTypeDefinition` on `Schedulable`/`TimelineMarker` (so a custom
  work-item lands on the backlog, a custom marker stays off the board).
- **Catalog is now async**, resolving capabilities by id: built-ins from `BuiltInCardTypes` (no DB
  hit), customs from a per-request cache of the definition rows. `GetForProjectAsync` returns
  built-ins + customs inherited down the program **ancestor chain** [D1]. CRUD
  (`POST/PUT/DELETE projects/{id}/card-types`, project admins) presets capabilities from a base
  **Kind** [D4]; delete is blocked for built-ins and for in-use types. Custom types get their own
  workflow **lazily** (the existing New/Closed + board-column seeding, now keyed by type id) — no
  eager seeding needed.
- **Frontend:** `CardDto` gains `typeName`/`typeColor` (enriched); a shared **`CardTypeChip`**
  renders every card's type — in its type's hex color, built-in or custom. The
  card-editor and workflow pickers read `card-types` (built-ins + inherited customs); a **Card
  types** tab in Project Settings manages customs (create with a base kind, rename/recolor,
  delete-guarded). The cross-project search filter stays on built-ins (customs are per-project).
- **Colors:** the server is the one source of a card's color. Every card carries its
  type's color as `typeColor`; epics, program epics and milestones may also carry their own
  `color`, and every page shows that or else `typeColor` (`cardColor` in `cardColors.ts`).
  `epicColor` is resolved the same way on the server, and program timeline items carry
  `typeColor` too. No page keeps a default of its own, which `cardColors.test.ts` enforces.
  Epic is purple (#7E57C2) and Program Epic a deeper purple (#5E35B1); Epic's old blue read
  as Feature.

**Decisions locked:** D1 per-project inherited ✓ · D3 flags on the row ✓ · D4 base-kind presets ✓.
The `EpicId`→`ParentId` unification (D2-B) remains deferred from Step 3 — orthogonal to this step.

<details><summary>Original Step 4 plan</summary>

**Goal:** users define their own types. This step owns the schema work deferred from Step 1.

**Schema (deferred here from Step 1)**
- New `CardTypeDefinition` table + `DbSet`; built-ins seeded with fixed IDs (INSERT in the
  migration, the `LinkType` precedent), each carrying a `BuiltInType` back-reference to the enum.
- `Card.Type` (enum) → `Card.CardTypeId` (FK); migration maps existing ints to the seeded
  built-in IDs. **EF gotcha:** hand-add `defaultValue`/`defaultValueSql` for the new non-nullable
  column on the non-empty `Cards` table; keep the migrator's `Environment.Exit(1)` guard.
- **Re-key `WorkflowState`** from `(ProjectId, CardType enum)` to `(ProjectId, CardTypeId)`.
- The catalog now merges DB customs (per project, inherited) on top of the code built-ins.
- Frontend presentation repoint lands here too: `cardTypeLabel`/`cardTypeColor`/type pickers
  read `card-types`, and the type chip renders the definition's (hex) color.

**Backend**
- `POST/PUT/DELETE projects/{id}/card-types` (project admin). Delete blocked while cards
  reference the type (or offer a reassign-then-delete), and always blocked for `IsBuiltIn`.
- Custom types inherit down the program ancestor chain **[D1]** (reuse the `ProjectHierarchy`
  ancestor-chain walk that `LinkType`/settings inheritance already use).
- Creating a type picks a `BaseKind` **[D4]** that presets the capability flags; a custom type
  gets a fresh `WorkflowState` set (New/Closed seeded).

**Frontend**
- A "Card types" tab in Project Settings (alongside Workflows): list built-ins (read-only) +
  customs, create/edit (name, color, icon, base kind), delete with the guard.
- The type picker everywhere now includes customs automatically (already reading `card-types`
  from Step 1).

**Risk / done-when**
- Lower risk — additive on the Step 1 foundation.
- **Done when:** an admin creates "Spike", it appears in the type picker and search filter,
  cards can be that type, and it carries its own workflow + color.

</details>

---

## Cross-cutting concerns

- **Migrations:** `ImplicitUsings` is disabled in the API + DataAccess projects (explicit
  `using`s). Migrations auto-apply at startup via `AgilePlanner.ApiMigrationService`; generate
  from the `DataAccess.PlannerContext` dir with the design-time factory. Hand-add defaults for
  new non-nullable columns. Every step that changes schema is one migration; keep them small
  and forward-only.
- **The `CardType` enum** doesn't vanish immediately — during Step 1 it can remain as a set of
  constants mapping to the seeded built-in IDs (so `WorkflowState.NewName` etc. and any
  program-only logic keep compiling), then be retired as call sites move to the catalog.
- **Program specifics** (`ProgramEpic`, milestones on the timeline, forward-only program rules
  in `Specs/Programs.md`) must keep working — `ProgramEpicId` and the timeline marker behavior
  are expressed as capabilities (`Container`, `TimelineMarker`), not special-cased enum checks.
- **Search / plugin fields / links / references / comments / tags** are unaffected — they're on
  `Card` and type-agnostic, which is the whole reason not to split into separate entities.
- **Caching:** `card-types` is per-project effective data (built-ins + inherited customs);
  invalidate the `CardTypes` tag on type CRUD, and fold the resolved definitions into the
  scoped project graph cache so card serialization doesn't fan out queries.

## Sequencing & shippability

Each step is independently shippable and ordered so value lands early:

1. **Step 1** delivers the foundation with no user-visible change (safe to ship and sit).
2. **Step 2** delivers the real bug fixes (no epics in sprints, epic auto-complete) and removes
   the 105-filter smell — the highest-value step for current users.
3. **Step 3** adds subtasks (contains the riskiest migration; has a lower-risk fallback).
4. **Step 4** adds custom types (additive, lowest risk).

Steps 3 and 4 are independent of each other and can swap order. Do **not** start Step 2 before
Step 1's migration is proven, or Step 3/4 before Step 2 establishes the capability seam.

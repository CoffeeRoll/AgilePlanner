# Archive page — everything that left the board, and how to get it back

> **Status:** Implemented

**Status:** IMPLEMENTED (Aug 2026), all five phases. Deviations are recorded under "As built" at
the end.

Third in the browse-hub series (`Specs/SprintsPage.md`, `Specs/EpicsPage.md`, both shipped Aug 2026)
and it reuses their machinery. But the interesting problem here is not navigation — it is that the
app **promises recovery it cannot perform**.

## The problem

### The app says deleted work is recoverable. It isn't.

Two places in shipped UI tell a user their deleted card can be got back:

`ProjectSettingsPage.tsx` — the Deleted tasks setting:

> Archive (**recoverable**)

`CardEditorDialog.tsx` — the delete confirmation:

> …depending on the project's settings it is archived (**recoverable from the Archive page**) or
> removed permanently…

Neither is true. `RepositoryBase.DeleteAsync` sets `IsDeleted = true`; every one of the 18
`IsDeleted` filters in `CardRepository` then excludes the row; **no query anywhere ignores those
filters**, and there is no restore endpoint, service method, or UI. A soft-deleted card is
unreachable by every path the application has.

So in the default configuration (`ArchiveDeletedCards` resolves to **true**), deleting a card
tells the user it is recoverable and makes it permanently invisible. The only difference between
"archive" and "delete permanently" today is whether the row still occupies space. **This is the
first thing to fix, and it is a correctness fix, not a redesign.**

### The Archive shows completed sprints, and calls that the archive

`ArchivePage.tsx` (192 lines) renders `sprints.filter(status === Completed)`, each with its cards.
Its heading is literally "Completed sprints". Consequences:

- **Work closed outside a sprint never appears.** A card closed on the backlog, or in a project that
  never used sprints, is nowhere in the archive.
- **A project without sprints has no Archive at all** — the nav entry is gated on
  `features.sprints` (`AppLayout.tsx:464`). That project can still *delete* cards, and its settings
  page still says they are "recoverable from the Archive page", which for it does not exist.
- **Even sprint history is partial.** `SprintService.CompleteAsync` carries unfinished cards back to
  the backlog, so a completed sprint holds only what was done *at the moment it closed*. Work closed
  later, or closed and then re-planned, is not in that list.

### The rest is the same problem the other two pages had

- **No search, filter or sort.** One long page of every completed sprint, oldest to newest as the
  API returned them.
- **N+1 requests.** `ArchivedSprint` calls `useGetCardsBySprintQuery(sprint.id)` per sprint — the
  exact pattern removed from the Sprints page.
- **No dates, no attribution.** Nothing says who closed or deleted an item, or when. The audit trail
  built in `Specs/PluginDataAccess.md` §F records exactly that and nothing reads it.

## The shape

One route, three tabs — matching the tabbed System settings and avoiding a fourth nav entry for
something people visit rarely:

```
/projects/{id}/archive?tab=closed    Closed work   (default)
/projects/{id}/archive?tab=deleted   Deleted       (restorable)
/projects/{id}/archive?tab=sprints   Completed sprints
```

```mermaid
graph LR
    A["Archive<br/>closed · deleted · sprints"] -->|open| C["Card view<br/>/cards/{ref}"]
    A -->|restore| B["Backlog"]
    A -->|open sprint| S["Sprint detail<br/>/sprints/{id}"]
```

**No new detail route.** An archived item is a card, and cards already have `/cards/{ref}`; a
completed sprint already has `/sprints/{id}`. Same call as `Specs/EpicsPage.md`: this page is for
*finding* things, and hands off to the view that already exists.

**The tab lives in the query string**, so a link to the Deleted tab survives being pasted into chat —
the same reason `WorkItemBrowser` puts its filters there.

**Ungate the nav entry.** Archive stops depending on `features.sprints`: deleted work exists in every
project, and the Completed sprints tab simply doesn't render where sprints are off.

### Wireframe — Closed work (default tab)

```
Archive
Work that has left the board — and what can be brought back.
────────────────────────────────────────────────────────────────────────────
[ Closed work ]  [ Deleted (4) ]  [ Completed sprints ]

[ Search…            ] [Type ▾] [Assignee ▾] [Closed ▾] [Sort ▾]      [Reports →]

184 closed · 23 this month · 12 never in a sprint     ← clickable quick-filters
────────────────────────────────────────────────────────────────────────────
 TASK  AGP-142  Rotate signing keys      Sprint 27    5 pt  👤 alice   3 Mar
 BUG   AGP-151  Session drops            Sprint 27    3 pt  👤 bob     2 Mar
 TASK  AGP-98   Fix typo in footer       —            —     👤 alice   28 Feb   ← no sprint
 …
```

`Closed ▾` filters by when: **Any · This month · Last 3 months · This year**. Sort offers
**Closed date** (default, newest first) · Ref · Title · Points · Assignee.

The **"never in a sprint"** quick-filter is the direct answer to work that has been invisible: it is
where ad-hoc fixes, support tasks, and anything closed from the backlog have been accumulating
unseen.

### Wireframe — Deleted

```
[ Closed work ]  [ Deleted (4) ]  [ Completed sprints ]

[ Search…            ] [Type ▾] [Deleted by ▾] [Sort ▾]

4 deleted · 1 in the last week
⚠ This project deletes permanently — nothing reaches this tab.   ← only when opted out
────────────────────────────────────────────────────────────────────────────
 TASK  AGP-77   Old spike              deleted by alice · 3 days ago   [Restore]
 BUG   AGP-64   Duplicate report       deleted by bob   · 2 weeks ago  [Restore]
```

**Restore** returns the card to the backlog with its history intact — comments, links, ref number,
completion date. It is *not* the existing "clone to backlog", which mints a new card with a new ref
and drops everything else; clone stays available on the closed tab, where copying a finished item as
a template is the sensible act.

Restoring is edit-gated. Deleting *from* here (purging for real) is admin-gated and asks a second
time, because at that point it genuinely is unrecoverable.

**When the project opts out of archiving**, the tab renders the notice above rather than an empty
list — "nothing here" and "this project throws work away" should not look identical.

### Wireframe — Completed sprints

Today's content, with search and sort, and no per-sprint fetch:

```
 Sprint 27    Mar 3 – Mar 17    14 items   31/31 pts   [Open] [Report]
 Sprint 26    Feb 17 – Mar 3    12 items   28/34 pts   [Open] [Report]
```

Each row links to `/sprints/{id}` — which, since `Specs/SprintsPage.md`, is a real page with the
sprint's contents and its own filters. **This tab therefore stops listing cards entirely**; it is an
index into the sprint pages, not a duplicate of them.

## Backend

### Restore — the correctness fix

```
POST api/v1/cards/{id}/restore     → 200 CardDto · 404 · 409 if not deleted
```

- `ICardRepository.GetDeletedAsync(projectId)` and a by-id lookup that **ignore the soft-delete
  filter** (the first queries in the codebase that do — every other one must keep filtering, so this
  is deliberately two named methods rather than a flag threaded through).
- Restore clears `IsDeleted`, returns the card to the **backlog** (`SprintId`, `ColumnId`,
  `SwimlaneId` null), and leaves everything else — including `CompletedAt` — untouched.
- Why the backlog: the sprint it belonged to may be over, its column may not exist, and a card
  reappearing mid-board is a surprise. The backlog is the one place that is always valid. Sprint
  completion already carries work back there for the same reason.
- **Guard against a restored orphan.** If the card's epic or parent has since been deleted, clear the
  dead reference on restore rather than reviving a link to nothing.
- Restoring records an audit entry like any other mutation — it already will, via the universal
  trail.

### Archive listing

```
GET api/v1/cards/archive?projectId=&scope=closed|deleted
```

- `closed` → `CompletedAt != null`, not deleted, non-container, non-marker — the same
  `EpicWorkItems`-style predicate the epics roll-up uses, so "closed work" means the same thing
  across pages.
- `deleted` → `IsDeleted`, ignoring the filter.
- Both enriched with **who and when**, read from `AuditEntries` (`EntityName = "Card"`,
  `Action = Deleted`, newest per entity) in one batched lookup — the trail from
  `Specs/PluginDataAccess.md` §F, which nothing has read until now. Where no entry exists (rows
  predating the trail) the field is null and the UI says "deleted" without a name, rather than
  inventing one.

```csharp
/// <summary>Who removed or closed this, and when — from the audit trail. Null for rows that
/// predate it; the UI must not invent an actor.</summary>
public string? ArchivedByName { get; set; }
public DateTime? ArchivedAt { get; set; }
```

**Paging.** Unlike sprints and epics, this list has no natural ceiling — a five-year project has
thousands of closed cards. This endpoint takes `offset`/`limit` from the start, reusing the
`CardQuery` paging already built for advanced search.

## Confirming a direct close

### Why closing deserves a confirmation at all

Closing is not just a state change. `ApplyCompletion` stamps `CompletedAt`, which feeds sprint
burndown, velocity, the reports page, and epic completion roll-up. A mis-click moves numbers other
people read.

Worse, it is **not cleanly reversible**:

```csharp
card.CompletedAt = card.State == WorkflowState.ClosedName ? card.CompletedAt ?? DateTime.UtcNow : null;
```

Moving off Closed sets `CompletedAt` back to **null**. So close-by-accident → reopen → close-properly
gives the card a *new* completion date. If the card belonged to a sprint that has since completed,
that sprint's report changes retroactively, and the original date is gone. Nothing warns about this
today.

### Which paths get confirmed

| Path | Confirm? | Why |
| --- | --- | --- |
| **Board** — drag to a Closed-mapped column | **No** | The deliberate gesture the workflow is built around. Confirming the primary path trains people to dismiss dialogs. |
| **Card editor** — the State dropdown (`CardEditorDialog.tsx:660`) | **Yes** | One click in a select, adjacent to eight other fields, with no visual weight matching its effect. This is the "closing directly without using the board" case. |
| **Subtask checkbox** (`CardSubtasks.tsx:74`) | **No** | A purpose-built "tick when done" control; a dialog on every tick would make the feature unusable. Subtasks also carry no sprint, so no report moves. |
| **Plugin API** — `WorkItems.TransitionAsync` | **No** | Already gated by `workitems:transition` and fully audited (`Specs/PluginDataAccess.md`). A dialog is not available to a background caller anyway. |
| **Roll-up** — an epic auto-closing | **No** | Not a user action; it is the consequence of one already confirmed. |

### The setting

Follows `ArchiveDeletedCards` exactly — the nullable-inherit pattern already in `Project`,
`ProjectHierarchy`, and the settings UI, so there is nothing new to learn:

```csharp
/// <summary>Ask before closing a work item outside the board. null = inherit; default ON.</summary>
public bool? ConfirmDirectClose { get; set; }
```

- `ProjectHierarchy.ResolveConfirmDirectClose` walks the parent chain identically.
- `ProjectDto` carries the raw value plus `EffectiveConfirmDirectClose`.
- Settings → General, next to Deleted tasks: **Inherit · Ask before closing · Close without asking**.
- **Default ON.** The people who find it annoying are the ones who will find the setting.

### What the dialog says

A confirmation that only says "Are you sure?" adds a click and no information. This one explains what
is about to happen, which is the part nobody can currently see:

```
Close AGP-142?
"Rotate signing keys" will be marked complete today (7 Mar).

  · It counts toward Sprint 27's burndown.
  · Its epic AGP-12 has 1 other open item.        ← only when in an epic

                                    [Cancel]  [Close task]
```

Each line appears only when it applies, and each is already computable client-side.

**Reopening warns too, and this matters more.** Moving a card *out* of Closed discards its completion
date. When one exists:

> AGP-142 was completed on 3 Mar. Reopening clears that date — if it is closed again later, it will
> count on the new date instead. Sprint 27's report will change.

This is not gated on the setting: it is a data-loss warning, not a speed bump.

## Frontend: files

| File | Role |
| --- | --- |
| `pages/ArchivePage.tsx` | **rewritten** — tabbed browse hub |
| `components/ArchiveClosedTab.tsx` | new — closed work list |
| `components/ArchiveDeletedTab.tsx` | new — deleted list + restore |
| `components/ArchiveSprintsTab.tsx` | new — completed sprint index |
| `archiveBrowse.ts` + `.test.ts` | new — pure filter/sort incl. the date buckets |
| `components/ConfirmCloseDialog.tsx` | new — close and reopen confirmations |
| `components/ArchivedCardDialog.tsx` | **deleted** — superseded by `/cards/{ref}` |
| `AppLayout.tsx` | ungate the Archive nav entry |
| `ProjectSettingsPage.tsx` | the Ask-before-closing setting |

Reused, not rebuilt: `WorkItemBrowser`'s row rendering, `CardTypeChip`, `CardMarkers`, `UserAvatar`,
`useCloneCard`, `format.timeAgo`, and the `defaultDescending` sort convention.

## Phasing (each shippable)

1. **Restore.** `GET cards/archive?scope=deleted`, `POST cards/{id}/restore`, the ignore-filter repo
   methods, tests. **Ships the promise the UI already makes** — do this first even if nothing else
   lands.
2. **Tabbed hub.** Rewrite the page with the three tabs, search/filter/sort, no per-sprint fetch,
   nav ungated.
3. **Closed work beyond sprints.** `scope=closed` with the never-in-a-sprint filter.
4. **Attribution.** Who/when from the audit trail, batched.
5. **Close confirmation.** The setting, the dialog, and the reopen warning.

Phase 1 is a bug fix wearing a feature's clothes. Phase 5 is independent of 1–4 and could go first if
an accidental close is hurting more than an unrecoverable delete.

## Open questions

**Decided: they accumulate forever.** No purge, no retention policy, no timer. A recoverable delete
  stays recoverable — which is the whole point of the promise this spec exists to make good on, and a
  policy that quietly un-makes it after N days would be worse than not having archived at all. Rows
  are small and nothing walks them. A retention feature is a later, deliberate decision; when it
  comes it must say plainly in the settings UI that it converts recoverable deletes into permanent
  ones on a schedule.
- **Should closed *epics* appear here?** The Epics page hides closed epics by default and can show
  them; listing them here as well would be two homes for one thing. This spec says no, and the
  Closed tab excludes containers — but someone looking for "the epic we finished last quarter" may
  well come here first.
- **Restore when the ref has been reused?** It cannot be — `GetMaxNumberAsync` counts soft-deleted
  rows precisely so numbers are never reissued. Worth a test pinning that, since restore is the first
  feature that would notice if it changed.
- **Does the Deleted tab need to be member-only beyond edit rights?** A public project's read-only
  viewers can currently see every card; deleted ones arguably read as "things we decided against".
  This spec treats them as ordinary project data, visible to anyone who can see the project. Cheap to
  narrow later; awkward to widen.

## Out of scope

- Undoing a *sprint completion*, or un-completing a sprint.
- Restoring deleted projects, boards, sprints, or requirements — cards only, for now. The same
  pattern would extend, and the audit trail already records all of them.
- An audit-log viewer. The trail is read here for attribution only; a full "everything that happened"
  view is its own page and is still listed as outstanding in `Specs/PluginDataAccess.md`.
- Bulk restore.

## As built

**Phase 1 shipped the promise.** `GetDeletedByProjectAsync` / `GetDeletedByIdAsync` are the only
queries in `CardRepository` that do not filter `IsDeleted` — two named methods rather than an
`includeDeleted` flag, because a flag is a thing someone eventually passes `true` to by accident.
`POST cards/{id}/restore` returns the card to the backlog, clears references to containers deleted
while it was away, and leaves `CompletedAt` alone: restore undoes the deletion, not the work.

The restore gate needed its own project lookup (`GetDeletedProjectIdAsync`). `CanEditCard` resolves
the project through the ordinary card query, which filters soft-deleted rows — so it returned null
for every deleted card and would have refused every restore.

**Attribution reuses the audit trail** through a deliberately narrow `AuditReader.LatestAsync`: one
batched "who last did X to these records?" rather than a general audit-query surface. Most-recent
wins is resolved in memory, since a card can be deleted, restored and deleted again.

### Deviations from the draft

| Drafted | Built | Why |
| --- | --- | --- |
| `ArchiveClosedTab` / `ArchiveDeletedTab` / `ArchiveSprintsTab` files | One `ArchivePage.tsx` with a shared `ArchiveList` | The two card tabs ask the same questions of the same shape; three files would have been three copies of one toolbar |
| Delete `ArchivedCardDialog.tsx` | **Kept** | The Reports page uses it too. Removing it was a mistake caught by the compiler |
| Paging from the start | Not built | The endpoint returns the project's archive whole, and the client filters. Worth revisiting for a project with thousands of closed cards — noted rather than pre-solved |
| Close dialog names the epic's open-sibling count | Names the epic only | Knowing whether this is the LAST open item means fetching the whole project to draw a dialog. "It rolls up to X, which closes once all its work is done" is the honest, cheap half |
| Confirmation fires on the State dropdown | Fires on **Save** | Until save, nothing has happened — the dropdown is local editing. Confirming a change the user has not committed would be a nag |

### Decided during implementation

**Deleted cards accumulate forever.** No purge, no retention timer — see the Open questions above.
The recoverable delete stays recoverable.

**The Deleted tab's cards are fetched once**, by the page, for the tab badge; the tab receives them
as a prop. Fetching the same short list twice to avoid passing it down would be a strange trade.

**The nav entry is ungated.** It was gated on `features.sprints`, so a project without sprints had no
Archive at all — while its settings page promised deleted cards were recoverable from it.

# Epics page — browse hub + per-epic route

> **Status:** Implemented

**Status:** IMPLEMENTED (Aug 2026), all five phases. What the draft left open is answered under
"Decisions taken during implementation" at the end.

Companion to `Specs/SprintsPage.md`. Same problem, same shape, and they share `workItemBrowse.ts` —
read both, ship them as one pattern. Where sprints slice work by *time*, epics slice it by *theme*;
everything below that difference is deliberately identical.

## The problem

`/projects/{id}/epics` (`EpicsPage.tsx`, 323 lines) is a **master–detail view**: every epic in a
fixed 320px list on the left, the selected epic's progress and children on the right. Three problems,
one of which is a correctness bug rather than an ergonomics one.

### Finding an epic

- **No search, no filter, no sort.** The list is every epic, in whatever order the project's cards
  came back. Epics are long-lived — a two-year project accumulates dozens, most of them finished —
  and there is no way to ask "which are still open?", "which are overdue?", or "which have no work
  in them?". Each of those requires clicking every epic and reading its progress bar.
- **No URL for an epic.** Selection is `useState`, so an epic cannot be bookmarked or shared —
  despite `AGP-12` being a linkable reference-graph node everywhere else in the app.
- **Epic state is invisible in the list.** An epic has a workflow state and start/due dates; the row
  shows only ref, title, and a progress bar. Whether an epic is closed, or three weeks overdue, is
  not on screen until you select it.

### Custom container types are missing entirely

```ts
const epics = cards.filter((c) => c.type === CardType.Epic);
```

This gates on the **built-in enum value**, which is precisely what the card-types work removed
everywhere else. `Specs/CardTypes.md` shipped capability flags for this reason, and `CardDto` already
carries `canContainChildren` — the comment on it in `CardDto` even says *"Gate behavior on these, not
on the numeric Type — so custom types behave right."*

A project that defines a custom container type ("Initiative", "Theme", "Workstream") gets cards that
hold children, roll up completion, and appear on the timeline — but **do not appear on this page at
all**. The feature is shipped and this page silently ignores it.

### Cost

- **The page downloads the entire project to render a sidebar.** `useGetProjectCardsQuery(projectId)`
  pulls every card in the project so the component can client-side filter out the ~2% that are epics.
- **Children are recomputed per epic, per render, unmemoized:**

  ```ts
  const childrenOf = (epicId: number) => cards.filter((c) => c.epicId === epicId);
  ```

  Called once per list row and once for the detail. That is `O(epics × cards)` on every render —
  30 epics over 800 cards is 24,000 comparisons per keystroke-triggered re-render, on data that
  didn't change.

**Requirements and test plans had the same finding problem and were redesigned** (`Specs/Requirements.md`,
`Specs/TestPlans.md`). Epics should follow it, with the same containers-not-documents caveat that
`Specs/SprintsPage.md` records.

## The shape

```
/projects/{id}/epics             Browse hub  (search / filter / sort, cards ⇄ table)
/projects/{id}/epics/{epicId}    Epic        (one epic, full width, own URL)
```

```mermaid
graph LR
    B["Epics browse<br/>cards ⇄ table"] -->|open| E["Epic detail<br/>/epics/{id}"]
    E -->|← Epics| B
    E -->|edit epic| C["Card editor<br/>(epics are cards)"]
    B -.->|New epic| P["Planning page<br/>(creation stays there)"]
```

**Creation stays on the planning page**, for the same reason as sprints: epics are created while
planning work into them, and a second entry point is a second thing to keep consistent.

**An epic's route opens a work list, not an editor.** An epic *is* a card, and cards already have an
editor (`CardEditorDialog`, and `/cards/{id}` for the full view). This page is for reviewing what is
*inside* an epic; editing the epic itself defers to the card editor that already exists. Duplicating
it here would create a second place to change a title.

### Wireframe — browse (cards)

```
Epics
Themes of work. Create epics and assign work to them on the planning page.
────────────────────────────────────────────────────────────────────────────
[ Search epics…            ] [Status ▾] [Contents ▾] [Sort ▾]   [▤][▦]  [Plan work →]

18 epics · 6 open · 2 overdue · 3 empty                     ← clickable quick-filters
────────────────────────────────────────────────────────────────────────────
┌──────────────────────────┐ ┌──────────────────────────┐ ┌──────────────────────────┐
│ ▉ AGP-12      In Progress│ │ ▉ AGP-31      In Progress│ │ ▉ AGP-4          Closed  │
│ Authentication           │ │ Reporting                │ │ Onboarding               │
│ Mar 1 – Apr 15 · 2w left │ │ Feb 1 – Mar 1 · overdue  │ │ Jan 3 – Feb 20           │
│ ████████░░░░░  22/34 pts │ │ ███░░░░░░░░░░   6/40 pts │ │ ██████████████ 18/18 pts │
│ 14 items · 👤👤👤        │ │ 21 items · 👤👤          │ │ 9 items                  │
└──────────────────────────┘ └──────────────────────────┘ └──────────────────────────┘
```

The coloured bar on each card is the epic's own colour — already set in the card editor, already used
on the board and timeline, currently shown here only as a chip background.

### Wireframe — browse (table)

```
Ref      Epic              Status        Dates             Items  Progress        Due
─────────────────────────────────────────────────────────────────────────────────────
AGP-12   Authentication    In Progress   Mar 1 – Apr 15    14     ████████░ 65%   in 2w
AGP-31   Reporting         In Progress   Feb 1 – Mar 1     21     ███░░░░░░ 15%   overdue
AGP-4    Onboarding        Closed        Jan 3 – Feb 20     9     █████████ 100%  —
```

### Wireframe — epic detail

```
← Epics
▉ AGP-12  Authentication  [In Progress]                          [Open card ↗]
Mar 1 – Apr 15 · 2 weeks left · 14 items

Single sign-on across the suite, including session handling and key rotation.

████████████░░░░░░░  22/34 pts done (65%)
[3 New] [4 In Progress] [7 Closed]        ← clickable, filters the list below
                                                                          👤👤👤
────────────────────────────────────────────────────────────────────────────
Work in this epic (14)
[ Search…        ] [State ▾] [Assignee ▾] [Type ▾]  [Group: Sprint ▾]  [Sort ▾]
────────────────────────────────────────────────────────────────────────────
▸ Sprint 27 (6)
   TASK  AGP-142  Rotate signing keys          In Progress   5 pt   👤 alice
   BUG   AGP-151  Session drops on refresh     New           3 pt   👤 bob
▸ Backlog (8)
   …
```

`Group by` offers **None · State · Assignee · Sprint**. Grouping by sprint is the mirror of the
Sprints page's group-by-epic: the same two axes, approached from either side.

## Browse: find / filter / sort

| Control | Values | Notes |
| --- | --- | --- |
| **Search** | free text | matches `ref + title + description` |
| **Status** | **Open** (default) · Any · each workflow state | "Open" is every non-closed state — the accumulating-history fix, as with completed sprints |
| **Contents** | Any · Has open work · **Empty** | see below |
| **Sort** | Due date (default) · Ref · Title · Progress · Items · Recently updated | text ascends by default, others descend (`defaultDescending`) |
| **View** | Cards ⇄ Table | persisted in `localStorage` under `epics.view` |

**Health strip**, each entry a clickable quick-filter:

```
18 epics · 6 open · 2 overdue · 3 empty
```

- **open** → status = open
- **overdue** → `dueDate` in the past and the epic is not closed
- **empty** → contents = empty

**"Empty" is the one genuinely new signal.** An epic with no work in it is either a planning stub
someone forgot, or a theme that has quietly finished — and today you cannot find either without
opening every epic. It is cheap (`itemCount === 0`) and it answers a real question, which is the same
justification `Specs/Requirements.md` used for its coverage filter.

**Which cards count as epics.** The filter becomes `canContainChildren && !timelineMarker`, not
`type === CardType.Epic`:

- `canContainChildren` picks up custom container types, which is the bug above.
- `!timelineMarker` excludes Milestones, which can hold children but are single-date markers with
  their own lane on the timeline — they are not themes of work.
- ProgramEpics are excluded because they live in the *parent program*, not this project; the project
  card list never contains them. `Specs/Programs.md` owns that view.

## The "no epic" bucket

The browse hub gains one pseudo-row, pinned last and visually distinct:

```
┌──────────────────────────┐
│ ⌀ No epic                │
│ Work not assigned to any │
│ ░░░░░░░░  12/86 pts      │
│ 41 items                 │
└──────────────────────────┘
```

It opens `/epics/none`, a detail page with the same filterable list. This is the direct answer to
*"difficult to find what you need"*: work that belongs to no theme is currently invisible on this
page, and it is exactly the work that goes missing. It is a read-only view — assigning an epic is
the planning page's job, and the card editor's.

## Epic detail: filter / group / sort

Shares `workItemBrowse.ts` with the sprint detail — same controls, same URL query state:

| Control | Values |
| --- | --- |
| **Search** | matches `ref + title` |
| **State** | Any · each workflow state present |
| **Assignee** | Any · Unassigned · each person with work in the epic |
| **Type** | Any · each card type present (from the catalog, so custom types work) |
| **Group by** | None · State · Assignee · **Sprint** |
| **Sort** | Rank/order (default) · Ref · Title · State · Points · Assignee |

## Backend: a dedicated epics endpoint

The current page pulls every card in the project to find the epics. Rather than enrich `CardDto`
globally — most cards are not containers and would carry dead fields — add one endpoint:

```
GET api/v1/projects/{projectId}/epics
```

Returns the project's container cards as `CardDto`, with three fields enriched **on this response
only**, mirroring `RequirementDto.LinkCount`:

```csharp
/// <summary>Work items inside this container. Enriched by the epics endpoint only.</summary>
public int ItemCount { get; set; }

/// <summary>Story points inside it, and how many are complete — the progress bar's two numbers,
/// so a browse list never has to fetch a container's children to draw one.</summary>
public int TotalPoints { get; set; }
public int DonePoints { get; set; }
```

- One grouped query over cards (`GROUP BY EpicId`), not a call per epic — the batched pattern used
  for pipeline job refs and requirement link counts.
- The **"no epic" bucket comes from the same query** (the `EpicId IS NULL` group), so it costs
  nothing extra and cannot disagree with the epic rows.
- Container-ness is resolved through `ICardTypeCatalog`, so custom types are included by
  construction rather than by remembering to.

The detail page fetches its children with the existing card query filtered by epic, and computes from
real cards — the enrichment exists to keep the *list* cheap, not to be the source of truth twice.

**No other backend changes.** Card types, roll-up completion, and the planning flows are unchanged.

## Frontend: files

| File | Role |
| --- | --- |
| `pages/EpicsPage.tsx` | **rewritten** as the browse hub |
| `pages/EpicDetailPage.tsx` | **new** — route shell: back, load, error, "no epic" mode |
| `components/EpicContents.tsx` | **new** — the filterable work list (thin wrapper over the shared one) |
| `epicBrowse.ts` | **new** — pure `filterSortEpics()` + `defaultDescending()` |
| `epicBrowse.test.ts` | **new** — unit tests for filter/sort, including overdue and empty |
| `workItemBrowse.ts` | **shared with Sprints** — `filterSortWorkItems()` + `groupWorkItems()` |
| `App.tsx` | add the `/epics/:epicId` route (lazy, and `none` as a reserved id) |
| `store/api.ts` | add `getProjectEpics(projectId)` |

Reused rather than copied: `CardTypeChip`, `CardMarkers`, `UserAvatar`, `MeasureToggle`,
`useCardFlagMenu`, `CardEditorDialog`, `canEditProject`, `format.ts`.

## Behaviour details worth pinning

- **Progress uses the same measure toggle** (points ⇄ tasks) as sprints, persisted with the view.
- **Colour is the epic's own**, used consistently as the card accent, the ref chip, and the group
  header — matching the board and timeline.
- **Overdue is a derived signal, never stored**: `dueDate < today && !closed`. It must agree with the
  timeline's behind-schedule indicator, which already computes something similar — see *Open questions*.
- **An empty filtered result says which filter emptied it**, with a one-click reset.
- **Deep links survive a filter that would hide the target**, including `/epics/none`.
- **`/epics/{id}` for a non-container card** (someone edited the URL, or the card's type changed)
  redirects to the card view rather than rendering an epic page around a task.

## Phasing (each shippable)

1. **Backend endpoint.** `GET projects/{id}/epics` with the three enriched fields and the null-epic
   group, container-ness via the catalog, one grouped query, with tests. Fixes the custom-type gap at
   the source.
2. **Browse hub.** Rewrite `EpicsPage` as search/filter/sort over the endpoint, cards view, health
   strip, open-only by default. Stops downloading the whole project.
3. **Table view + view toggle.**
4. **Epic route.** `/epics/{id}` with the detail extracted from today's page, plus `/epics/none`.
5. **Filterable contents.** `workItemBrowse.ts` (shared with sprints, whichever spec lands it first),
   group-by, clickable state chips, URL query state.

## Open questions

- **Do subtasks count toward an epic's roll-up?** Today's `childrenOf` matches `epicId` only. If a
  subtask (`parentId` → a task) does not inherit its parent's `epicId`, its points are invisible in
  the epic's progress — the bar would read lower than reality. I did not confirm which way the
  create path sets this. **Phase 1 must establish the answer and encode it deliberately**, because
  the grouped query has to decide, and a progress bar that silently under-counts is worse than one
  that excludes subtasks on purpose and says so.
- **Should Milestones get their own view here?** This spec excludes them as timeline markers, but
  they can hold children and a project with many of them has nowhere to browse them except the
  timeline. Possibly a third tab rather than a third page — wants a look at how milestones are
  actually used.
- **Does "overdue" belong in shared code?** `TimelinePage` already derives behind-schedule state.
  Two definitions of "late" that disagree would be worse than either alone. Check before writing a
  second one.

## Out of scope

- Creating, deleting, or re-parenting epics — planning page and the card editor.
- Program epics and cross-project rollups — `Specs/Programs.md`.
- Editing the epic itself here — the card editor owns that.
- Burnup/velocity per epic — Reports.

## Decisions taken during implementation

**Do subtasks count toward an epic's roll-up? No — and neither is their absence silent.** The draft
required this be settled rather than guessed, so: `CardSubtasks.tsx` creates a subtask with a parent
and nothing else — no `epicId`, no `sprintId` — and `ValidateParentAsync` does not inherit either
from the parent. So a subtask has no epic of its own.

Counting them as work would have put **every subtask in the project into the "no epic" bucket**,
reporting work as homeless when it in fact belongs to its parent — and where the parent carries the
estimate (the normal case), double-counting its own breakdown against it. The roll-up therefore
counts **direct members only**: `ParentId == null`, non-container, non-marker. A subtask rolls up to
its parent's completion, which `RollUpParentCompletionAsync` already handles, and the parent is what
sits in the epic.

This changes no numbers — it is the behaviour that was already there — but it is now a rule with a
test (`ContainerRollupTests.Subtasks_are_not_counted_anywhere`) rather than an accident of a filter.

**"Overdue" shares one definition.** `isOverdueOn()` in `src/overdue.ts` is now the only
implementation in the client; the timeline's `isOverdue()` delegates to it. Mirrors
`ProgramPlanning.IsOverdue` server-side. An epic whose work is all done is not late even if nobody
clicked close — the timeline's existing rule, now applied here too.

**Milestones did not get a view here.** Excluded as timeline markers, as the draft proposed. The
question of where to browse them is still open, and still belongs with whoever uses them.

**Container-ness is `canContainChildren && !timelineMarker`, resolved server-side** through
`ICardTypeCatalog`, so custom container types appear by construction. The rollup query reads the
capability flags directly rather than the enum.

### As built

| File | What |
| --- | --- |
| `pages/EpicsPage.tsx` | rewritten as the browse hub |
| `pages/EpicDetailPage.tsx` | new — `/epics/{id}` and `/epics/none` |
| `epicBrowse.ts` + `.test.ts` | new — filter/sort/overdue/health, 15 tests |
| `overdue.ts` | new — the single definition of "late" |
| `GET cards/epics` | new — containers + roll-ups + the no-epic bucket |
| `GET cards/epics/items` | new — one epic's work, or the no-epic bucket |
| `ICardRepository.GetEpicRollupsAsync` | new — one grouped query; key `0` is the no-epic bucket |

`EpicWorkItems()` is the **shared predicate** behind both the roll-up and the item listing — a count
and a list built from different rules is a page that says "14 items" above twelve rows.

The draft proposed `components/EpicContents.tsx`; as with sprints it earned nothing over using
`WorkItemBrowser` directly.

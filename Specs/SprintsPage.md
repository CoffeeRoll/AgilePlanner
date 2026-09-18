# Sprints page — browse hub + per-sprint route

> **Status:** Implemented

**Status:** IMPLEMENTED (Aug 2026), all five phases. What the draft left open is answered under
"Decisions taken during implementation" at the end.

Companion to `Specs/EpicsPage.md`, which has the same problem in the same shape. Read both together:
they share helpers and should ship as one pattern, not two dialects.

## The problem

`/projects/{id}/sprints` (`SprintsPage.tsx`, 440 lines) is a **master–detail view**: a fixed 320px
sprint list on the left, the selected sprint's progress and contents on the right. It works for the
three sprints a new project has and degrades from there.

### Finding a sprint

- **No search, no filter, no sort.** The list is every sprint the project has ever had, forever.
  After a year of two-week sprints that is 26 rows, growing, with completed ones outnumbering live
  ones ~25:1 — and no way to say "just show me what's running" or "find the sprint where we did the
  auth work".
- **The ordering doesn't do what it says.** The comment reads *"Active first, then planned, then
  completed (newest completion first)"*, but the comparator only ranks the three buckets:

  ```ts
  const rank = (s: SprintDto) => (s.isActive ? 0 : s.status === SprintStatus.Completed ? 2 : 1);
  return rank(a) - rank(b);
  ```

  There is no secondary sort. Because `Array.sort` is stable, within each bucket you get whatever
  order the API returned — `OrderByDescending(IsActive).ThenByDescending(StartDate)` — so completed
  sprints are ordered by *start* date, not completion. Dateless sprints (which the app allows) have
  no defined position at all. Nobody has noticed because nobody scrolls that far.

### Finding work *inside* a sprint

- **The contents are an unstructured dump.** Every card in the sprint, in API order, one flat list.
  A 40-item sprint is a wall of rows with no search, no grouping, no filter by state or assignee.
  The one question this page exists to answer — *"what's left, and who has it?"* — requires reading
  every row.
- **The state chips above are counts, not controls.** `3 New · 8 In Progress · 12 Closed` is
  rendered as static chips. They are the obvious filter affordance and they do nothing.

### Cost and correctness

- **N+1 requests to draw progress bars.** `SprintListItem` calls `useGetCardsBySprintQuery(sprint.id)`
  *per row*, and `SprintDetail` fetches the selected sprint's cards again. Opening a project with 26
  sprints issues **27 requests** and pulls every card of every sprint the project has ever run — to
  render 26 progress bars. This is the single biggest reason the page feels slow, and it gets worse
  every sprint.
- **No URL for a sprint.** Selection is `useState`. You cannot bookmark a sprint, share one in chat,
  or link to it from a report — despite every card in it having a linkable ref.

**Requirements and test plans had this same shape and were redesigned** (`Specs/Requirements.md`,
`Specs/TestPlans.md`, both shipped Aug 2026) into a browse hub plus per-document routes. Sprints
should follow it, with one deliberate difference noted below.

## The shape

```
/projects/{id}/sprints              Browse hub  (search / filter / sort, cards ⇄ table)
/projects/{id}/sprints/{sprintId}   Sprint      (one sprint, full width, own URL)
```

```mermaid
graph LR
    B["Sprints browse<br/>cards ⇄ table"] -->|open| S["Sprint detail<br/>/sprints/{id}"]
    S -->|← Sprints| B
    S -->|Report| R["Reports<br/>burndown"]
    B -.->|New sprint| P["Planning page<br/>(creation stays there)"]
```

**Creation stays on the planning page.** Sprints are created while planning work into them; a "New
sprint" button here would be a second, worse entry point to the same flow. The browse hub links to
planning rather than duplicating it — same call the current page already makes.

### The one deliberate difference from requirements/test plans

A requirement *is* a document, so its route opens an **editor**. A sprint is a **container of work**,
so its route opens a **filterable work list**. The browse layer is identical; the detail layer is
not, and pretending otherwise would produce a worse page. Concretely: the sprint detail gets the
same search/filter/sort controls as the browse hub, applied to its contents.

### Wireframe — browse (cards)

```
Sprints
Time-boxed batches of work. Create sprints and plan work into them on the planning page.
────────────────────────────────────────────────────────────────────────────
[ Search sprints…          ] [Status ▾] [Sort ▾]            [▤][▦]  [Plan work →]

26 sprints · 1 active · 2 planned · 4 ending this month     ← clickable quick-filters
────────────────────────────────────────────────────────────────────────────
┌──────────────────────────┐ ┌──────────────────────────┐ ┌──────────────────────────┐
│ Sprint 27      [Active]  │ │ Sprint 28     [Planned]  │ │ Sprint 26   [Completed]  │
│ Mar 3 – Mar 17 · 4 left  │ │ Mar 17 – Mar 31          │ │ Feb 17 – Mar 3           │
│ Harden the auth flow     │ │ —                        │ │ Search + filters         │
│ ████████░░░░░  22/34 pts │ │ ░░░░░░░░░░░░░  0/18 pts  │ │ ██████████████ 31/31 pts │
│ 14 items · 👤👤👤        │ │ 9 items                  │ │ 12 items · 👤👤          │
└──────────────────────────┘ └──────────────────────────┘ └──────────────────────────┘
```

**Completed sprints are hidden by default.** The status filter starts at *Active & planned*, with
the count of hidden ones shown next to it (`26 sprints · showing 3`). This is the single change that
makes the page usable at year two, and it is safe because completed sprints are history — reached
deliberately, via the filter or a link, not by scrolling past them to find today's work.

### Wireframe — browse (table)

```
Ref  Sprint      Status     Dates              Items  Progress        Goal
──────────────────────────────────────────────────────────────────────────────────
     Sprint 27   Active     Mar 3 – Mar 17     14     ████████░ 65%   Harden the auth flow
     Sprint 28   Planned    Mar 17 – Mar 31     9     ░░░░░░░░░  0%   —
     Sprint 26   Completed  Feb 17 – Mar 3     12     █████████ 100%  Search + filters
```

### Wireframe — sprint detail

```
← Sprints
Sprint 27  [Active]  ends in 4 days                    [Edit] [Complete] [Report]
Mar 3 – Mar 17 · 14 items
Harden the auth flow

████████████░░░░░░░  22/34 pts done (65%)
[3 New] [4 In Progress] [7 Closed]        ← now CLICKABLE, filters the list below
                                                                          👤👤👤
────────────────────────────────────────────────────────────────────────────
Contents (14)
[ Search…        ] [State ▾] [Assignee ▾] [Type ▾]  [Group: None ▾]  [Sort ▾]
────────────────────────────────────────────────────────────────────────────
 TASK  AGP-142  Rotate signing keys           In Progress   5 pt   👤 alice
 BUG   AGP-151  Session drops on refresh      New           3 pt   👤 bob
 …
```

`Group by` offers **None · State · Assignee · Epic**. Grouping by state gives the board's answer in
list form; by assignee answers "who has what"; by epic answers "what is this sprint actually moving
forward" — the question the Epics page asks from the other direction.

## Browse: find / filter / sort

Direct analogues of `testPlanBrowse.ts` / `requirementBrowse.ts`, adapted to what a sprint has:

| Control | Values | Notes |
| --- | --- | --- |
| **Search** | free text | matches `name + goal` |
| **Status** | **Active & planned** (default) · Any · Active · Planned · Completed | the default is the fix for the accumulating-history problem |
| **Sort** | Start date (default, desc) · Name · Progress · Items · End date | text ascends by default, others descend (`defaultDescending`) |
| **View** | Cards ⇄ Table | persisted in `localStorage` under `sprints.view` |

**Health strip**, each entry a clickable quick-filter:

```
26 sprints · 1 active · 2 planned · 4 ending this month
```

- **active** → status = active
- **planned** → status = planned
- **ending this month** → sprints whose `endDate` falls in the current month, any status. Answers
  "what is about to land", which is the planning question this page is closest to.

**Ordering must be explicit, including for dateless sprints.** The comparator sorts by the chosen
key with a stable tiebreak on `id`, and sprints missing the sort's date field sort **last** in both
directions — never interleaved, never provider-dependent. This is the defect from *The problem*
fixed properly rather than by accident.

## Sprint detail: filter / group / sort

The same pure-function treatment, over `CardDto[]`:

| Control | Values |
| --- | --- |
| **Search** | matches `ref + title` |
| **State** | Any · each workflow state present in the sprint |
| **Assignee** | Any · Unassigned · each person with work in the sprint |
| **Type** | Any · each card type present (from the card-type catalog, so custom types work) |
| **Group by** | None · State · Assignee · Epic |
| **Sort** | Rank/order (default) · Ref · Title · State · Points · Assignee |

Filters live in the **URL query string**, not component state — so a filtered view is linkable
(`/sprints/27?state=In+Progress&assignee=alice`). This is the cheap half of "nothing is linkable";
the route itself is the other half.

## Backend: batched sprint stats

The N+1 is the one change that needs the API. `SprintDto` gains three computed fields, enriched on
**list responses only** — mirroring `TestPlanDto`'s `stepCount`/`runCount`/`lastRunStatus` and
`RequirementDto`'s `LinkCount`:

```csharp
/// <summary>How many work items are in the sprint. Enriched on LIST responses only.</summary>
public int ItemCount { get; set; }

/// <summary>Story points in the sprint, and how many are complete — the progress bar's two
/// numbers, so the browse list never has to fetch a sprint's cards to draw one.</summary>
public int TotalPoints { get; set; }
public int DonePoints { get; set; }
```

- Computed in `SprintService.GetByProjectAsync` from **one grouped query** over cards
  (`GROUP BY SprintId`), not a per-sprint call. The batched-lookup pattern already exists for
  pipeline job refs and requirement link counts — follow it.
- `TotalPoints` keeps the existing `committedPoints || live sum` rule from `sprintTotal()` so
  completed sprints still report their captured scope. That logic moves server-side for the list and
  stays in `reports.ts` for the detail; **both must agree** — see *Open questions*.
- Single-sprint GET does **not** need them: the detail page fetches the sprint's cards anyway, and
  computing from the real cards keeps the detail exact.

**No other backend changes.** Routes, lifecycle (activate/complete), scope events, and permissions
are all unchanged.

## Frontend: files

Mirrors the requirements/test-plans layout so all four are diffable side by side:

| File | Role |
| --- | --- |
| `pages/SprintsPage.tsx` | **rewritten** as the browse hub |
| `pages/SprintDetailPage.tsx` | **new** — route shell: back, load, error, lifecycle actions |
| `components/SprintContents.tsx` | **new** — the filterable work list, extracted from today's detail |
| `sprintBrowse.ts` | **new** — pure `filterSortSprints()` + `defaultDescending()` |
| `sprintBrowse.test.ts` | **new** — unit tests for filter/sort, including the dateless case |
| `workItemBrowse.ts` | **new, shared with Epics** — `filterSortWorkItems()` + `groupWorkItems()` |
| `workItemBrowse.test.ts` | **new** — unit tests for the shared work-item filtering |
| `App.tsx` | add the `/sprints/:sprintId` route (lazy, like the others) |
| `store/api.ts` | add `getSprint(id)` single-fetch query if absent |

`workItemBrowse.ts` is the piece both this spec and `Specs/EpicsPage.md` depend on — a sprint's
contents and an epic's children are the same list of `CardDto` asking the same questions. Writing it
twice is how the two pages drift apart.

Reused rather than copied: `CardTypeChip`, `CardMarkers`, `UserAvatar`, `MeasureToggle`,
`useCardFlagMenu`, `CardEditorDialog`, `canEditProject`, `timeAgo`/`snippet` from `format.ts`.

## Behaviour details worth pinning

- **The measure toggle (points ⇄ tasks) stays** and applies to both the browse progress bars and the
  detail. It is persisted alongside the view preference.
- **Lifecycle actions keep their current rules**: Edit is admin-only, Activate/Complete need edit
  rights, activation without dates still opens the editor prefilled rather than failing.
- **Completing a sprint navigates back to browse**, since the completed sprint drops out of the
  default filter. Landing on a now-hidden detail page is fine — direct links to completed sprints
  must keep working — but the post-action redirect should not strand the user on it.
- **An empty filtered result says which filter emptied it**, with a one-click reset. "No sprints" is
  a lie when the truth is "no *completed* sprints named 'auth'".
- **Deep links survive a filter that would hide the target.** `/sprints/26` opens sprint 26 whatever
  the browse filter says; the filter governs the list, not the route.

## Phasing (each shippable)

1. **Backend enrichment.** `ItemCount` / `TotalPoints` / `DonePoints` on the list response, one
   grouped query, with tests. Nothing in the UI changes yet — but the N+1 is now *fixable*.
2. **Browse hub.** Rewrite `SprintsPage` as search/filter/sort over the enriched list, cards view,
   health strip, completed hidden by default. Delete the per-row card fetches.
3. **Table view + view toggle.** Persisted preference, same as requirements.
4. **Sprint route.** `/sprints/{id}` with the detail extracted from today's page; browse links to it.
5. **Filterable contents.** `workItemBrowse.ts`, the group-by control, clickable state chips, URL
   query state.

Phase 1 alone removes 26 of the 27 requests. Phase 2 alone makes the page usable. Neither needs the
others to ship.

## Open questions

- **Where does the points total live?** Phase 1 puts `committedPoints || live sum` on the server for
  the list while `reports.ts` keeps it for the detail and the burndown. Two implementations of one
  rule is exactly the drift this repo has been removing elsewhere. Options: (a) accept it, documented,
  because the detail needs card-level data anyway; (b) have the detail use the enriched fields and
  keep `reports.ts` only for burndown series. **(b) is probably right** — it needs a look at what the
  reports page actually depends on.
- **Should "ending this month" be "ending this sprint cycle"?** Calendar months are a poor fit for
  two-week sprints. A simpler alternative: "ending within 14 days". Wants a real opinion from someone
  running sprints.
- **Does the browse hub need pagination?** Requirements and test plans do not. 26 rows/year is fine
  for years; a project running weekly sprints for five years is not, and the advanced card query
  already has paging to copy. Deferred until someone has that project.

## Out of scope

- Creating, deleting, or reordering sprints — planning page.
- Cross-project or program-level sprint views — `Specs/Programs.md`.
- Burndown/velocity charts — the Reports page owns those; the detail links to them.
- Changing sprint lifecycle rules or scope-event tracking.

## Decisions taken during implementation

**Where the points total lives — resolved as (b), with a twist.** The server sends **raw sums**
(`TotalPoints`, `DonePoints`, `ItemCount`, `DoneItemCount`) and the *policy* — prefer a completed
sprint's captured `committedPoints`, falling back to the live sum when it captured 0 — stays on the
client in `sprintBrowse.sprintProgress()`. So there is exactly one implementation of the rule, not
two that must be kept in step. The detail page still computes from the real cards it has already
fetched, because exact beats approximately-right when someone is looking at a number closely.

**"Ending this month" kept as specified.** The draft flagged calendar months as a poor fit for
fortnightly sprints and floated "within 14 days". Left as months because it is the reading that
matches how people talk about a release, and it is a one-line change in `endsInMonth()` if that turns
out wrong in use.

**No pagination.** As predicted, unnecessary — and adding it would have meant giving up client-side
sort over the whole set.

**`DoneItemCount` was not in the draft.** The tasks measure needs a completed-*item* count as well as
completed points; the draft's three fields could only draw the points bar. One more `Count` in the
same grouped query.

### As built

| File | What |
| --- | --- |
| `pages/SprintsPage.tsx` | rewritten as the browse hub |
| `pages/SprintDetailPage.tsx` | new — `/sprints/{id}` |
| `components/WorkItemBrowser.tsx` | new — the filterable list, **shared with the Epics page** |
| `sprintBrowse.ts` + `.test.ts` | new — filter/sort/progress, 14 tests |
| `workItemBrowse.ts` + `.test.ts` | new — shared filter/sort/group, 17 tests |
| `ICardRepository.GetSprintRollupsAsync` | new — one grouped query for every sprint |

The draft proposed `components/SprintContents.tsx` as a wrapper; it earned nothing over using
`WorkItemBrowser` directly, so there is no wrapper.

The `SprintDetail`/`SprintListItem`/`SprintCardRow` components and their per-row `useGetCardsBySprintQuery`
are gone. The browse hub now issues **one** request where it previously issued one per sprint plus one.

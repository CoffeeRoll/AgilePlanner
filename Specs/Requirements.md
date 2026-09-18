# Requirements UI redesign — browse hub + dedicated editor

> **Status:** Implemented

**Status:** IMPLEMENTED (Aug 2026), all five phases. Notes on what changed during
implementation are at the end.

## The problem

`/projects/{id}/requirements` is a **single-page master–detail editor**: a fixed 320px scrolling
list on the left, the selected requirement's editor on the right, all in one component
(`RequirementsPage.tsx`, ~350 lines). It works for a handful of documents and stops working well
past that:

- **No way to find anything.** No search, no status filter, no sort — the list is whatever order
  the API returns (`REQ-1, REQ-2, …`), and every row is the same height, so locating "the auth
  requirement" means scrolling and reading. A project with 60 requirements is unusable.
- **No overview.** You cannot answer "what's still in draft?", "what changed recently?", or "which
  requirements have nothing implementing them?" without clicking through every row one at a time.
- **The list steals half the screen.** Requirement bodies are markdown documents with headings and
  acceptance-criteria checklists; they're squeezed into the right-hand column while a mostly-blank
  list occupies 320px permanently.
- **Nothing is linkable.** The selection lives in component state, so there is no URL for a single
  requirement — you can't bookmark REQ-7, share it in chat, or land on it from a search result.
  (`REQ-7` already resolves as a reference-graph node everywhere else in the app; the UI is the only
  place it has no address.)
- **Editing is modal-ish and easy to lose.** Title/status/body are local state with a dirty check
  and a Save button; clicking another requirement in the list silently discards unsaved edits (the
  `key={selected.id}` remount throws the state away without warning).

**Test plans had exactly these problems and were redesigned** (`Specs/TestPlans.md`, shipped Aug
2026) into a browse hub + per-document routes. Requirements should follow the same pattern — same
shapes, same interactions, same code structure — so the two document types feel like one app.

## The shape (mirroring test plans)

```
/projects/{id}/requirements              Browse hub  (search / filter / sort, cards ⇄ table)
/projects/{id}/requirements/{reqId}      Editor      (one document, full width, own URL)
```

```mermaid
graph LR
    B["Requirements browse<br/>cards ⇄ table"] -->|open / Edit| E["Requirement editor<br/>/requirements/{id}"]
    B -->|New requirement| D["Create dialog<br/>title + description"] --> E
    E -->|← Requirements| B
```

No third route: test plans have `/runs` because runs are a separate history; requirements have no
equivalent. **Two routes only.**

### Wireframe — browse (cards)

```
Requirements
What must be built — linked to the docs that describe it and the work that implements it.
────────────────────────────────────────────────────────────────────────────
[ Search requirements…      ] [Status ▾] [Coverage ▾] [Sort ▾]      [▤][▦]  [+ New requirement]

12 requirements · 4 draft · 3 not implemented          ← clickable quick-filters
────────────────────────────────────────────────────────────────────────────
┌────────────────────────┐ ┌────────────────────────┐ ┌────────────────────────┐
│ REQ-3  Login with SSO  │ │ REQ-7  Audit trail     │ │ REQ-9  Export CSV      │
│ Users authenticate via │ │ Every state change is  │ │ Reports download as …  │
│ the corporate IdP …    │ │ recorded with actor …  │ │                        │
│ [Approved]  4 links    │ │ [Draft]     no links   │ │ [Implemented] 2 links  │
│ updated 2d ago         │ │ updated 5h ago         │ │ updated 3w ago         │
│ [Open]             [⋮] │ │ [Open]             [⋮] │ │ [Open]             [⋮] │
└────────────────────────┘ └────────────────────────┘ └────────────────────────┘
```

### Wireframe — browse (table)

```
Ref ▲ │ Title            │ Status      │ Links │ Updated  │
──────┼──────────────────┼─────────────┼───────┼──────────┼────
REQ-3 │ Login with SSO   │ [Approved]  │     4 │ 2d ago   │ [⋮]
REQ-7 │ Audit trail      │ [Draft]     │     — │ 5h ago   │ [⋮]
REQ-9 │ Export CSV       │ [Implemented]│    2 │ 3w ago   │ [⋮]
```

### Wireframe — editor

```
← Requirements
────────────────────────────────────────────────────────────────────────────
[REQ-7]  [ Audit trail                          ]  [Status: Draft ▾]

[Write][Preview][Wiki page]                        [Edit on Wiki.js]   ← plugin slots
┌──────────────────────────────────────────────────────────────────────────┐
│ ## Summary                                                                │
│ Every state change is recorded with actor, timestamp, and before/after.   │
│ ## Acceptance criteria                                                    │
│ - [ ] Card transitions write an audit entry                               │
└──────────────────────────────────────────────────────────────────────────┘
[Delete]                                                          [Save]

── References ──────────────────────────────────────────────────────────────
Link the pages that elaborate this requirement and the work items / PRs that implement it.
[ Paste a URL or type AGP-42 …                                    ] [Attach]
 • is documented by  📄 Audit trail (wiki)
 • implemented by    🗂 AGP-42 Write audit entries on transition
────────────────────────────────────────────────────────────────────────────
Created 12 Jul 2026 by joe · Work items can reference this as REQ-7.
```

The editor is **the existing right-hand pane, unchanged in substance** — title, status, Write /
Preview / plugin tabs, body, Delete/Save, ReferencesPanel, footer. It simply gets the full page
width and its own URL.

## Browse: find / filter / sort

Direct analogues of `testPlanBrowse.ts`, adapted to what a requirement has:

| Control | Values | Notes |
| --- | --- | --- |
| **Search** | free text | matches `refCode + title + body` (same as plans — body text is where the detail lives) |
| **Status** | Any / Draft / In review / Approved / Implemented / Obsolete | the existing `STATUSES` list, extracted to a shared module |
| **Coverage** | Any / Has links / **Not implemented** | see below — the requirements analogue of "last run" |
| **Sort** | Recently updated (default) · Ref · Title · Status · Links | text columns ascend by default, others descend (`defaultDescending`) |
| **View** | Cards ⇄ Table | persisted in `localStorage` under `requirements.view` |

**Health strip** above the results, each entry a clickable quick-filter (matching test plans'
"N failing / N never run"):

```
12 requirements · 4 draft · 3 not implemented
```

- **draft** → filters status = draft (the "needs attention" bucket for a requirements doc set).
- **not implemented** → filters coverage = none.

**"Coverage" is the one genuinely new idea** and deserves justification: a test plan's headline
signal is its last run; a requirement's is *whether anything implements it*. That data already
exists in the reference graph — a requirement node's outgoing/incoming `ResourceLink` edges — and
PLUGINS.md already lists "requirement coverage views" as a roadmap item. This spec takes the
smallest useful step: **a link count**, not a full coverage rollup.

## Backend: one enrichment

`RequirementDto` gains a single computed field, mirroring how `TestPlanDto` carries
`stepCount`/`runCount`/`lastRunStatus`:

```csharp
/// <summary>How many resources this requirement links to (both edge directions) — the "is
/// anything implementing/documenting this?" signal. Enriched on LIST responses only.</summary>
public int LinkCount { get; set; }
```

- Computed in `RequirementService.GetByProjectAsync` from a **new batched repository helper** on
  `IResourceRepository` — count links per subject URI for a set of `agileplanner://requirement/{id}`
  nodes, in one query (mirrors the batched pattern used for pipeline job refs; **do not** call the
  graph per requirement).
- `LinkCount` is **0 for a requirement that has never referenced anything** (no graph node exists) —
  that is exactly the "not implemented" bucket.
- Single-requirement GET (`api/v1/requirements/{id}`) does **not** need it; the editor renders the
  real `ReferencesPanel`.

**No other backend changes.** Routes, statuses, permissions, and the graph wiring all stay as they
are. *(Deliberately out of scope: distinguishing "implemented by" edges from "is documented by"
edges. A raw count is honest and cheap; a real coverage rollup — status of the linked work items —
is the separate roadmap feature, noted at the end.)*

## Frontend: files

Mirrors the test-plans layout exactly, so the two are diffable side by side:

| File | Role | Test-plans counterpart |
| --- | --- | --- |
| `pages/RequirementsPage.tsx` | **rewritten** as the browse hub | `TestPlansPage.tsx` |
| `pages/RequirementEditorPage.tsx` | **new** — route shell: back button, load, error, delete→back | `TestPlanEditorPage.tsx` |
| `components/RequirementEditor.tsx` | **new** — the editor body, extracted from today's page | `components/TestPlanEditor.tsx` |
| `requirementStatus.ts` | **new** — `STATUSES` + `statusInfo()`, shared by browse and editor | `testPlanStatus.ts` |
| `requirementBrowse.ts` | **new** — pure `filterSortRequirements()` + `defaultDescending()` | `testPlanBrowse.ts` |
| `requirementBrowse.test.ts` | **new** — unit tests for filter/sort | `testPlanBrowse.test.ts` |
| `App.tsx` | add the `/requirements/:reqId` route (lazy, like the others) | — |
| `store/api.ts` | add `getRequirement(id)` single-fetch query if absent | `useGetTestPlanQuery` |

Shared helpers already in the codebase are reused rather than copied: `MarkdownView`,
`ReferencesPanel`, `canEditProject`, the plugin slots (`requirementActions`, `requirementTabs`).
The `timeAgo` / `snippet` helpers currently live privately inside `TestPlansPage.tsx` — **extract
them to a shared module** (e.g. `src/format.ts`) rather than duplicating a third copy (the pipelines
browse page already has its own `timeAgo`).

## Behaviour details worth pinning

1. **Unsaved-changes guard.** The current page silently discards edits when you click another
   requirement. On the editor route that hazard mostly disappears (navigation is explicit), but the
   editor should still warn on **back/route-change with a dirty form** — a simple confirm is enough.
   *This is a real bug fix, not just a layout change.*
2. **Create flow.** "New requirement" opens a **dialog** (title + optional description), then
   navigates straight to the new requirement's editor — exactly the test-plan create flow. Today it
   creates an "Untitled requirement" immediately, which litters the list when someone changes their
   mind.
3. **Delete confirmation.** Browse row/card menu → Delete asks first, naming the ref and title
   ("REQ-7 'Audit trail' will be removed."). Today's editor Delete button fires immediately.
   Editor delete confirms too, then returns to browse.
4. **Empty vs filtered-empty.** Distinguish "No requirements yet" (with a create nudge) from "No
   requirements match these filters" (with a **Clear filters** button) — as test plans do.
5. **Read-only users.** Observers see browse, open the editor read-only (Preview/plugin tabs only,
   no Save/Delete, `ReferencesPanel readOnly`) — unchanged from today's `canEdit` handling.
6. **Deep-linking.** `/requirements/{id}` loads that document directly. A missing/deleted id renders
   "Requirement not found." with the back button (same as the test-plan editor page).
7. **Plugin slots keep working.** `requirementTabs` presence hooks must still be called in stable
   order (the current `tabPresence` pattern moves verbatim into `RequirementEditor.tsx`), and the
   wikijs "preferred tab" behaviour — a linked wiki page becoming the default view — carries over
   untouched.

## Phasing (each shippable, mirroring the test-plans rollout)

1. **Backend enrichment** — `RequirementDto.LinkCount` + the batched link-count repository helper;
   verify the list endpoint still returns in one query.
2. **Extract the editor** — `RequirementEditor.tsx` + `RequirementEditorPage.tsx` + the route +
   `requirementStatus.ts`. The old page keeps working (its list now navigates instead of selecting).
   Ship-able on its own: URLs become linkable immediately.
3. **Browse hub** — rewrite `RequirementsPage.tsx` with search/filter/sort, health strip, cards view,
   `requirementBrowse.ts` + tests.
4. **Table view** — the cards ⇄ table toggle with sortable headers, `localStorage` persistence.
5. **Polish** — create dialog, delete confirmations, dirty-navigation guard, shared `timeAgo`/
   `snippet` extraction, empty/filtered-empty states, and a full pass (build, `tsc`, both test
   suites, click-through).

## Open questions

- **Q1 — Coverage semantics.** Is a bare **link count** the right v1 signal, or should "not
  implemented" specifically mean *no linked work item* (ignoring wiki/doc links)? The latter is more
  meaningful but needs the enrichment to filter edges by target kind/relation. *Recommend the simple
  count now; refine when the coverage rollup lands.*
- **Q2 — Status vocabulary.** `STATUSES` is currently a hardcoded frontend list while the backend
  stores freeform strings. Leave as-is, or make requirement statuses project-configurable like card
  types? *Recommend leaving as-is for this change.*
- **Q3 — Grouping.** Should browse offer "group by status" (swimlane-style sections) in addition to
  sort? Test plans don't. *Recommend no, for parity and simplicity.*
- **Q4 — Bulk actions.** Multi-select for bulk status changes (e.g. mark five as Approved)? Not in
  test plans either. *Recommend deferring.*

## As built (Aug 2026)

Shipped as five commits, one per phase, each verified (backend build + 76 tests, `tsc`, frontend
tests, production build).

- **Phase 1** — `RequirementDto.LinkCount` enriched from a new batched
  `IResourceRepository.GetLinkCountsForSubjectsAsync` (one refs query + one links query for the whole
  list). Both ends of an edge count independently, so REQ-1 referencing REQ-2 is one link for each.
- **Phase 2** — `RequirementEditor` extracted + `RequirementEditorPage` at
  `/projects/{id}/requirements/{requirementId}`. The unsaved-changes hazard is fixed: the editor
  reports dirty state, the route confirms before leaving, and a `beforeunload` handler covers tab
  close/reload.
- **Phase 3** — the browse hub: search (ref + title + body), status filter, coverage filter, sort,
  clickable health strip, card grid, empty vs filtered-empty states. Filter/sort lives in
  `requirementBrowse.ts` with **9 unit tests** (76 frontend tests total, up from 67).
- **Phase 4** — cards ⇄ table toggle with sortable headers, persisted under `requirements.view`.
- **Phase 5** — the create dialog (title + optional description), replacing the old flow that
  immediately created an "Untitled requirement" whenever someone clicked New.

**Deviations from the plan, both deliberate:**

1. **The `timeAgo`/`snippet` extraction moved from phase 5 to phase 3**, because the browse cards
   needed them and writing a third copy to delete two days later made no sense. `src/format.ts` now
   holds both; `TestPlansPage` (which had both) and `PipelinesPage` (which had its own `timeAgo`)
   were repointed at it.
2. **Q1 answered as recommended:** coverage is a raw link count, not work-item-only. "Not
   implemented" means *no graph links at all*. The richer definition waits for the coverage rollup.

Q2 (status vocabulary), Q3 (grouping), and Q4 (bulk actions) were all left as recommended —
unchanged, no grouping, no multi-select.

## Later / out of scope

- **Requirement coverage rollup** — per-requirement implementation status computed from the linked
  work items' states (PLUGINS.md roadmap). This spec's `LinkCount` is the cheap precursor.
- **Traceability matrix** — requirements × test plans / work items grid.
- **Requirement hierarchy** — parent/child decomposition of large requirements.
- **Versioning / approval history** — who approved a requirement and when.

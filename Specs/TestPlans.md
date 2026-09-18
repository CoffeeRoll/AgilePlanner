# Test Plans UI — Redesign Draft

> **Status:** Implemented - All 8 phases.

## Status

**Implemented (Aug 2026)** across the 8 phases below — see git history (`Test plans Phase N`).
The UI is now a browse-first flow: a Browse hub (cards ⇄ table, search / status / last-run filters,
sort, health strip), the editor and run history on their own routes, and a Step sets library with
its own editor. This document is the original design; everything below reflects what was built.

**Deferred by design** (noted where relevant): plan **labels / suites** (the heavier organization
primitive — search + filters + the table cover findability for now); a **markdown-rendered** card
snippet (kept a plain-text clamp — robust and predictable); **multi-select** status filter (single
select); an in-app unsaved-changes **route blocker** (a `beforeunload` guard covers refresh/close);
success **toasts** (return-to-browse + list refresh give the feedback); **duplicate plan** (only
duplicate-set shipped).

## Why

Today `TestPlansPage` is a single master–detail screen:

- A narrow list of plans (ref + title + status) on the left.
- A single `TestPlanEditor` on the right that crams **everything** into one pane: the title field,
  status dropdown, Run button, purpose/preconditions markdown, the full editable steps grid
  (insert-anywhere, reusable sets, per-step images), Save/Delete, the run history, the references
  panel, and metadata.

Problems:

- **No overview.** You can't scan plans and read what each is *for* — the list shows only ref +
  title + status, and the description (`body`) is buried inside the editor.
- **Everything is edit mode.** Just viewing a plan or its past runs drops you into the heavy grid
  editor. There's no calm read view and no per-plan URL to link or bookmark.
- **Runs are an afterthought** — a list at the very bottom of the editor, below the fold.
- **Create makes litter** — "New test plan" immediately inserts an "Untitled test plan" row.
- **Delete is a bare button** with no confirmation, easy to hit by accident.

## Goals

1. A **browse page** that is the hub: scan every plan with its **title + description**, status,
   size, and last-run outcome at a glance.
2. First-class actions from the hub: **Run**, **View runs**, **Edit**, **Create**, **Delete**.
3. Move editing to its **own page** (calmer; linkable per plan; read-only for observers).
4. Give **run history** its own page instead of hiding it under the editor.
5. Make **create** and **delete** deliberate (a create dialog; a delete confirmation).

Non-goals: changing the run executor (`TestRunPage`), the reusable step-set library mechanics, the
steps data model, or the reference-graph integration. Those are reused as-is.

## What exists today (build on this)

**Routes**
- `/projects/:projectId/testplans` — the current list + inline editor (`TestPlansPage`).
- `/projects/:projectId/testruns/:runId` — the run executor (`TestRunPage`), unchanged.

**API (already present — no new endpoints strictly required)**
- Plans: `GET testplans?projectId=` (list, **no steps**), `GET testplans/{id}` (full, **with
  steps**), `POST testplans`, `PUT testplans/{id}`, `PUT testplans/{id}/steps`,
  `DELETE testplans/{id}`.
- Runs: `GET testruns?testPlanId=` / `?projectId=` (newest first, no step detail),
  `GET testruns/{id}`, `POST testruns` (start — snapshots the plan's steps), `PUT testruns/{id}`,
  `PUT testruns/steps/{stepId}`, `DELETE testruns/{id}`.

**DTO** — `TestPlanDto`: `id, projectId, number, refCode ("TST-3"), title, body (markdown
"Purpose & preconditions"), status, createdAt, updatedAt, createdByName, steps? (null on list)`.
Plan statuses: `draft · ready · in-progress · passed · failed`. Run statuses (freeform):
`in-progress · passed · failed · partial · aborted`.

**Permissions** — `canEditProject` gates create/edit/delete/run; observers get read-only.

## Proposed information architecture

Four destinations (three new/renamed pages + the existing run executor):

```
/projects/:projectId/testplans              Browse   — gallery of plans (the hub)
/projects/:projectId/testplans/:planId      Editor   — one plan's editor (read-only for observers)
/projects/:projectId/testplans/:planId/runs Runs     — one plan's run history
/projects/:projectId/testruns/:runId        Run      — the run executor (unchanged)
```

The editor doubles as the **read view** (it already renders read-only when the caller can't edit),
so there's no separate detail page — one hop from browse to edit, one hop to runs.

<details><summary>Alternatives considered</summary>

- **Keep master–detail, just add a read view.** Rejected: the core complaint is that everything is
  one page; a per-plan URL and a real browse overview are the point.
- **Separate read-only "detail" page between browse and editor.** Rejected for now: adds a hop
  (browse → detail → edit) without much payoff, since the editor already read-onlys for observers.
  Reconsider if the steps grid feels too heavy as a landing view.
- **Runs as a tab inside the editor page** instead of their own route. Viable and lower-effort (see
  Phase notes); the standalone route is preferred so a run history is linkable and not gated behind
  the editor's loading of full steps.
</details>

## Page 1 — Browse (`/projects/:projectId/testplans`)

The hub. Replaces the current list + inline editor.

**Header:** "Test plans" + one-line explainer, a **New test plan** button (edit rights only), and
lightweight controls: a **status filter** (All / Draft / Ready / In progress / Passed / Failed) and
a **sort** (Recently updated · Title · Last run). A text filter over title/description is a
nice-to-have.

**Body:** a responsive grid of **plan cards** (falls back to a single column / rows on mobile).
Each card shows:

- `refCode` chip + **title**.
- **Description** — the `body` preamble, rendered markdown truncated to ~2–3 lines (reuse
  `MarkdownView` with a clamp), or a muted "No description yet."
- **Status** chip (existing `STATUSES` palette).
- **Size**: "N steps".
- **Last run**: run-status chip + relative time (e.g. "Passed · 2d ago"), or "Never run".
- **Actions**:
  - **Run** (primary) — starts a run and navigates to the executor. Disabled with a tooltip when
    the plan has 0 steps. Edit rights required.
  - Overflow menu (⋮): **Edit**, **View runs**, **Duplicate** *(optional, see open questions)*,
    **Delete** (edit rights; opens the confirm dialog).
- Clicking the card body → the **Editor** page.

**Empty state:** the existing friendly "No test plans yet" card, with the create CTA.

**Data the cards need beyond the list DTO:** step count and last-run summary. Two options:

- **(Recommended) enrich the list DTO** — add `stepCount`, `runCount`, `lastRunStatus`,
  `lastRunAt` to the `GET testplans?projectId=` response (one grouped query each; no per-plan
  fetch). Keeps the browse page to a single request.
- **Client-only fallback** — also call `GET testruns?projectId=` and reduce to the latest run per
  plan for the "last run" chip; step counts would still need the enrichment (fetching every full
  plan for counts is too costly), so the DTO gains at least `stepCount`.

### Finding plans at scale

A card grid scans well for a dozen plans and badly for a hundred. The hub needs real findability,
layered from cheap to structural:

- **Search** — a debounced box over `refCode` + title + description (mirrors the card/typeahead
  search elsewhere).
- **Filters** — beyond status: **last-run outcome** (Passing / Failing / Never run — the filter
  people actually reach for), **mine** (created by me), and later **label** (below). Multi-select
  chips, combinable.
- **Sort** — Recently updated (default) · Title · Last run · Status.
- **Health strip** — a one-line summary above the grid ("42 plans · 5 failing · 8 never run") whose
  segments are click-to-filter, so "what's broken" is one tap.
- **Cards ⇄ Table toggle** — this is the real scale answer. Cards stay the friendly default;
  **Table** is a dense, sortable-column view (Ref · Title · Status · Steps · Last run · Updated)
  reusing the advanced-search table pattern (`SearchPage`). Past ~20–30 plans the table wins.
- **Virtualize / page** the list for very large projects (server-side paging if it grows like the
  `cards/query` endpoint; otherwise client windowing).

**Organization primitive (structural, optional).** Search/filter helps you *find* a known plan;
grouping helps you *organize* hundreds. Two options, recommend the lighter first:

- **Plan labels/tags** *(recommended)* — like card tags (which already exist). Tag plans "smoke",
  "regression", "release-1.3"; filter and group by label. Requires a `tags` field on the plan
  (entity + DTO + migration) — small, and consistent with cards. This is the natural answer to
  "how do I wrangle 200 tests."
- **Suites / folders** — a hierarchical grouping many test tools use. More powerful, much heavier
  (a suite entity, tree UI, move/reorder). Defer unless labels prove insufficient.

## Page 2 — Editor (`/projects/:projectId/testplans/:planId`)

The current `TestPlanEditor`, lifted onto its own route (reads `:planId` from the URL instead of
receiving a `plan` prop). Content is essentially unchanged:

- Ref chip, **title**, **status**, **Run** button.
- **Purpose & preconditions** markdown.
- The **steps grid** — insert-anywhere, reusable sets (copy or live reference), per-step images,
  move up/down, save-to-library. Unchanged.
- **References** panel (requirements verified / work exercised). Stays here — references belong to
  the plan.
- **Save** / **Delete** (delete now routes through the shared confirm dialog and returns to Browse).
- A compact **"Recent runs"** strip (last ~3) with a **View all runs →** link to Page 3, replacing
  today's full inline list.
- A **back to Test plans** affordance / breadcrumb.

Read-only for observers (as today). Unsaved-changes handling stays as-is; navigating away (back,
View runs) should reuse whatever guard the app already applies.

## Page 3 — Runs (`/projects/:projectId/testplans/:planId/runs`)

A plan's execution history on its own page.

- Header: plan ref + title (linking back to the editor), a **Run again** button (edit rights; 0
  steps disables it).
- A table/list of runs, newest first: `RUN-n` ref, run-status chip, started-at, tester
  (`createdByName`), completed-at. Row click → the **Run executor** (`/testruns/:runId`).
- Per-row **Delete** (edit rights) → confirm dialog (`DELETE testruns/{id}`).
- Empty state: "Never run — start one to record step-by-step outcomes."

Data: `GET testruns?testPlanId=` (already exists). No new endpoint.

## Page 4 — Step sets (the reusable-set library)

**This is the biggest gap in the current UI.** Reusable step sets (`SET-n` — the "Save step to
library" / "Save all as set" exports) have **no browse or edit surface**. They surface *only* inside
the editor's `SetPickerDialog`, which can insert or delete a set but **cannot edit one**. So today,
when a common workflow (e.g. "Log in as admin") changes, there is no way to update it — you'd delete
and re-create, breaking every plan that references it.

Worth noting: the **backend already supports editing** — `PUT teststeptemplates/{id}`
(`UpdateTestStepTemplateDto { name, stepsJson }`) exists and works. The frontend simply never wired
an update hook (`getTestStepTemplates`/`create`/`delete` are wired; **no `update`**) or built an
editor. So this is mostly a frontend addition.

**Discoverability:** make the library a **tab on the Browse page** — "Test plans" | "Step sets" —
(or a sibling route `…/testplans/sets`). Either way it's a first-class destination, not buried in a
dialog.

**Library list** — one row/card per set:
- `SET-n` ref + **name**, step count, updated, created-by.
- **Used by N plans** — the *reference* count (see below). This is the point for "a common workflow
  needs updating": it shows the blast radius before you touch it.
- Search + sort; **New set**; row actions **Edit** · **Duplicate** · **Delete**.

**Set editor** — reuse the plan editor's **steps grid** (factor it into a shared component so a plan
*and* a set both edit steps the same way), minus the plan-only chrome (status, runs, references).
Because a **live-referenced** set propagates on save, the editor must state the blast radius up front:
"Saving updates the N plans that reference this set." Saves via the existing `PUT`.

**Copy vs. reference — the important caveat.** A set inserted with **Reference** stays linked and
*does* pick up edits; a set **Copied in** was spliced as independent steps and will **not** change.
So "update the common workflow" only reaches plans that referenced it — the used-by count must count
**references**, and the UI should say so (copied-in plans are on their own).

**Delete guard:** deleting a referenced set already degrades gracefully in plans (the editor shows a
"Referenced set was deleted" row), but the library should **warn with the reference count** before
deleting, and offer nothing destructive silently.

**Backend touch-ups (small):**
- Wire the frontend `updateTestStepTemplate` mutation to the existing `PUT`.
- Add a **reference/usage count** to the templates list (or a dedicated endpoint): count plans whose
  saved steps reference each template id. Needed for "Used by N plans"; no schema change (it's a
  query over existing step rows).

## Create flow

Replace instant "Untitled" creation with a small **New test plan dialog**: **Title** (required) +
optional **Description**. On submit → `POST testplans` → navigate to the new plan's **Editor** so
the author lands where they add steps. (If we'd rather keep it one click, instant-create-then-
navigate is acceptable, but the dialog avoids empty "Untitled" rows cluttering Browse.)

## Delete flow

- **Plans:** a confirmation dialog naming the plan (`TST-3 — "Login smoke"`) and stating the
  consequence, from both the Browse overflow menu and the Editor. On success, return to Browse and
  show a lightweight confirmation. **Open question:** does deleting a plan cascade its runs (and
  their reference-graph nodes)? Confirm the backend `DeleteAsync` behavior and word the dialog
  accordingly ("and its N runs" if it cascades; otherwise block or orphan-warn).
- **Runs:** confirm dialog from the Runs page (and from the run executor's own delete, if present).

## Wireframes & layout detail

Low-fidelity, monospace sketches (structure and behavior, not pixels). Glyph legend used below:

```
Plan status:  ○ Draft   ● Ready   ◐ In progress   ✓ Passed   ✗ Failed
Run result:   ✓ Passed  ✗ Failed  ◐ Partial/In-progress  ⊘ Aborted  — Never/none
Controls:     ▾ dropdown   ⋮ overflow menu   ▤ table view   ▦ cards view   🔖 set   🖼 image
```

Map to existing palettes — plan `STATUSES` (draft/ready/in-progress/passed/failed) and
`runStatusInfo(...)` — don't invent new colors.

### 1. Browse — Cards view (default)

```
┌────────────────────────────────────────────────────────────────────────────────┐
│  Test plans                                                    [ + New test plan ]│
│  Step-by-step procedures — run them and record every step's outcome.             │
│                                                                                  │
│  ┌ Test plans ┐ ┌ Step sets ┐                                     ← MUI Tabs     │
│ ─┘            └──────────────────────────────────────────────────────────────── │
│  🔍 Search plans…       Status ▾   Last run ▾   Sort: Updated ▾        ▤ ▦       │
│  ● Ready ✕   ✗ Failing ✕                              ← active-filter chips       │
│  42 plans · ✗ 5 failing · — 8 never run              ← health strip (click=filter)│
│                                                                                  │
│  ┌────────────────────────────┐ ┌────────────────────────────┐ ┌──────────────┐ │
│  │ [TST-3]  Login smoke       │ │ [TST-7] Checkout regression│ │ [TST-9] …    │ │
│  │ Verifies a user can sign   │ │ Full cart → pay → receipt  │ │ …            │ │
│  │ in with valid creds and…   │ │ confirmation email arrives │ │              │ │
│  │                            │ │                            │ │              │ │
│  │ ● Ready  · 6 steps         │ │ ◐ In progress · 21 steps   │ │ ○ Draft·0 st │ │
│  │ ✓ Passed · 2d ago          │ │ ✗ Failed · 5h ago          │ │ — Never run  │ │
│  │ ────────────────────────── │ │ ────────────────────────── │ │ ──────────── │ │
│  │ [ ▶ Run ]            [ ⋮ ]  │ │ [ ▶ Run ]           [ ⋮ ]  │ │ [▶ Run] [⋮]  │ │
│  └────────────────────────────┘ └────────────────────────────┘ └──────────────┘ │
│  … responsive grid, wraps; 1 column on mobile …                                  │
└────────────────────────────────────────────────────────────────────────────────┘

⋮ menu:  Edit  ·  View runs  ·  Duplicate  ·  ─────  ·  Delete (error color)
```

**Card anatomy** (MUI `Card`/`CardContent`/`CardActions`; grid = CSS `repeat(auto-fill,minmax(280px,1fr))`):

| Element | Source |
|---|---|
| Ref chip + title | `refCode`, `title` |
| Description (2–3 line clamp) | `body` via `MarkdownView` with a line-clamp; "No description yet" if empty |
| Status chip + "N steps" | `status` (STATUSES palette) · `stepCount` *(enriched)* |
| Last-run line | `lastRunStatus` + relative `lastRunAt` *(enriched)*, or "Never run" |
| `▶ Run` | starts a run → executor; **disabled** (tooltip) when `stepCount === 0`; edit rights only |
| `⋮` | Edit → editor · View runs → runs page · Duplicate *(opt.)* · Delete → confirm |

Observers: no New / Run / ⋮-Delete; the card is a link to the read-only editor.

### 2. Browse — Table view (the scale mode)

Toggled with ▤; state persists (localStorage). Reuses the `SearchPage` table + `TableSortLabel`.

```
┌────────────────────────────────────────────────────────────────────────────────┐
│ 🔍 Search…     Status ▾   Last run ▾                          ▤ ▦  [ + New plan ]│
│ ───────────────────────────────────────────────────────────────────────────────│
│ Ref  ↕ │ Title            ↕ │ Status      ↕ │ Steps ↕ │ Last run   ↕ │ Updated ↕│⋮│
│ ───────────────────────────────────────────────────────────────────────────────│
│ TST-3  │ Login smoke        │ ● Ready       │   6    │ ✓ 2d ago     │ 3d ago   │⋮│
│ TST-7  │ Checkout regressio…│ ◐ In progress │  21    │ ✗ 5h ago     │ 5h ago   │⋮│
│ TST-9  │ Password reset     │ ○ Draft       │   0    │ — never      │ 1w ago   │⋮│
│ …                                                                               │
└────────────────────────────────────────────────────────────────────────────────┘
```

Row click → editor. Every header sortable (dimmed arrow when inactive, like SearchPage). Same ⋮
menu as the cards. Horizontal scroll inside its own container on narrow screens.

### 3. Filter / sort bar (shared by both views)

| Control | Type | Behavior |
|---|---|---|
| Search | debounced `TextField` | matches `refCode` + title + description |
| Status ▾ | multi-select `Select` (checklist) | Draft / Ready / In progress / Passed / Failed |
| Last run ▾ | single `Select` | All · Passing · Failing · Partial · **Never run** |
| Sort ▾ | single `Select` | Updated (default) · Title · Last run · Status |
| ▤ ▦ | `ToggleButtonGroup` | Table ⇄ Cards |
| Active filters | removable `Chip`s under the bar | click ✕ to clear; health-strip segments set these |

*(Labels are a later addition — when added, a `Label ▾` filter + optional group-by slots in here.)*

### 4. Editor page (`/testplans/:planId`)

Today's `TestPlanEditor` on its own route; runs trimmed to a "recent" strip that links to the Runs
page; References stay. Steps grid unchanged (factored into a shared component — see §6).

```
┌────────────────────────────────────────────────────────────────────────────────┐
│ ‹ Test plans                                                                     │
│ ┌──────────────────────────────────────────────────────────────────────────────┐│
│ │ [TST-3]  Title [ Login smoke                     ]  Status [ Ready ▾]  [ ▶ Run ]││
│ │                                                                                ││
│ │ Purpose & preconditions (markdown)                                             ││
│ │ [ Verifies a user can sign in with valid creds and is blocked otherwise…     ] ││
│ │                                                                                ││
│ │ Steps                                                       [ 🔖 Save all as set ]│
│ │ ┌───┬────────────────┬───────────────────┬────────┬───────┬───────────┐       ││
│ │ │ # │ Step           │ Expected result   │ Notes  │ Image │  actions  │       ││
│ │ ├───┼────────────────┼───────────────────┼────────┼───────┼───────────┤       ││
│ │ │ 1 │ Open /login    │ Login form shows  │        │  —    │ ↑ ↓  ⋮    │       ││
│ │ │ 2 │ Enter creds…   │ Redirect to home  │        │  🖼   │ ↑ ↓  ⋮    │       ││
│ │ ├───┴────────────────┴───────────────────┴────────┴───────┴───────────┤       ││
│ │ │ 🔖 Log in as admin  (SET-2 · 3 steps)   [Referenced]        ↑ ↓  ⋮   │       ││
│ │ │  3   (read-only step from the set)                                    │      ││
│ │ └───────────────────────────────────────────────────────────────────────┘     ││
│ │ [ + Add step ]   [ 🔖 Insert set ]                                             ││
│ │                                                                                ││
│ │ [ 🗑 Delete ]                                                        [ Save ]    ││
│ └──────────────────────────────────────────────────────────────────────────────┘│
│                                                                                  │
│ Recent runs                                                     View all runs →  │
│  RUN-12 ✓ 2d ago · Alex     RUN-11 ✗ 4d ago · Sam     RUN-10 ◐ 6d ago · Alex     │
│                                                                                  │
│ References                                                                       │
│  [ requirements this plan verifies · work items / PRs it exercises … ]           │
└────────────────────────────────────────────────────────────────────────────────┘
```

`▶ Run` stays disabled with a tooltip when there are 0 steps or unsaved edits (unchanged rule).

### 5. Runs page (`/testplans/:planId/runs`)

```
┌────────────────────────────────────────────────────────────────────────────────┐
│ ‹ TST-3 Login smoke  ›  Runs                                     [ ▶ Run again ] │
│ ───────────────────────────────────────────────────────────────────────────────│
│ Run     │ Result        │ Started              │ Tester │ Completed      │  ⋮    │
│ ───────────────────────────────────────────────────────────────────────────────│
│ RUN-12  │ ✓ Passed      │ 2026-08-01 14:02     │ Alex   │ 14:20          │  🗑   │
│ RUN-11  │ ✗ Failed      │ 2026-07-30 09:10     │ Sam    │ 09:41          │  🗑   │
│ RUN-10  │ ◐ Partial     │ 2026-07-28 16:33     │ Alex   │ —              │  🗑   │
│ …                                                                               │
└────────────────────────────────────────────────────────────────────────────────┘
```

Row click → run executor (`/testruns/:runId`). Delete → confirm. Empty: "Never run — start one to
record step-by-step outcomes." Data: `GET testruns?testPlanId=`.

### 6. Step sets — library tab

```
┌────────────────────────────────────────────────────────────────────────────────┐
│  ┌ Test plans ┐ ┌ Step sets ┐                                     [ + New set ] │
│ ───────────────┘           └─────────────────────────────────────────────────── │
│  🔍 Search sets…                                            Sort: Updated ▾      │
│                                                                                  │
│  Ref    │ Name              │ Steps │ Used by        │ Updated   │ Created by │⋮ │
│  ────────────────────────────────────────────────────────────────────────────── │
│  SET-2  │ Log in as admin   │   3   │ ▶ 5 plans      │ 3d ago    │ Alex       │⋮ │
│  SET-4  │ Reset test data   │   2   │ ▶ 2 plans      │ 1w ago    │ Sam        │⋮ │
│  SET-5  │ Accept cookies    │   1   │ — unused       │ 2w ago    │ Alex       │⋮ │
│  …                                                                              │
└────────────────────────────────────────────────────────────────────────────────┘

⋮ menu:  Edit  ·  Duplicate  ·  ─────  ·  Delete (warns with the used-by count)
```

"Used by" counts **live references** (blast radius), not copied-in uses. Row click → set editor.
Needs the enriched usage count + the wired `updateTestStepTemplate` hook (§API).

### 7. Set editor

The shared steps grid (§4) minus the plan-only chrome (no status / runs / references), plus the
blast-radius banner. Own page (`…/sets/:setId`) or a large dialog — see open question 7.

```
┌────────────────────────────────────────────────────────────────────────────────┐
│ ‹ Step sets                                                                      │
│ ┌──────────────────────────────────────────────────────────────────────────────┐│
│ │ [SET-2]  Name [ Log in as admin                                        ]       ││
│ │ ⚠ Saving updates the 5 plans that reference this set.                          ││
│ │                                                                                ││
│ │ Steps                                                                          ││
│ │ ┌───┬────────────────┬───────────────────┬────────┬───────┬───────────┐       ││
│ │ │ 1 │ Open /login    │ Login form shows  │        │  —    │ ↑ ↓  ⋮    │       ││
│ │ │ 2 │ Enter admin…   │ Redirect to /admin│        │  —    │ ↑ ↓  ⋮    │       ││
│ │ └───┴────────────────┴───────────────────┴────────┴───────┴───────────┘       ││
│ │ [ + Add step ]                                                                 ││
│ │ [ 🗑 Delete set ]                                                    [ Save ]    ││
│ └──────────────────────────────────────────────────────────────────────────────┘│
└────────────────────────────────────────────────────────────────────────────────┘
```

### 8. Dialogs

```
  New test plan                         Delete test plan?
  ─────────────────────────────         ─────────────────────────────────────────
  Title *      [ Login smoke      ]     TST-3 "Login smoke" and its 12 runs will be
  Description  [ optional…        ]     permanently removed. This can't be undone.
                                        (wording depends on the cascade answer, Q3)
        [ Cancel ]  [ Create ]                            [ Cancel ]  [ Delete ]
```

### States (every list surface)

- **Loading** — skeleton cards / rows (or the existing "Loading…").
- **Empty** — friendly card with the primary CTA (New test plan / New set).
- **No matches** — when filters exclude everything: "No plans match these filters" + a Clear button.
- **Error** — the existing top `Alert` with a dismiss.

### Responsive

- Cards grid → 1 column; filter bar wraps, view toggle + New stay reachable.
- Tables scroll horizontally inside their own `overflow-x` container (page never scrolls sideways).
- The editor's steps grid keeps its current horizontal scroll on narrow screens.

## Reuse & impact summary

| Area | Change |
|---|---|
| `TestPlansPage` | Rewritten into the **Browse** page (cards/table + search/filters/sort + create dialog). |
| `TestPlanEditor` | Extracted to its **own routed page**; reads `:planId`; inline runs list trimmed to a "recent" strip + link. |
| **Steps grid** (`StepRow`/`RefSet*`/grid) | Factored into a **shared component** so both a plan and a step set edit steps the same way. |
| **Runs page** | New page for per-plan history (moves the inline list out of the editor). |
| **Step sets library + set editor** | **New** browse surface (tab or route) and a set editor — the current UI has neither. |
| `TestRunPage` (executor) | Unchanged. |
| `SetPickerDialog` / `SaveSetDialog` | Kept for insert/save-as-set; delete moves to the library view. |
| `ReferencesPanel` | Unchanged; stays on the editor. |
| Routes | Add `:planId`, `:planId/runs`, and the sets library (tab or `…/sets`); Browse keeps the base path. |
| API | **Recommended:** enrich `TestPlanDto` list with `stepCount` + last-run summary; add a **template usage/reference count**; **wire the frontend `updateTestStepTemplate`** to the existing `PUT`. |
| Nav / links | Update the project sidebar/tab and any `…/testplans` deep links (still valid; they land on Browse). |

## Permissions

Unchanged model: `canEditProject` → create/edit/delete/run/delete-run; observers get a read-only
Browse (no New/Run/Delete), a read-only Editor, and a read-only Runs list (open runs to view).

## Open questions / decisions to confirm

1. **Editor vs. read-detail** — is the editor-as-read-view (recommended) enough, or do we want a
   separate read-only detail page before the grid?
2. **Runs as a page vs. a tab** on the editor — standalone route (recommended) or an in-editor tab?
3. **Plan delete cascade** — what happens to a plan's runs and their `RUN-n` reference nodes?
4. **Duplicate plan** — worth adding a "Duplicate" action (clones title/body/steps)? Needs a
   backend copy endpoint or a client-side create-then-save-steps; defer unless wanted.
5. **List-DTO enrichment** — OK to add `stepCount`/`lastRunStatus`/`lastRunAt`/`runCount` to the
   plans list response (recommended) vs. client-side stitching?
6. **Findability depth** — is search + filters + the Cards/Table toggle enough, or do we commit to
   **plan labels** now (the scalable grouping answer, but a new field + migration)? Suites/folders
   are a further, heavier step.
7. **Step-sets library placement** — a **tab on Browse** ("Test plans" | "Step sets", recommended)
   or a separate route? And should the **set editor** be its own page or a large dialog?
8. **Template usage count** — confirm how to compute "used by N plans" (query plans whose saved
   steps reference the template id; count **references** only, not copies).

## Suggested build order (each shippable)

1. **Backend (small):** enrich the plans list DTO with `stepCount` + last-run summary; add the
   template **usage/reference count**; expose the existing template `PUT` via a frontend
   `updateTestStepTemplate` hook. (Unblocks the browse cards and the sets library.)
2. **Browse page:** cards with title/description/status/size/last-run, **search + filters
   (incl. last-run outcome) + sort + health strip**, Run/overflow actions, empty state.
3. **Cards ⇄ Table toggle:** dense sortable table for scale (reuse the `SearchPage` table).
4. **Editor page:** extract `TestPlanEditor` to `/testplans/:planId`, factoring the **steps grid**
   into a shared component; wire create → dialog → editor; trim inline runs to a "recent" strip.
5. **Runs page:** `/testplans/:planId/runs` history with start/open/delete.
6. **Step sets library + set editor:** the "Step sets" tab (list with used-by count) and a set
   editor reusing the shared steps grid; blast-radius notice on save; delete-with-warning.
7. **Delete confirmations** for plans, runs, and sets; return-to-browse + toasts.
8. **Polish & optional labels:** markdown clamp on cards, mobile layout, back-nav guards, tests; if
   chosen, **plan labels** (field + filter/group).

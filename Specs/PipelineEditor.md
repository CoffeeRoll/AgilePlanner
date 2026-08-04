# Pipeline Editor UI — Redesign Draft

## Status

**Implemented (Aug 2026)** across 6 phases — see git history (`Pipeline editor Phase N`). The UI is
now a browse-first flow: a Browse hub (cards ⇄ table, search / last-CI-run filter / sort / health
strip) with the shared stages on a second tab, and the editor on its own route. Everything below
reflects what was built.

**Key difference kept as designed:** pipeline runs are external (they execute on Jenkins), so "last
run status" is the last-synced status of the pipeline's linked CI `job` reference (not stored by us),
and there is **no in-app run-history page** — the run-history equivalent is **Run** (trigger) +
**Open in CI** (link out).

**Deferred by design:** a CI-status **manual refresh** (the browse shows the last-synced status with
its time; open question 1); a persisted pipeline **run history**; an optional pipeline **description**
field (cards show name + stages + CI status). Also, the visual editor still holds its own inline
step rows — the shared `PipelineStepsEditor` was extracted for the stage editor but the visual editor
wasn't refactored onto it (kept low-risk).

## Why

Today `PipelinesPage` is a single master–detail screen (the same shape the old test-plans page
had):

- A narrow left column with the pipeline list (`PL-n`, name, "Updated …") **and** the shared
  **Stage library** panel stacked under it.
- A right-hand `PipelineEditor` that holds everything: the name, plugin-contributed actions (the
  Jenkins **Run** button), a **Visual / Code** Jenkinsfile toggle, the visual stage/step editor
  (agent, stages, typed steps, library link/push/pull/detach), Save/Delete, and the references
  panel.

Problems (same as test plans had):

- **No overview.** You can't scan pipelines and see which are green/red — the list shows only
  `PL-n` + name + a date; the last CI result isn't surfaced anywhere in the app.
- **Everything is edit mode.** Viewing a pipeline drops you into the full visual editor; there's no
  per-pipeline URL to link or bookmark.
- **The stage library is cramped** into the left column, with delete-only management (editing a
  shared stage happens indirectly, via a pipeline's push/pull icons).
- **Create makes litter** ("New pipeline" immediately inserts a "New pipeline" row) and **delete is
  a bare button** with no confirmation.

## Goals

1. A **browse page** that is the hub: scan pipelines with their name, size (stage count), **last CI
   run status**, and last-updated, at a glance.
2. First-class actions from the hub: **Run**, **Open in CI**, **Edit**, **Create**, **Delete**.
3. Move editing to its **own route** (calmer; linkable; read-only for observers) while keeping the
   visual/code editor and all plugin slots intact.
4. Promote the **shared-stage library** to its own tab with real management (create / edit /
   duplicate / delete + usage hints).
5. Make **create** (a dialog) and **delete** (a confirmation) deliberate.

Non-goals: changing how pipelines are executed (still a Jenkins trigger via the plugin), the
Jenkinsfile visual/code model, the plugin slot system (`pipelineActions`, `pipelineStepPickers`),
or the reference-graph integration. Those are reused as-is.

## What exists today (build on this)

**Routes**
- `/projects/:projectId/pipelines` — the current list + inline editor (`PipelinesPage`).

**API (all core; no new endpoints strictly required for the restructure)**
- Pipelines: `GET pipelines?projectId=` (list), `GET pipelines/{id}`, `POST pipelines`,
  `PUT pipelines/{id}`, `DELETE pipelines/{id}`, and `POST pipelines/{id}/run` (triggers the linked
  CI job → `PipelineRunResultDto { started, message?, url? }`).
- Stage library: `GET stagetemplates?projectId=`, `POST/PUT/DELETE stagetemplates/{id}` (already a
  full CRUD — note the update hook already exists, unlike the test-set library did).
- References: `GET …/resources` via `getEntityResources({ subject: "pipelines", id })` →
  `ResourceLinkDto[]`, each carrying a `ResourceRefDto` with `status`, `url`, `provider`, `kind`.

**DTOs** — `PipelineDto`: `id, projectId, number, refCode ("PL-3"), name, definition (Jenkinsfile),
createdAt, updatedAt, createdByName`. `StageTemplateDto`: `id, projectId, number, refCode ("ST-2"),
name, stepsJson, createdAt, updatedAt, createdByName`. Note there is **no description field** on a
pipeline (the definition is code).

**Plugin slots** (Vite-glob discovered, order-deterministic):
- `pipelineActions` — header actions on the editor (Jenkins contributes **Run**, enabled once a
  Jenkins `job` reference exists; hidden when the plugin is off).
- `pipelineStepPickers` — per-stage "add step" pickers (Gitea contributes "Clone from Gitea").

**Permissions** — `canEditProject` gates create/edit/delete/run; observers are read-only.

## The key difference: pipeline runs are external

Test plans store their runs (`TestRun` rows) and a plan's last-run status is a value in our DB. A
**pipeline does not run in AgilePlanner** — `POST pipelines/{id}/run` triggers the pipeline's linked
**Jenkins job**, and the build executes and lives on Jenkins. Consequences that shape this design:

- **"Last run status" is sourced from the linked CI job, not from us.** The Jenkins resource
  provider already resolves a job's build result (Jenkins ball-color → `success` / `failure` /
  `building` / `unstable` / …) onto the linked `job` reference's `ResourceRef.status`, with a `url`.
  So a pipeline's last CI status = the status of its linked `kind: "job"` reference. This is:
  - **Optional** — only present when a CI job is linked *and* the CI plugin is enabled for the
    project; otherwise the browse shows "not linked".
  - **A synced snapshot** — `ResourceRef.status` reflects the last time that reference was resolved
    (`lastSyncedAt`), so it can be stale until re-synced (see open questions).
  - **Provider-agnostic in the core** — read it as "the linked `job` reference's status"; don't
    hard-code Jenkins in core code (any CI provider that resolves a `job` kind works).
- **No in-app run history, and therefore no Runs page.** There's nothing to list — the builds are on
  the CI server. The equivalent of test plans' "View runs" is **"Open in CI"**: a link out to the
  linked job's `url`. (If we ever persist trigger records — who ran it, when, the returned build URL
  — a lightweight in-app history becomes possible; that's a separate feature, noted at the end.)
- **Run stays plugin-triggered** but goes through the core `pipelines/{id}/run` endpoint, so the
  browse can offer **Run** on a row when a runnable job is linked, without embedding Jenkins-specific
  UI in the list.

## Proposed information architecture

Two destinations plus the CI link-out (no Runs page):

```
/projects/:projectId/pipelines             Browse   — gallery of pipelines (the hub) + Stage-library tab
/projects/:projectId/pipelines/:pipelineId Editor   — one pipeline's editor (read-only for observers)
(external)                                 CI        — "Open in CI" → the linked job's url on Jenkins
```

As in test plans, the editor doubles as the **read view** for observers, so it's one hop from browse
to edit. The **shared stages** live as a second tab on the Browse page ("Pipelines | Stage library").

## Page 1 — Browse (`/projects/:projectId/pipelines`)

Replaces the current list + inline editor. Two tabs: **Pipelines** (default) and **Stage library**.

**Pipelines tab**

- Header row: a **New pipeline** button (edit rights); a **search** box (ref + name); a **Last CI
  run** filter (All / Passing / Failing / Building / Not linked); a **sort** (Recently updated ·
  Name · Last run · Stages); and a **Cards ⇄ Table** toggle (persisted to `localStorage`, like the
  test-plans browse).
- A clickable **health strip**: "12 pipelines · ✗ 2 failing · ○ 3 not linked" whose segments set the
  matching filter.
- **Cards** (default): a responsive grid. Each card shows:
  - `refCode` chip + **name**.
  - **Size**: "N stages" (parsed from the definition — see enrichment).
  - **Last CI run**: a status chip (`success`/`failure`/`building`/…) + relative sync time, or
    "Not linked" when no job reference exists.
  - **Actions**: **Run** (primary; enabled when a runnable job is linked and the runner plugin is
    present; disabled with a tooltip otherwise), and an overflow (⋮): **Edit**, **Open in CI**
    (when a job url exists), **Delete**.
  - Card body click → the Editor.
  - *No description line* — pipelines have no description; the definition is code. (Adding an
    optional one-line description is an open question.)
- **Table** (scale mode): columns **Ref · Name · Stages · Last CI run · Updated** with sortable
  headers, row click → editor, per-row Run + overflow — reusing the test-plans browse table pattern.
- **Empty / no-match** states mirror the test-plans browse.

**Data the cards/rows need beyond the list DTO:** stage count and last-CI status. Two options:

- **(Recommended) enrich the pipelines list DTO** with `stageCount`, and a compact linked-CI
  summary — `lastRunStatus`, `lastRunUrl`, `lastRunSyncedAt` — computed once for the whole list:
  - `stageCount` from parsing each `definition` server-side (a cheap `stage(` count, or reuse the
    same parser rules), *or* keep it client-side by parsing the definition the browse already has.
  - The CI summary by reading each pipeline's linked `job` reference from the reference graph (one
    batched query over the project's pipeline references), provider-agnostic on `kind == "job"`.
- **Client-only fallback** — the browse already receives each `definition`, so `stageCount` can be
  computed on the client with the existing `parseJenkinsfile`. The CI status is the harder part: per
  pipeline it needs `getEntityResources`, which is N queries — so the CI summary is the piece worth
  enriching server-side.

## Page 2 — Editor (`/projects/:projectId/pipelines/:pipelineId`)

The current `PipelineEditor`, lifted onto its own route (reads `:pipelineId`, fetches the pipeline).
Content is essentially unchanged:

- Ref chip, **name**, the plugin-contributed **actions** (`pipelineActions` — Jenkins **Run** with
  its snackbar result), and the **Visual / Code** toggle.
- The **visual editor** (agent, stages, typed steps, the library link chip + push/pull/detach/
  bookmark icons, "From library" menu) and the **code** (Jenkinsfile) editor. The per-stage plugin
  **step pickers** (`pipelineStepPickers`) stay.
- **Save** / **Delete** (delete now routes through a confirmation and returns to Browse).
- **References** panel (the Jenkins job, the repo it builds, the work it delivers) — stays here.
- A **back to Pipelines** affordance.

Read-only for observers (as today). Add an unsaved-changes `beforeunload` guard (the definition/name
`dirty` check already exists), matching the test-plan editor.

## Stage library tab

The shared-stage library (`ST-n`) promoted from the cramped left panel to a first-class tab, with
real management. A stage set is a **name + typed steps** (`sh` / `echo` / `checkout` / … — the
`STEP_TYPES` model), reused across pipelines and linked via the `// shared: ST-n` Jenkinsfile marker.

**Library list** — one row per stage:
- `ST-n` ref + **name**, step count, **Used by N pipelines**, updated, created-by.
- Search + sort; **New stage**; row actions **Edit** · **Duplicate** · **Delete** (delete warns with
  the usage count; linked stages keep their steps — the marker just goes dangling, exactly as today).

**Stage editor** — a dialog (or page) to edit a stage's **name + steps**, reusing the visual
editor's **step-row UI** (the `type` select + `text` field + move/delete rows, and the plugin step
pickers). Saving a stage updates every pipeline that references it *on that pipeline's next
push/pull* — the link is by `templateRef`, and pipelines already show a "differs / pull / push"
affordance, so the blast radius is softer than test-set references (which expand live). State this in
the editor: "Pipelines linked to this stage will show it as changed until pulled."

> **Note on "live" vs test plans.** Test-set references expand *live* into a plan (edit the set →
> every referencing plan changes immediately). Pipeline stage links are a *copy with a back-link*:
> editing `ST-2` doesn't rewrite pipelines' Jenkinsfiles; each linked stage shows "differs" and the
> user pulls. So the stage library's "Used by" is informative, not a hard dependency — deletion is
> safe (stages keep their steps), and the editor's warning is softer.

**"Used by N pipelines"** — count pipelines whose `definition` contains the `// shared: ST-n` marker.
This is a **definition scan** (string match), not a clean FK like the test-set count, so it's a small
backend enrichment over the project's pipeline definitions (or a client-side scan on the loaded
list). Feasible; just not a SQL join.

## Create flow

Replace instant "New pipeline" creation with a **New pipeline dialog**: **Name** (required). On
submit → `POST pipelines` (server seeds the starter Jenkinsfile) → navigate to the new pipeline's
**Editor**. (Instant-create-then-navigate is acceptable but leaves "New pipeline" rows if abandoned.)
Same pattern for **New stage** in the library tab (name, then the stage editor).

## Delete flow

- **Pipelines:** a confirmation dialog naming the pipeline (`PL-3 — "Build & deploy"`), from both the
  Browse overflow and the Editor. On success, return to Browse. (Deleting a pipeline doesn't touch
  the CI job — that lives on Jenkins.)
- **Stages:** confirmation naming the stage and its usage count, noting linked pipelines keep their
  steps (the marker goes dangling), matching today's behavior.

## Reuse & impact summary

| Area | Change |
|---|---|
| `PipelinesPage` | Rewritten into the **Browse** page (Pipelines + Stage-library tabs; cards/table + search/filter/sort + create dialog). |
| `PipelineEditor` | Extracted to its **own routed page** (`/pipelines/:pipelineId`); reads the id; adds a delete confirm + beforeunload guard. |
| `VisualPipelineEditor` / step rows | Unchanged, but the step-row editing is factored so the **stage editor** can reuse it. |
| `StageLibraryPanel` | Replaced by the **Stage library tab** (browse + create/edit/duplicate/delete + usage). |
| Plugin slots (`pipelineActions`, `pipelineStepPickers`) | Unchanged; rendered on the editor (and Run surfaced on browse rows via the core run endpoint). |
| `ReferencesPanel` | Unchanged; stays on the editor. |
| Routes | Add `/pipelines/:pipelineId`; Browse keeps the base path; **no runs route** ("Open in CI" links out). |
| API | **Recommended:** enrich the pipelines list with `stageCount` + linked-CI summary (`lastRunStatus`/`lastRunUrl`/`lastRunSyncedAt`); add a stage **usage count** (definition scan). Everything else already exists. |
| Nav / links | Existing `…/pipelines` deep links still land on Browse. |

## Permissions

Unchanged: `canEditProject` → create/edit/delete/run/manage-stages; observers get a read-only Browse
(no New/Run/Delete), a read-only Editor, and a read-only Stage library.

## Open questions / decisions to confirm

1. **CI-status freshness** — `ResourceRef.status` is a synced snapshot. Do we (a) show it as-is with
   the `lastSyncedAt` time, (b) add a manual "refresh" that re-resolves the linked job, or (c)
   re-sync linked jobs when the browse loads (cost vs. freshness)? Recommend (a) + a light (b).
2. **Runs: link-out vs. a lightweight history** — start with **Open in CI** (link to the job). Worth
   persisting trigger records (user, time, returned build url) for an in-app "recent runs" list, or
   leave all history on Jenkins?
3. **Stage editor: dialog vs. page** — a dialog (consistent with the test-set editor) or its own
   route? The step-row UI is small, so a dialog likely suffices.
4. **Optional pipeline description** — add a one-line description field so browse cards read like the
   test-plan cards, or keep pipelines code-only (name + stages + CI status)?
5. **List-DTO enrichment scope** — OK to compute `stageCount` + the linked-CI summary + stage usage
   server-side (recommended), vs. client-side parsing/stitching?
6. **Stage-library placement** — a **tab on Browse** (recommended, matches test plans) vs. a separate
   route.

## Wireframes & layout detail

Low-fidelity sketches. Glyphs: `✓` success · `✗` failure · `◐` building · `~` unstable · `○` not
linked · `▾` dropdown · `⋮` overflow · `▤` table · `▦` cards.

### 1. Browse — Cards (default)

```
┌────────────────────────────────────────────────────────────────────────────────┐
│  Pipelines                                                       [ + New pipeline ]│
│  CI/CD definitions — linked to the Jenkins jobs that run them.                    │
│                                                                                   │
│  ┌ Pipelines ┐ ┌ Stage library ┐                                  ← MUI Tabs      │
│ ─┘           └──────────────────────────────────────────────────────────────────│
│  🔍 Search…              Last CI run ▾     Sort: Updated ▾              ▤ ▦        │
│  12 pipelines · ✗ 2 failing · ○ 3 not linked        ← health strip (click=filter) │
│                                                                                   │
│  ┌────────────────────────────┐ ┌────────────────────────────┐ ┌───────────────┐ │
│  │ [PL-3]  Build & deploy     │ │ [PL-7]  Nightly e2e        │ │ [PL-9] Lint   │ │
│  │ 4 stages                   │ │ 6 stages                   │ │ 2 stages      │ │
│  │ ✓ Success · synced 5m ago  │ │ ✗ Failure · synced 1h ago  │ │ ○ Not linked  │ │
│  │ ────────────────────────── │ │ ────────────────────────── │ │ ───────────── │ │
│  │ [ ▶ Run ]           [ ⋮ ]  │ │ [ ▶ Run ]           [ ⋮ ]  │ │ [ ▶ Run ] [⋮] │ │
│  └────────────────────────────┘ └────────────────────────────┘ └───────────────┘ │
└────────────────────────────────────────────────────────────────────────────────┘

⋮ menu:  Edit  ·  Open in CI  ·  ─────  ·  Delete
▶ Run disabled (tooltip "Link a Jenkins job in References first") when no job is linked.
```

### 2. Browse — Table (scale mode)

```
┌────────────────────────────────────────────────────────────────────────────────┐
│ 🔍 Search…    Last CI run ▾                              ▤ ▦   [ + New pipeline ] │
│ ───────────────────────────────────────────────────────────────────────────────│
│ Ref  ↕ │ Name             ↕ │ Stages ↕ │ Last CI run    ↕ │ Updated ↕ │   ⋮      │
│ ───────────────────────────────────────────────────────────────────────────────│
│ PL-3   │ Build & deploy     │    4     │ ✓ 5m ago         │ 2d ago    │ ▶  ⋮     │
│ PL-7   │ Nightly e2e        │    6     │ ✗ 1h ago         │ 5h ago    │ ▶  ⋮     │
│ PL-9   │ Lint               │    2     │ ○ not linked     │ 1w ago    │ ▶  ⋮     │
└────────────────────────────────────────────────────────────────────────────────┘
```

### 3. Editor (`/pipelines/:pipelineId`)

```
┌────────────────────────────────────────────────────────────────────────────────┐
│ ‹ Pipelines                                                                       │
│ ┌───────────────────────────────────────────────────────────────────────────────┐│
│ │ [PL-3]  Name [ Build & deploy            ]   [ ▶ Run ]      [ Visual | Code ]   ││
│ │                                                                                 ││
│ │ Agent [ Any agent ▾ ]                                                           ││
│ │ ┌ Stage 1  [ Checkout ]                              [ST-2 ⟳ ⤴ ⛓] ↑ ↓ 🗑 ┐     ││
│ │ │   [ checkout ▾ ] checkout scm                                    ↑ ↓ 🗑 │     ││
│ │ └───────────────────────────────────────────────────────────────────────┘     ││
│ │ ┌ Stage 2  [ Build ]                                            ↑ ↓ 🔖 🗑 ┐    ││
│ │ │   [ sh ▾ ] make build                                            ↑ ↓ 🗑 │    ││
│ │ │ [ + Add step ]  [ Clone from Gitea ]        ← plugin step picker         │    ││
│ │ └───────────────────────────────────────────────────────────────────────┘     ││
│ │ [ + Add stage ]   [ 🔖 From library ]                                           ││
│ │                                                                                 ││
│ │ [ 🗑 Delete ]                                                        [ Save ]    ││
│ └───────────────────────────────────────────────────────────────────────────────┘│
│ References                                                                        │
│  [ Jenkins job (runs this) · Gitea repo (builds) · work items it delivers … ]     │
└────────────────────────────────────────────────────────────────────────────────┘
```

### 4. Stage library tab

```
┌────────────────────────────────────────────────────────────────────────────────┐
│  ┌ Pipelines ┐ ┌ Stage library ┐                                  [ + New stage ]│
│ ───────────────┘               └─────────────────────────────────────────────────│
│  🔍 Search…                                            Sort: Updated ▾            │
│  Ref    │ Name              │ Steps │ Used by         │ Updated   │ Created by │⋮ │
│  ────────────────────────────────────────────────────────────────────────────── │
│  ST-2   │ Checkout          │   1   │ ▶ 4 pipelines   │ 3d ago    │ Alex       │⋮ │
│  ST-5   │ Docker build+push │   3   │ ▶ 2 pipelines   │ 1w ago    │ Sam        │⋮ │
│  ST-6   │ Notify Slack      │   1   │ — unused        │ 2w ago    │ Alex       │⋮ │
└────────────────────────────────────────────────────────────────────────────────┘

⋮ menu: Edit · Duplicate · Delete (warns with the usage count; linked stages keep their steps)
```

### 5. Stage editor (dialog)

```
  Edit ST-2                                        New pipeline
  ─────────────────────────────────────────       ─────────────────────────────
  Name [ Checkout                          ]       Name * [ Build & deploy     ]
  ⓘ Linked pipelines show this as changed
    until pulled.                                          [ Cancel ] [ Create ]
  Steps
  [ checkout ▾ ] checkout scm            ↑ ↓ 🗑
  [ + Add step ]   [ Clone from Gitea ]
                           [ Cancel ] [ Save ]
```

## Suggested build order (each shippable)

1. **Backend (small):** enrich the pipelines list with `stageCount` + the linked-CI summary
   (`lastRunStatus` / `lastRunUrl` / `lastRunSyncedAt`, read from the linked `job` reference) and a
   stage **usage count** (definition scan). No schema change.
2. **Browse page:** Pipelines tab as cards (name / stages / last CI run) with search + last-run
   filter + sort + health strip, Run/Open-in-CI/overflow actions, create dialog, empty state.
3. **Cards ⇄ Table toggle:** dense sortable table (reuse the test-plans browse table).
4. **Editor page:** extract `PipelineEditor` to `/pipelines/:pipelineId` (visual/code + plugin slots
   + references intact); create → dialog → editor; delete confirm + beforeunload guard.
5. **Stage library tab + stage editor:** the browse's second tab (list with usage) and a stage
   editor reusing the step-row UI; duplicate; delete-with-warning.
6. **Polish & verify:** mobile layout, a small unit test for the browse filter/sort, and (optional)
   a CI-status "refresh", or a pipeline description field if chosen.

## Later / separate features (out of scope here)

- **Persisted run history** — record each trigger (who, when, returned build url, later resolved
  result) to enable an in-app "recent runs" list and a real last-run time (rather than the linked
  reference's synced snapshot). This is a backend feature, not a UI restructure.
- **Live stage references** — make `ST-n` links expand live like test-set references (edit once,
  every pipeline updates) instead of the copy-with-back-link model. A bigger model change; the
  current push/pull is intentional for CI definitions.

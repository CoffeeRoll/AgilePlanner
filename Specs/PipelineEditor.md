# Pipeline Editor UI — Redesign Draft

> **Status:** Implemented - Ships as part of the Jenkins plugin.

## Status

**Implemented (Aug 2026)** across 6 phases — see git history (`Pipeline editor Phase N`). The UI is
now a browse-first flow: a Browse hub (cards ⇄ table, search / last-CI-run filter / sort / health
strip) with the shared stages on a second tab, and the editor on its own route. Everything below
reflects what was built.

**Key difference kept as designed:** pipeline runs are external (they execute on Jenkins), so "last
run status" is the last-synced status of the pipeline's linked CI `job` reference (not stored by us),
and there is **no in-app run-history page** — the run-history equivalent is **Run** (trigger) +
**Open in CI** (link out).

**Follow-up (implemented Aug 2026):** real use surfaced two problems — every pipeline showed the same
status, and status was stale until a page refresh — both because pipelines shared one Jenkins job.
The fix: **one Jenkins job per pipeline** (so a user can see a single pipeline's history in Jenkins),
plus server re-resolve-on-read + client poll/refresh for freshness. See the **"per-pipeline Jenkins
jobs"** section near the end of this doc.

**Other deferred items:** an optional pipeline **description** field (cards show name + stages + CI
status); refactoring the visual editor onto the shared `PipelineStepsEditor` (extracted for the stage
editor, but the visual editor kept its own inline rows to stay low-risk).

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
  **Revisited:** see "Live run visibility" at the end of this document, which keeps runs on Jenkins
  but stops treating "we do not own it" as "we cannot show it".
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

## Follow-up: per-pipeline Jenkins jobs — IMPLEMENTED (Aug 2026)

Real use surfaced two problems, and clarifying the actual goal reshaped the fix. **Both phases are
built** — Phase 1 (per-pipeline provisioning) and Phase 2 (freshness); see the phasing section.

**The goal (clarified):** a user should be able to open **Jenkins** and see the build history of a
*single* pipeline.

**Why the current model can't do that.** Jenkins groups builds by **job** — a job has one build
history, numbered per job, with no native way to filter to a subset *within* a job. Today the runner
(`JenkinsPipelineRunner.TriggerAsync`) pushes each pipeline's Jenkinsfile onto **one shared job** and
triggers it, so that job's history is every pipeline interleaved, and `job.lastBuild` is whoever ran
last. That directly causes the two reported bugs:
- **Issue 1 — every pipeline shows the same status:** the Phase-1 enrichment reads the shared job's
  last build, which is per-*job*, not per-*pipeline*.
- **Issue 2 — status is stale until refresh:** the browse renders a cached `ResourceRef.status`
  snapshot; nothing re-resolves or polls it.

**Decision: one Jenkins job per pipeline.** A shared job fundamentally can't give per-pipeline history
*in Jenkins*, so each pipeline gets its **own Jenkins job** (under a per-project folder). Then the
job's history *is* the pipeline's history — "Open in CI" lands on it — and Issue 1 is fixed for free
(each job has its own last build). This supersedes the earlier in-app build-tracking idea, which
would only have shown per-pipeline history *inside AgilePlanner*, not in Jenkins.

> **Permissions note (resolved):** provisioning and triggering already run **as the current user**
> (the runner acts with the caller's identity), so Jenkins enforces that user's permissions per
> request — a user without Job/Create simply can't provision, which is correct. The app's Jenkins
> identity is allowed to create jobs; we don't need extra in-app authorization for it.

### The model
- Each pipeline maps to its own Jenkins job, keyed on **immutable ids** so a rename never orphans the
  history — e.g. a **folder per project** (path from the project id; friendly display name) containing
  a job `PL-<number>` (the per-project number is stable and never reused). Falls back to a flat name
  (`agp-<project>-pl-<n>`) if the Folders plugin isn't present.
- The app **provisions** the job: on run (create-if-missing), ensure the folder + job exist
  (`createItem` with config.xml — the job is an inline "Pipeline script" holding the pushed
  Jenkinsfile, reusing today's `EnsureDefinitionAsync` config write), then trigger. Jobs whose config
  is managed outside AgilePlanner (SCM) keep today's "not synced" escape hatch.
- The per-pipeline job is recorded as the pipeline's linked `job` reference (auto-attached on
  provision), so the **existing reference graph, the Phase-1 status enrichment, and "Open in CI" all
  keep working** — and become correct, because each pipeline now links a *distinct* job. Manual
  job-linking in References is no longer required (it can stay as an override for external jobs).

### What changes
- **Runner (`JenkinsPipelineRunner`):** resolve THIS pipeline's job path, create the folder/job if
  missing, sync the definition, trigger, return that job's url. (Was: reconfigure one shared job.)
- **Provisioning inputs:** the runner needs the pipeline's id/number + project to derive the path;
  the trigger context already carries the definition and user identity.
- **No new tracking table needed.** History lives in Jenkins (the goal), and the browse's "last run
  status" reads the pipeline's own job. (The earlier `PipelineRun` table is dropped from the plan; an
  in-app recent-runs mirror is optional, not required.)

### Freshness (Issue 2) — implemented (see phasing Phase 2 for the as-built details)
Per-pipeline jobs make status *correct*, not *fresh*, so a freshness pass was added:
- **Server:** re-resolve a pipeline's linked-job status on read with a short **TTL** (bounds Jenkins
  calls), so opening the browse reflects the latest build.
- **Client:** after Run, optimistically show **Building** and **poll** the pipelines list (RTK
  `pollingInterval`, ~5–8s) while any pipeline is building; plus a manual **Refresh**.

### Decisions to confirm (for review)
1. **Job / folder naming:** folder per project (id-based path, project name as display) + job
   `PL-<number>` — confirm. (Keyed on ids so renames don't orphan history.)
2. **Folders plugin:** assume CloudBees Folders (very common); flat fallback name otherwise. OK?
3. **Delete lifecycle:** on pipeline delete, **leave** the Jenkins job (history preserved, orphaned)
   — recommended default — vs. delete it (with a confirm). A project setting later if wanted.
4. **Migration:** existing pipelines share one job; each provisions its own on next run and re-links
   to it. The old shared job's mixed history stays as-is (can't be split retroactively). Acceptable?
5. **Provisioning trigger:** create the per-pipeline job **lazily on first Run** (recommended, no
   Jenkins churn for drafts) vs. eagerly on pipeline create.

### Suggested phasing (each shippable)
1. **Backend — per-pipeline provisioning — ✅ IMPLEMENTED (Aug 2026):** the runner ensures the
   pipeline's folder+job (`createItem`), syncs the definition, and triggers it; the job is
   auto-attached as the pipeline's reference and its url stored on the pipeline. "Open in CI" and the
   status enrichment now read the pipeline's own job. **Fixes Issue 1 and delivers the goal
   (per-pipeline history in Jenkins).** As built:
   - New SDK surface: `PipelineRunContext` carries `ProjectId` + `PipelineNumber`; `IPipelineRunner`
     gains `ProvisionAndRunAsync(context, ct)` (Jenkins implements it; `TriggerAsync` kept but no
     longer used by the run endpoint).
   - Jenkins job path: folder **`agp-p{projectId}`** (CloudBees Folder) containing job
     **`PL-{number}`** — both keyed on immutable ids. The runner ensures each via `createItem` (GET
     existence → POST config.xml), reusing `EnsureDefinitionAsync` to keep an existing job's script
     current; a freshly created job is born with the definition inline.
   - **Folder config.xml gotcha (fixed):** the folder's `AllView` `<owner>` reference must climb
     **four** levels to the `Folder` element (`../../../..`: owner → AllView → views → folderViews →
     Folder). A shorter path leaves the view's owner null and Jenkins throws a `View.getOwner()` NPE
     on render ("An error occurred when retrieving jobs for this view"). Supplying an empty
     `<views/>` is **not** auto-populated on load, so the explicit `AllView` + `<primaryView>All` is
     required. Verified against a live Jenkins.
   - `POST /pipelines/{id}/run` now picks the first CI runner enabled for the project (no linked-job
     lookup), provisions+runs, then `AttachToPipelineAsync` + `SetJobUrlAsync` record the job.
   - New `Pipeline.JobUrl` column (migration `PipelineJobUrl`); browse enrichment prefers the ref
     matching `JobUrl` (`GetRefsByUrlsAsync`), unambiguous even if a legacy shared job is still linked;
     falls back to the manually-linked job for pipelines never run through provisioning.
   - Browse: **Run** is enabled for every pipeline (the job is created on first run); the run mutation
     now also invalidates the `Pipelines` list; empty-status states reworded ("Not run yet").
   - Not carried over from the proposal: no flat-name fallback for stacks without the Folders plugin
     (CloudBees Folders assumed); a manually-linked external job is no longer used as a run override.
2. **Freshness — ✅ IMPLEMENTED (Aug 2026):** **Fixes Issue 2.** As built:
   - Server: `PipelineService.GetByProjectAsync` re-resolves each pipeline's own-job status on read
     via `IResourceService.RefreshAsync` when the cached status is **building** (always) or older
     than a **10s TTL**. Sequential (shares the request DbContext); resilient (a CI hiccup leaves the
     last-known status). The read is now a read-through cache.
   - Client (`PipelinesPage`): after a Run, the pipeline is optimistically shown **Building** until
     the server reflects the run (job reports building, or its status re-resolved after launch); the
     list **polls every 6s** while any build is running (which also drives the server re-resolve);
     and a manual **Refresh** button re-fetches on demand.

## Later / separate features (out of scope here)

- **Persisted run history** — largely obviated by the per-pipeline-jobs proposal (each pipeline's
  history lives in its own Jenkins job). An in-app recent-runs mirror is optional if we later want
  history without leaving the app.
- **Live stage references** — make `ST-n` links expand live like test-set references (edit once,
  every pipeline updates) instead of the copy-with-back-link model. A bigger model change; the
  current push/pull is intentional for CI definitions.

---

# Live run visibility

## Status

Design. Nothing below is implemented. This section revisits the decision recorded above under "The
key difference: pipeline runs are external", which concluded there should be **no in-app run history
and no Runs page** because builds live on Jenkins.

That conclusion was right about ownership and wrong about consequence. Jenkins does own the run, and
nothing here changes that. But "we do not own it" was allowed to mean "we cannot show it", and those
are different claims. The goal is that **a user never opens the Jenkins UI unless they choose to** -
not that AgilePlanner becomes a CI server.

## Why

Today the pipelines feature ends at the moment it becomes interesting. A user edits stages in our
editor, presses Run, and is handed a link out. Everything they actually wanted to know - which stage
is executing, which failed, how long it took, what it printed - is on the far side of a context
switch into a tool with a different navigation model, a different permission prompt, and no idea
what a pipeline means to this project.

The editor already makes stages a first-class concept in our UI. A run is those same stages with
state attached, so showing it is not a new mental model; it is the one we already taught.

## What makes this feasible now

The Jenkins image already installs **`pipeline-stage-view`** (see `jenkins/plugins.txt`), which
exposes the Workflow API. That resolves the whole design constraint: per-stage status is available
over HTTP without adding anything to Jenkins, changing the Jenkinsfile, or asking a user to
configure something.

| Endpoint | Gives |
|---|---|
| `{jobUrl}/wfapi/runs` | Recent runs: id, name, status, start time, duration |
| `{jobUrl}/{n}/wfapi/describe` | One run's stages: name, status, duration, per-stage links |
| stage `_links.log` from `describe` | That stage's log text |

Status values are Jenkins' own vocabulary (`SUCCESS`, `FAILED`, `IN_PROGRESS`, `NOT_EXECUTED`,
`ABORTED`, `UNSTABLE`, `PAUSED_PENDING_INPUT`) and are mapped once, in the plugin, rather than
leaking into the UI.

## Scope

**In:** a live stage view for the current or most recent run, a short list of recent runs, per-stage
status and duration, per-stage logs, and an explicit "could not reach CI" state.

**Out, deliberately:** approving input steps, aborting, replaying, artifacts, and anything else that
writes to a build. Those are where Jenkins' own UI is genuinely better and where getting permissions
subtly wrong has real consequences. "Open in Jenkins" stays for them.

## Where this lives

**Entirely in `AgilePlanner.Plugins.Jenkins`.** Core gains no endpoint, no table, and no awareness
that stages exist. A feature this visible landing wholly inside a plugin is the claim the plugin
architecture makes, so this is a fair test of it.

It also means the run view exists only where the plugin is installed and enabled, which is correct:
a project with no CI should not have a pipeline run view at all.

## Data flow

Read-through, not stored. **No new database tables in v1.**

```
browser -> GET api/v1/pipelines/{id}/runs                              (plugin controller)
           GET api/v1/pipelines/{id}/runs/{buildNumber}
           GET api/v1/pipelines/{id}/runs/{buildNumber}/stages/{stageId}/log
        -> resolve the pipeline's linked `job` reference (existing resource graph)
        -> Jenkins wfapi
        -> mapped DTOs
```

Storing run history would mean owning a synchronisation problem - runs aged out by Jenkins'
retention, renumbered jobs, a build that finishes while nobody is looking - to gain nothing a user
asked for. Jenkins is the source of truth and it is online; read it.

**Trigger records are the one thing worth persisting later.** The earlier section notes that
recording who pressed Run, when, and the returned build URL would enable real in-app history. That
stays out of v1, but it is the natural second step and the only part that genuinely cannot be
recovered from Jenkins afterwards.

## Identity

Reuse what `TriggerAsync` already does: forward the caller's SSO bearer token, since Jenkins runs
against the same Keycloak realm, and fall back to the plugin's own credentials only when absent.

**A user who cannot see a job in Jenkins must not see its stages here.** Authorization belongs to
Jenkins, and proxying every read through a service account would quietly launder it. Project-level
access is still checked first, in our controller, exactly as the existing pipeline endpoints do.

## Freshness

Polling, not push. A build is a minutes-long thing and does not warrant a socket.

- **While a run is in progress:** poll every 3 seconds.
- **When the newest run has finished:** stop. Do not poll a page that cannot change.
- **On mount:** fetch once, so opening the page is immediate rather than up to one interval stale.
- **After three consecutive failures:** stop and show the unreachable state with a manual retry. A
  CI outage must not turn every open tab into a request generator.

RTK Query's `pollingInterval` supports this directly. The interval is a function of "is anything
running", not a constant.

## Degradation

The failure that matters is Jenkins being unreachable or slow, and it must never take the pipeline
page down with it.

- Stage data is **additive**: the editor and the pipeline list render fully without it.
- Unreachable CI shows a stated, non-alarming empty state naming what could not be read, plus retry.
  Not a spinner that never resolves, and not an error dialog.
- A pipeline with no linked job shows "not linked to CI", as today.
- A Jenkins without `pipeline-stage-view` degrades to the build-level status we already have, with a
  note saying so. **Detect that; do not assume the endpoint exists.**

## UI

**On the editor page**, beneath the stage editor: a horizontal strip of the current run's stages in
definition order, each showing name, state and duration. The strip aligns with the stages above it,
so the same row means the same thing whether you are editing or watching.

**Stage states** must read at a glance and must not rely on colour alone: pending, running,
succeeded, failed, skipped, aborted. Running gets motion; failed gets the only strong colour on the
page.

**Clicking a stage opens its log inline** - a drawer or expanding panel, not a new page, and not a
modal that hides the strip. This is the single feature that decides whether the Jenkins UI is
optional, because "which stage failed" is always immediately followed by "why".

**A runs list** shows the last handful for this pipeline: number, trigger time, who triggered it
where known, result, duration. Selecting one switches the strip to that run. Deliberately small -
orientation, not an audit log.

**"Open in Jenkins" stays**, less prominently. The goal is that it stops being the first thing
anyone clicks, not that it disappears.

## Testing

The existing suites are the wrong shape for this, and it needs three layers:

- **Status mapping** is a pure function over Jenkins' vocabulary. Table-driven tests in the plugin's
  own test project, including the values easiest to forget: `NOT_EXECUTED`,
  `PAUSED_PENDING_INPUT`, and an unrecognised string, which must map to something rather than throw.
- **The controller** wants what the plugin admin endpoints just got: an unauthenticated caller
  refused, a caller without project access refused, and a pipeline with no linked job answered
  cleanly rather than with a 500.
- **The unreachable path must be exercised deliberately.** A stubbed runner that times out, and an
  assertion that the page still renders. This is the branch most likely to be written once and never
  executed, and behaving well on a bad day is its entire purpose.

## Open questions

1. **Are `wfapi` stage ids stable within a run?** The log endpoint keys off them. Confirm before
   building navigation on them.
2. **How much log?** Stage logs can be enormous. Proposal: tail the last N KB with an explicit
   "open the full log in Jenkins", rather than streaming megabytes into a drawer.
3. ~~**Does the strip follow the definition or the run?**~~ Answered in "The run graph" below: the
   skeleton comes from the definition, every state comes from the run, and the definition is dropped
   entirely when it is newer than the run. A view of history must not be rewritten by an edit.
4. **Multi-branch and parameterised jobs** are not addressed here and likely need their own pass.

# The run graph

## Status

**Implemented**, in `AgilePlanner.Plugins.Jenkins`, with one part unverified against a real Jenkins -
see "Parallel stages" below.

| Piece | Where |
|---|---|
| Outline parsing and the merge (pure) | `jenkins/web/src/runGraph.ts` (+ `runGraph.test.ts`) |
| The drawing | `jenkins/web/src/StageGraph.tsx` |
| Polling, states, log panel | `jenkins/web/src/PipelineRunView.tsx` (was `RunStageStrip`) |

No backend change was needed: the definition and the run are both already on the page, so the merge
happens in the browser exactly as this proposed. Core was not touched.

This finishes what "Live run visibility" started, and answers its open question 3 - showing a stage
*before* it runs is precisely what that question was about.

## Why

The strip shipped, and it stops where the interest starts. A stage appears **only once Jenkins has
reached it**, because it is rendered from `wfapi/describe`, and that endpoint describes what has
happened rather than what is about to. So a run in its first thirty seconds is one tile in an empty
row, and the two questions anyone actually has - *how far along is this* and *what is left* - have no
answer on screen.

The shape people expect is Jenkins' own Blue Ocean view: the whole pipeline laid out left to right,
every stage present from the start, each node changing state in place. That is worth copying, and it
is unusually cheap to copy here for one reason: **we already know the whole pipeline.** The
Jenkinsfile is ours - `Pipeline.Definition`, generated from and parsed back into an ordered stage
list by `web/src/jenkinsfile.ts`. Blue Ocean has to discover a pipeline's shape from a running build;
we have had it since before anyone pressed Run.

## What changes

| | Today | Proposed |
|---|---|---|
| Stages shown | Only those the run has reached | Every stage, from the moment the run starts |
| Not-yet-run stages | Absent | Present, dimmed, "pending" |
| Layout | A wrapping row of tiles | Left-to-right graph with connectors |
| Parallel | Flattened into the same row | Drawn as branches - conditions below |
| Source of truth for state | The run | Unchanged. The run, always |

## The rule: skeleton from the definition, truth from the run

The two lists answer different questions. The definition knows every stage and their order and
nothing about what happened; the run knows what happened and nothing about what has not started.

So: lay out the definition, and overlay the run onto it. A definition stage with no run counterpart
is **pending**. A run stage with no definition counterpart is shown anyway, appended - the run is
never edited to fit the drawing.

**Never let the definition rewrite history.** The two disagree the moment somebody edits a
Jenkinsfile while a build is running, and then the skeleton describes a pipeline that build never
had. There is a cheap test for that, using data both sides already carry:

> If `pipeline.updatedAt` is later than `run.startedAt`, the definition did not produce this run.
> Fall back to the run's stages alone - today's behaviour - and say so quietly: "the pipeline was
> edited after this run started".

It covers the common case exactly and fails toward showing less rather than showing a plausible lie.
It is not airtight: an edit touching only a step's text also trips it, and being occasionally
over-cautious is the right direction for a fallback.

**Matching is by name, positionally.** Names repeat in real pipelines ("Test" once per branch), so
the merge walks both lists in order and consumes each run stage once. A dictionary keyed by name
would attach the second "Test" result to the first node.

## Where the merge happens

**In the browser, in the plugin's frontend.** The editor page already holds both halves - the parsed
`PipelineModel` and the run - and `jenkinsfile.ts` already does the parsing. Merging there needs no
new endpoint, no new DTO, and no backend change at all for the linear case.

The runs list page holds only the run. Run-only is a legitimate answer there: a list of historical
runs is about what happened.

## Parallel stages

Wanted, and the one part of this that is not free. Two obstacles, in order.

### 1. The editor cannot express parallel - SOLVED, by not asking it to

`jenkinsfile.ts` parses the canonical shape it generates and **returns null on `parallel`**, dropping
the editor into code-only mode.

**Built as a second, separate reader**: `parseStageOutline` in `runGraph.ts`, which extracts stage
names and parallel groupings and nothing else. `parseJenkinsfile` is untouched, so the editor still
refuses to round-trip what it cannot regenerate - a parser that accepts more than the generator can
write back is a parser that silently rewrites somebody's file. Drawing has no such constraint,
because it never writes.

One thing the tests caught immediately: in `stage('Verify') { parallel { ... } }` the wrapping stage
**runs nothing itself**. Drawn as its own column it sat there permanently pending, because no run
ever reports it. It labels the branch group instead.

**Authoring** parallel in the editor turns the stage list from a sequence into a tree and touches the
library, the reordering controls and the generator - so it got the separate spec this predicted:
["Authoring parallel stages"](#authoring-parallel-stages) at the end of this document.

### 2. What the run data says about branches - ANSWERED by a real build

Settled by running one, which is the only way it could have been:

**`wfapi` reports the branches as distinct, flat stages named after each branch, AND it reports the
container stage alongside them.** So of the three rows below, it is the second - with a wrinkle
nobody predicted, which is the container appearing in the same flat list as its own branches.

| If `describe` gives | Then |
|---|---|
| Branches as distinct stages with a parent or grouping field | Draw from it directly. Best case, nothing to add to Jenkins |
| **Branches as distinct stages, flat, no grouping** | **What happens.** Group them using the DEFINITION's structure, matching by name within each branch |
| Nothing usable | Draw branches from the definition and attach state only where a name matches |

### An unfinished stage is reported as SUCCESS

The second thing the captured payload showed, and the more dangerous one. Mid-flight, `wfapi`
describes a stage that has **not finished** like this:

```json
{ "name": "Test", "status": "SUCCESS", "durationMillis": -28, "pauseDurationMillis": -28 }
```

while the run itself is `IN_PROGRESS`. The status is simply wrong until the stage ends. Taken at
face value it meant every branch of a parallel group turned green the moment the FIRST one finished,
then corrected itself later - which is exactly how it was reported.

**The negative duration is the signal, not the status.** A finished stage never has one, so keying on
it cannot misfire on a stage that really did succeed, and it is checked in `WorkflowApiReader` where
Jenkins' vocabulary is already the only thing allowed to leak. The status is overridden only while
the run can still change; on a finished run a negative duration is clock nonsense, and what Jenkins
reported is still the best answer available.

Elapsed time for a running stage is computed from **Jenkins' own clock** - the run's start plus its
reported duration - never from this server's, which drifts against it.

Pinned by `InFlightStageTests`, built from the captured payload rather than a constructed one.

### The container appearing in the list

The container being reported caused a separate bug, worth recording because the two halves were each
individually right:

- `parseStageOutline` REMOVES the container from the columns and makes it the group's label, because
  a container runs nothing and drawn as its own column it sat permanently pending.
- `buildRunGraph` appends any run stage the definition does not have, because a post step or a stage
  from a shared library should not vanish.

Together, the container matched no column, fell through to the append rule, and was drawn as an
extra stage **after** everything else - so a pipeline looked like it had one more stage than it did
and had run out of order. The merge now consumes container names explicitly, after the columns have
resolved so a real stage sharing a name still gets first claim, and before the append sweep. Pinned
by `runGraph.test.ts`, "the container stage a run reports".

**Blue Ocean's own REST API is not available.** It exposes exactly the node graph this wants, but the
`blueocean` plugin is **not installed** - `plugins.txt` carries `workflow-aggregator` and
`pipeline-stage-view` only. Adding it means a heavier Jenkins image and a new dependency for every
deployment, to draw a diagram. Revisit only if the captured payload shows `wfapi` cannot express
branches at all.

## Drawing it

**No graph library.** A pipeline is a series of columns that sometimes splits into rows, not a
general graph, and this repository pins its dependency tree deliberately (CodeStandards 3.4). CSS
grid for layout, inline SVG for the connectors.

```
   +---------+    +---------+    +---------+    +---------+
   | Build   |--->| Test    |--->| Package |--->| Deploy  |
   |  ok 42s |    |  .. 1m12|    |  pending|    |  pending|
   +---------+    +---------+    +---------+    +---------+

   with a parallel block:

                  +----------------+
             +--->| Unit     ok 30s|----+
   +--------+|    +----------------+    |    +---------+
   |Build ok|+                          +--->| Package |
   +--------+|    +----------------+    |    +---------+
             +--->| Integration ..|-----+
                  +----------------+
```

- **State is never colour alone**: every node carries a glyph and a text label, as the strip already
  does. Failed is the only strong colour on the page.
- **Running gets motion**, and is the only thing that moves.
- **The graph does not reflow as stages complete.** Every node exists from the first render, so
  progress reads as state changing in place rather than tiles appearing - which is the whole point.
- **Long pipelines scroll horizontally** in their own container, with the running stage scrolled into
  view once, on first sight. Not on every poll: yanking the viewport every three seconds while
  somebody is reading a log is worse than being slightly out of view.
- **Clicking a node opens its log below**, exactly as today. That is what makes the Jenkins UI
  optional and it does not change.

## Scope

**In:** the full-skeleton graph for linear pipelines, pending state, the merge and its staleness
fallback, parallel *rendering* subject to the investigation above, horizontal scrolling, and the
existing log panel unchanged.

**Out:** authoring parallel in the editor (its own spec), parallel nested inside parallel (draw the
outer level, flat list within), matrix builds, and anything that writes to a build - still Jenkins'.

## Testing

- **The merge is a pure function** over (definition stages, run stages) and should be written as one,
  beside `jenkinsfile.ts` with its own test file, as `pipelineBrowse.ts` already is. The cases that
  matter: no run yet, run shorter than the definition, run longer than the definition, repeated stage
  names, and the stale-definition fallback.
- **The parallel parser gets the captured payload** as a fixture, matching how `WorkflowApiReader` is
  already tested offline.
- **The empty and unreachable states keep their tests.** This turns "nothing has started yet" from a
  blank into a rendered skeleton, which is a new path for a state that used to show nothing.

## Open questions

1. ~~**What does `wfapi/describe` say about parallel branches?**~~ **Answered by a real build:**
   branches come back as flat, distinct stages named after each branch, and the container stage comes
   back beside them. See "What the run data says about branches" above.
2. **Is `pipeline.updatedAt` a good enough staleness signal?** It moves when a step's text changes,
   not only when the stage list does, so it will sometimes suppress the skeleton unnecessarily. A
   stage-list hash recorded with the run would be exact - and needs somewhere to store it, which v1
   deliberately does not have.
3. **Does the runs list page get the graph too?** Proposal: yes for the selected run, run-only, since
   a historical run's shape is whatever it was.
4. **How wide is too wide?** A twelve-stage pipeline on a laptop is a scrollbar. Decide whether nodes
   shrink, wrap, or scroll before somebody reports it.

---

# Authoring parallel stages

## Status

**Implemented.** The model, generator and parser are in `jenkinsfile.ts`; the node operations are in
`pipelineNodes.ts` (pure, tested separately from the UI); the editor renders and edits groups in
`PipelineEditor.tsx`; the browse count follows the leaf rule in `PipelinesPage.tsx`.

This is the spec the "Parallel stages" section above deferred when it said authoring "turns the stage
list from a sequence into a tree" and needs its own document.

## Why

Two stages that do not depend on each other should not queue behind one another. Lint and unit tests,
or the same suite on two platforms, are the ordinary cases, and on a pipeline of any size they are
most of the wall-clock time. Today the only way to express that here is to abandon the visual editor
and hand-write Groovy, which is a cliff rather than a step.

## What changes in the model

The stage list becomes a list of two kinds of thing:

```ts
export type PipelineNode =
  | { kind: "stage"; stage: PipelineStage }
  | { kind: "parallel"; name: string; failFast: boolean; branches: PipelineStage[] };

export interface PipelineModel {
  agent: string;
  nodes: PipelineNode[];   // was: stages: PipelineStage[]
}
```

**A discriminated union rather than an optional `branches` on `PipelineStage`**, because declarative
Jenkins requires a stage to have *either* `steps` *or* `parallel` and never both. A shape that can
represent the illegal state is a shape somebody eventually constructs, and the generator would then
have to decide what it meant. The union makes it unsayable.

`PipelineStage` itself gains one optional field, `agent` - see below.

**A pipeline with no parallel groups must generate byte-identical output to today.** Definitions are
stored as text and compared for staleness (`pipeline.updatedAt` drives the run graph's skeleton
suppression), so a model change that reformats every existing Jenkinsfile would mark every pipeline
edited and suppress every skeleton once. The migration is a pure re-nesting of the same list.

## The shape it generates

```groovy
stage('Verify') {
    parallel {
        failFast true
        stage('Unit tests') {
            agent { label 'linux' }
            steps {
                sh 'make test'
            }
        }
        stage('Lint') {
            steps {
                sh 'make lint'
            }
        }
    }
}
```

`failFast true` is emitted only when set. The per-branch `agent` line is emitted only when the branch
overrides the pipeline's agent.

## The parser rule does not change

`parseJenkinsfile` still accepts **only what the generator writes**, and still returns null on
anything else so the editor falls back to code-only rather than rewriting somebody's file. Parallel
stops being a null case; these remain null cases:

| Construct | Why it stays out |
|---|---|
| `parallel` nested inside a branch | Declarative forbids it outright |
| `stages { }` inside a branch (sequential stages within a branch) | Declarative allows it; this editor does not model two levels of nesting, and one level is where the value is |
| `when`, `post`, `options` on a branch | Same reason they are out on a sequential stage today |
| `matrix` | A different feature that happens to run things in parallel |

None of these are new limitations. They are the existing rule applied to a larger canonical shape.

## The workflow

The editor reorders with **up/down buttons, not drag and drop** (`PipelineEditor.tsx`). That is worth
keeping rather than replacing: it is already keyboard-reachable, and a drag-only grouping gesture
would make the one genuinely new interaction here the one nobody can perform without a mouse. Every
action below is a button.

### 1. Making two stages run in parallel - the common path

People rarely set out to build a parallel group. They notice, later, that two stages are independent.
So the primary entry point is on the stages that already exist:

```
+---------------------------------------------------------------+
| [x] Unit tests            [lib ST-2]        ^  v  [ Delete ]   |
| [x] Lint                                    ^  v  [ Delete ]   |
| [ ] Package                                 ^  v  [ Delete ]   |
+---------------------------------------------------------------+
|                        [ Run 2 selected stages in parallel ]   |
+---------------------------------------------------------------+
```

Selecting two or more **adjacent** stages offers "Run in parallel", which wraps them in a group at the
position of the first. Adjacency is required because a group occupies one position in the sequence:
grouping stages 1 and 3 would silently move stage 3 before stage 2 and change what runs when.

When the selection is not adjacent the action is offered but explains itself rather than
disappearing - a disabled control with no stated reason is a thing this UI has already decided
against elsewhere:

> Select stages that are next to each other. Grouping 1 and 3 would move 3 ahead of 2.

### 2. Adding a group from scratch

"Add parallel group" sits next to "Add stage" and creates a group with two empty branches - two,
because a group with one branch is a sequential stage with extra words, and starting at the useful
shape saves a step.

### 3. Inside a group

```
+-----------------------------------------------------------------+
| Verify                                      ^  v  [ Delete ]     |
| Runs its branches at the same time. The group itself runs        |
| nothing.                                                         |
|   [ ] Fail fast - stop the others when one fails                 |
|                                                                  |
|   +-- Unit tests ------------------------ ^ v [x] ------------+  |
|   |  Agent: (inherit)                                         |  |
|   |  sh   make test                                           |  |
|   +-----------------------------------------------------------+  |
|   +-- Lint ------------------------------ ^ v [x] ------------+  |
|   |  Agent: (inherit)                                         |  |
|   |  sh   make lint                                           |  |
|   +-----------------------------------------------------------+  |
|                                                                  |
|   [ Add branch ]  [ Insert from library v ]  [ Run in sequence ] |
+-----------------------------------------------------------------+
```

A branch is a stage: the same editor, the same step rows, the same library insertion. That is the
main reason to model branches as `PipelineStage` rather than a new type - the stage library keeps
working inside groups with no changes, and the `// shared: ST-2` marker round-trips exactly as it
does now.

The up/down buttons on a branch reorder within the group. They do **not** move a branch out of it;
that is a separate, explicit action, because parallel branches have no meaningful order and shuffling
them is a different intent from unnesting one.

### 4. Moving a stage in or out

- **Out:** "Move out of group" on a branch places it immediately after the group as a sequential
  stage. After rather than before, because a branch being unnested usually depended on something and
  the safe default is later, not earlier.
- **In:** "Move into group" on the sequential stage directly above or below a group appends it as a
  branch. Only its neighbours, for the adjacency reason above.

### 5. Ungrouping

"Run in sequence" replaces the group with its branches, in the order they are listed.

**This is the one lossy direction and it must say so**, because parallel has no order and sequence
does - the editor is inventing information:

> Verify's 2 branches become 2 stages, running one after another in the order shown: Unit tests, then
> Lint. Reorder them first if that is not what you want.

A group whose branches carry per-branch agents warns additionally, since those agents survive
ungrouping and a sequential stage with its own agent is legal but rarely intended.

### 6. Deleting

Deleting a group deletes its branches, and the confirmation names them. Deleting the last branch of a
group converts the group back to a sequential stage rather than leaving an empty `parallel` block,
which Jenkins rejects.

## The container stage runs nothing

`stage('Verify') { parallel { ... } }` has no steps of its own - the wrapping stage exists because
declarative requires a name for the group. The run graph learned this the hard way: drawn as its own
column it sat permanently pending, because no run ever reports it, and it now labels the branch group
instead.

The editor should say the same thing in the same words, once, on the group (see the wireframe above).
A container with a "Steps" section that cannot be used would invite exactly the wrong mental model.

## Per-branch agent

Included in v1, and worth stating why, since it is the obvious thing to cut:

**running the same work on two agents is one of the two reasons people reach for parallel at all.**
Without it, half the feature's audience still has to hand-write Groovy, and the visual editor has
gained a control that does not solve their problem. The cost is small and mostly already paid: the
parser already reads `agent any`, `agent none` and `agent { label '...' }` at the top level, and the
change is to accept the same line inside a branch stage before its `steps` block, plus one field in
the stage editor.

Default is "inherit", which emits nothing and keeps output identical for anyone not using it.

## Validation

| Situation | Behaviour |
|---|---|
| Group with one branch | Allowed, warned: "Verify has one branch, so it runs no differently from a normal stage." |
| Group with no branches | Prevented - deleting the last branch converts the group to a stage |
| Two branches with the same name in one group | Blocked. Jenkins keys branches by name, and the run graph attaches state by name, so a duplicate is ambiguous in both places |
| A branch name repeated elsewhere in the pipeline | Allowed, warned. `buildRunGraph` consumes name matches in order, so it survives, but the run view becomes harder to read |
| A branch with no steps | Allowed, as for a sequential stage. Jenkins accepts an empty `steps` block |

## What the run graph does with this

Nothing new - it already draws groups, and this makes the definition it reads more likely to be one
it understands.

Once `parseJenkinsfile` handles parallel there will be two parsers that both understand it, and they
should **stay separate**. `parseStageOutline` is lenient because drawing a pipeline nobody can edit is
still useful; `parseJenkinsfile` is strict because it writes. Collapsing them would force one of those
two to change its mind, and the strict one is not the one that should give.

## Testing

- **Round-trip is the property that matters**: generate then parse then generate is stable for every
  model, including groups, `failFast`, per-branch agents and library markers. `jenkinsfile.test.ts`
  already works this way.
- **A pipeline with no groups generates byte-identical output to the current version.** Pin it against
  a stored sample, because the failure is invisible in behaviour and shows up as every pipeline being
  marked edited.
- **Ungroup ordering** is a stated guarantee, so it gets a test rather than being left to the UI.
- **The illegal states**: a stage with both steps and branches cannot be constructed - a compile-time
  property of the union, worth one type-level assertion so a later refactor cannot quietly widen it.

## Out of scope

- **Nested parallel** and **sequential stages inside a branch** - see the parser table.
- **`matrix`** - it generates combinations rather than expressing independence, and needs its own UI.
- **Per-branch `when` / `post`** - out on sequential stages today too; if they arrive, they arrive for
  both at once.
- **Dynamic parallel** (a `script` block building a map of closures) - not expressible in a visual
  editor, and correctly falls to code-only mode.

## Decisions taken

**Nothing is ever reordered on the user's behalf.** "Run in parallel" is offered only on adjacent
stages; a non-adjacent selection gets the explanation, not a helpful shuffle. The same rule governs
"Move into group", which is why it is restricted to a group's immediate neighbours. Reordering
somebody's pipeline to make a gesture work changes what runs when, and the convenience is not worth
a surprise in a file people rely on.

### The browse table counts stages that RUN

`PipelinesPage.tsx` shows a sortable "Stages" column, and `stageCount` has two paths: the parsed model
when `parseJenkinsfile` succeeds, and a `/stage\s*\(/g` count when it does not.

Groups would split those two paths apart. A hand-written parallel pipeline falls to the regex today
and counts **the container and every branch**; once the visual editor understands parallel, the
parsed path would count a whole group as **one**. The same file would report a different number
depending on whether the editor happened to understand it, which is the worst of both.

**The rule: count leaf stages - the ones that actually run - and never the container.** It matches
what the editor shows, and it matches the fact the run graph already had to learn, that a container
stage runs nothing and no run ever reports it.

| Pipeline | Count |
|---|---|
| Build, Test, Deploy | 3 |
| Build, [Unit \| Lint], Deploy | 4 |
| Build, [Unit \| Lint \| E2E] | 4 |

Both paths can honour it. The parsed path sums stages and branches, skipping containers. The regex
fallback subtracts one per `parallel {`, because each parallel block is wrapped in exactly one
container stage:

```
leaves = count(/stage\s*\(/g) - count(/parallel\s*\{/g)
```

That is exact for the canonical shape and right for ordinary hand-written declarative, which is as
good as a regex over Groovy can be - and it is a closer answer than today's, which silently counts
containers as work.

### A new group is called "Group N"

Both entry points name the container, matching the editor's existing "Stage N" and "Branch N". An
empty name is not a neutral default: it generates `stage('')`, which is not a pipeline Jenkins will
run, so the field starts filled and the editor warns if somebody clears it.

**The number skips what is already taken rather than counting groups.** `Stage ${length + 1}` - the
existing convention for stages - produces a duplicate as soon as anything has been deleted, and a
duplicate matters more here: this name lands on the container stage, and the run graph attaches
state by matching stage names. Comparison ignores case and surrounding space, and considers every
name in the pipeline, not just other groups.

## Open questions

*(none outstanding for this section)*

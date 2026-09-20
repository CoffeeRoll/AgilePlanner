# Task import and export

> **Status:** Implemented - In the first-pass scope described in the spec.

## Status

**Implemented**, in the first-pass scope described under [Scope](#scope): both export modes over the
five scopes below, and a single-request import with a preview. What is deliberately *not* built is
listed there too, and the batching protocol under [Size](#size-and-the-exportimport-asymmetry)
remains a design.

| Piece | Where |
|---|---|
| The document | `AgilePlanner.Dtos/Planner/TaskExportDtos.cs` |
| Resolution rules (pure) | `ApiService/Services/ImportResolver.cs` |
| Export | `ApiService/Services/TaskExportService.cs` |
| Import (preview and apply) | `ApiService/Services/TaskImportService.cs` |
| Endpoints | `ApiService/Controllers/TaskTransferController.cs` |
| Export dialog, import dialog | `WebReact/src/components/transfer/` |

Where the code decided something this document left open, it is recorded in
[As built](#as-built) rather than quietly diverging.

## Why

A project's work items are the one thing in AgilePlanner that cannot currently leave it. There is no
backup a team can take themselves, no way to move a body of work into a different project, and no
way to seed a new project from an existing one. Everything else - plugins, settings, catalogs - is
either reproducible or configured; the tasks are the part nobody can recreate.

## What "portable" has to mean

The hard part is not writing JSON. It is that **a work item is almost entirely references**: to a
sprint, an epic, a parent, a workflow state, a card type, an assignee, other cards, external
resources, and per-plugin data. Every one of those is a database id that means nothing in another
project and less in another deployment.

So the format is built on one rule:

> **Nothing in an export refers to a database id. Everything refers to a natural key that a human
> could read, and the importer resolves those against the target.**

That is what makes an export from one project importable into another, and it is also what makes the
file reviewable before anyone trusts it.

## The document

A single JSON file. Not a zip in the first pass - there are no attachments yet, and a plain file is
diffable, greppable and obviously safe to look at before importing.

```jsonc
{
  "schema": 1,
  "exportedAt": "2026-08-11T09:12:00Z",
  "exportedFrom": { "projectKey": "AGP", "projectName": "AgilePlanner" },  // provenance, and
                                                                          // identity for replace
  "mode": "full",                        // or "minimal"

  // What produced the plugin data, so an importer missing one knows what to install.
  "plugins": [{ "key": "triage", "name": "Triage", "version": "2.0.0", "hasData": true }],

  // The vocabulary the items below refer to, so the importer can map rather than guess.
  "definitions": {
    "cardTypes":      [{ "name": "Bug", "kind": "Bug" }],
    "workflowStates": [{ "name": "In Progress", "category": "InProgress" }],
    "sprints":        [{ "name": "Sprint 14", "startDate": "...", "endDate": "..." }],
    "linkTypes":      [{ "forward": "blocks", "reverse": "blocked by" }]
  },

  "items": [
    {
      "ref": "AGP-42",              // identity WITHIN this file, and nowhere else
      "title": "Login fails on Safari",
      "body": "...",
      "type": "Bug",                // by name, into definitions
      "state": "In Progress",
      "assignee": "joe@example.com", // by email: the one user key that survives a move
      "storyPoints": 3,
      "startDate": null,
      "dueDate": "2026-08-20",
      "tags": ["auth", "browser"],
      "parent": "AGP-40",           // refs inside this file only
      "epic": "AGP-7",
      "sprint": "Sprint 14",
      "createdAt": "...",
      "createdByName": "Joe",       // attribution as TEXT, not a user reference
      "comments": [
        { "author": "Joe", "createdAt": "...", "body": "..." }
      ],
      "links": [
        { "type": "blocks", "to": "AGP-51" }
      ],
      "resources": [
        { "provider": "gitea", "kind": "branch", "uri": "...", "url": "...", "title": "..." }
      ],
      "pluginState": {
        "triage": { "severity": "High", "outcome": "Accepted" }
      }
    }
  ]
}
```

`ref` deserves emphasis: it is the item's identity **inside the file**, used so links and parents can
point at each other. It is not a claim on the target's numbering. An import into a project that
already has forty items produces new numbers, and every internal reference is remapped.

## Resolving on import

Each reference kind has a different failure mode, and each needs a decided answer rather than a
default:

| Reference | Resolved by | When it does not exist in the target |
|---|---|---|
| Card type | Name | Fall back to the project's default type, and say so |
| Workflow state | Name, then category | Fall back to the project's first state in the same category |
| Sprint | Name | Import unassigned - creating sprints silently would invent schedule |
| Assignee | Email | Import unassigned, and list who was dropped |
| Parent / epic | `ref` within the file | Dropped if the target item is not in the file |
| Link | `ref` within the file | Dropped, and counted |
| Link type | Forward name | Fall back to a plain relates-to link |
| Resource ref | Provider + uri | Kept as-is; it is an external URL and portable by nature |
| Plugin state | Contributor key | See below |

**Nothing is created implicitly.** An import that invents sprints, workflow states or users to make
itself fit is an import that quietly reshapes the target project. Every unresolved reference degrades
to something safe and appears in the report.

## Plugin data

`pluginState` is namespaced by contributor key already, which makes it exportable without core
knowing what any of it means. Two rules on the way in:

- **Only for plugins installed AND enabled in the target project.**
- **Filtered against the contributor's declared fields**, exactly as the editor's writes are. An
  import is a client-supplied payload; it must not be a way around the rule that a plugin can only
  store the fields it declared.

**Data for a plugin that is not installed defaults to being dropped, but the user is told and can
override.** Dropping silently loses work somebody did; keeping silently stores data no installed
code has declared. Neither is safe as a silent default, so it is a question in the preview with
"drop" pre-selected. Kept data is still filtered the moment the plugin arrives, so an override
cannot smuggle in fields the plugin never declared.

### The plugin manifest

Every export carries the plugins that produced its data:

```jsonc
"plugins": [
  { "key": "triage",  "name": "Triage",  "version": "2.0.0", "hasData": true  },
  { "key": "jenkins", "name": "Jenkins", "version": "2.0.0", "hasData": false }
]
```

This is what turns "plugin data for jenkins was dropped" into something a person can act on: the
preview can say *which plugin, at which version*, so they can install it and import again. Without
it the file knows what it lost and cannot say what would recover it.

`hasData` distinguishes "this plugin was installed where the export came from" from "this plugin
actually wrote something on these items", which is the difference between a suggestion worth acting
on and noise.

Resource references are trickier than they look: the URL is portable, but a Gitea branch exported
from one deployment points at *that* Gitea. Importing keeps the reference and lets it resolve or
fail on its own - the alternative is dropping the most useful links in the file.

## Export modes

Not every export is a backup. Two modes, because they answer different needs and the difference is
how many decisions land on whoever imports the file.

### Minimal - "just the tasks"

**Type, title, description, and optionally links.** Nothing else: no sprint, no assignee, no state,
no plugin data, no comments.

The point is an import with nothing to decide. A minimal file resolves against any project because
it barely refers to anything - the preview has no "needs attention" section, and the result is a
list of tasks in the target's default state. This is the right export for seeding a new project,
handing work to another team, or getting tasks out to edit in bulk.

Type and title are always present in every mode. A task with no title is not a task, and a type is
required to create one.

### Full - "a backup"

Everything in the schema: state, sprint, epic, parent, assignee, tags, dates, points, comments,
links, resources and plugin data. This is the mode that restores a project.

### Later: advanced

A field picker - choose exactly which fields and which plugins' data to include. Deferred because
the two modes above cover the actual needs, and a picker is a lot of UI for the space between them.
Worth building when someone wants a shape neither mode gives.

## Scope

**First pass:** the two modes above, over the item data described in this document.

**Not in the first pass**, each for a reason:

- **Attachments** - needs a container format and a size story.
- **History and audit** - the audit trail is attribution for actions taken in *this* deployment;
  importing it would fabricate a record of things that did not happen here.
- **Archived and deleted items** - exportable later behind a flag; including them by default makes
  every export bigger and most of them are not wanted.
- **Board layout, columns, swimlanes** - project configuration rather than tasks. Worth its own
  feature; conflating them makes both harder.
- **Test plans, requirements, pipelines** - separate entities with their own graphs.

## Collisions

An import into a project that already has work has to answer "is this the same thing?" for three
kinds of item, and the honest answer differs sharply between them.

### Sprints and epics: match by name

Both are **containers with deliberately chosen names**. "Sprint 14" and "Checkout rewrite" are
named by a person to mean something, and two of them in one project is a mistake rather than a
coincidence. Matching by name is right, and the default is to **join the existing one** rather than
create a second.

**Joining an existing sprint changes its scope, and that must be said out loud.** A sprint with 20
points committed that gains 14 imported points is a different sprint. The preview states the change
per sprint, and the import records it as a scope event exactly as adding work by hand does - the
sprint's history should not have a gap where an import happened.

### Tasks: do NOT match by title

This is the one place I would push back on the instinct, because task titles collide honestly.
"Update documentation", "Fix flaky test", "Add logging" recur across years and are genuinely
different work. Treating same-title as same-task would silently merge unrelated items, and merging
is the one mistake here that cannot be undone by deleting something.

So: **tasks default to creating new items**, and matching is opt-in per import with the matched
pairs shown before anything happens. When a file came from an export of the same project it carries
`exportedFrom.projectKey` and each item's original `ref`, which is a far better identity than a
title - and when the target IS that project, matching on it is safe and can be the default.

| Situation | Default |
|---|---|
| File exported from THIS project, item ref still exists | Offer replace, pre-selected |
| File exported elsewhere, title matches an existing task | Create new; matching offered, not assumed |
| No match | Create new |

### Replace, when chosen

Replace overwrites the fields present in the file and leaves the rest alone, so a minimal export
used to bulk-edit titles and descriptions does not blank out sprint, assignee and points that it
never carried. That makes **export, edit, re-import a supported round trip** rather than a
destructive one.

Comments are appended, never replaced - a comment is a record of someone saying something, and an
import should not be able to delete it.

## Size, and the export/import asymmetry

A hard cap on import that export can exceed is a trap: the product would produce files it refuses
to accept. Whatever limit exists has to bind **both ends**, and the export UI has to say when a
selection will produce something the importer will not take.

The limit should be a **count of items, not a byte size**. Bytes vary with description length and
comment volume, so a byte cap rejects unpredictably; a count is something the export screen can show
before the download ("318 items") and a person can reason about.

### Batching, and why the first phase is the interesting one

The suggestion of an interactive, batched import is right, and the natural split is the one the
format already has:

1. **Definitions and decisions.** Vocabulary, sprints, epics, collision choices, plugin data
   handling. Small, one request, and the phase where every question is answered. It returns a plan
   the client holds.
2. **Items, in batches.** Mechanical - the decisions are already made - so batches carry the plan's
   id and stream through at whatever size is comfortable. Each batch is its own transaction, and the
   response says what it created so the client can report progress and resume.

That keeps the interactive part in one place instead of scattering questions through a long upload,
which is the failure mode of doing it purely chunk-by-chunk: a question arriving at batch ７ of 12
is a question about work already half-done.

**What phase 2 must not do is leave a half-import with no record.** Either the plan tracks which
batches landed so an interrupted import can resume or be rolled back, or the whole thing is one
transaction and the batching is only about request size. The first is more work and the better
answer for large files; the second is fine at the sizes this will actually see. **Deciding which is
the largest open question in this document**, and it is worth prototyping before committing.

For a first pass, a single-request import with a generous item cap covers the real cases, and the
two-phase shape above is what it grows into. Building the plan/batch protocol first would be
designing for a file nobody has yet.

## The flows

Export is a download. Import is a **preview and confirm**, matching how plugin installs already
work here: nothing is written until someone has seen what will happen.

### Where export lives

Exporting should never require selecting tasks by hand. Every place that already means "this set of
work" gets an export action:

| Place | Exports |
|---|---|
| Planning tab, `...` menu on a bucket | That bucket: backlog, one sprint, or one epic |
| Search page | **Every item matching the query**, not the page on screen |
| Project settings | The whole project |

An epic's export carries the epic itself alongside its work. Without it every item's `epic` ref
points outside the file and is dropped on the way in, which turns "export this epic" into "export a
pile of tasks that used to belong to something".

The search case is the one to get right, and the trap is that the page is paged. Exporting what is
displayed would produce a file that silently depends on where someone had scrolled to, so the export
re-runs the query server-side and takes all of it. The button says how many that is before it
starts.

### Export dialog

```
+---------------------------------------------------------------+
| Export - Sprint 14                            23 items         |
|                                                                |
| Mode                                                           |
|   (o) Full           everything, for a backup or a move        |
|   ( ) Minimal        type, title, description only             |
|       [x] include links between exported tasks                 |
|                                                                |
| Included (full mode)                                           |
|   [x] Comments   [x] Links   [x] Plugin data   [x] Resources   |
|                                                                |
| Minimal exports import with nothing to decide. Full exports    |
| restore a project.                                             |
|                                                                |
| The file contains no project assignment, so it can be          |
| imported into any project.                                     |
|                                                                |
|                                  [ Cancel ]  [ Export JSON ]   |
+---------------------------------------------------------------+
```

### Import: choose a file

```
+---------------------------------------------------------------+
| Import tasks into AgilePlanner (AGP)                           |
|                                                                |
|   [ Choose file... ]  agileplanner-tasks-2026-08-11.json       |
|                                                                |
|   Exported 11 Aug 2026 from "AgilePlanner" (AGP)               |
|   142 tasks, 88 comments, 34 links                             |
|                                                                |
|                                  [ Cancel ]  [ Preview ]       |
+---------------------------------------------------------------+
```

### Import: preview, which is where the decisions are

```
+---------------------------------------------------------------+
| Preview - nothing has been imported yet                        |
|                                                                |
| 142 tasks will be created as AGP-319 to AGP-460                |
|                                                                |
| Sprints and epics                                              |
|   Sprint 14      exists here    join it     +14 pts (20 -> 34) |
|   Sprint 15      new            create                         |
|   Checkout       exists here    join it     +6 tasks           |
|                                     [ change ]                 |
|                                                                |
| Tasks                                                          |
|   138 new                                                      |
|     4 have the same title as an existing task                  |
|       -> creating new copies      [ review these 4 ]           |
|                                                                |
| Plugin data                                                    |
|   triage     installed 2.0.0     import                        |
|   jenkins    NOT installed       (o) drop  ( ) keep for later  |
|              Install Jenkins 2.0.0 to use this data.           |
|                                                                |
| Needs attention                                        3 items |
|   ! State "Awaiting QA" -> "In Progress" (same category)       |
|   ! 3 assignees are not members here -> unassigned             |
|   ! 2 links point outside this file -> dropped                 |
|                                                                |
|                        [ Cancel ]  [ Import 142 tasks ]        |
+---------------------------------------------------------------+
```

Three things this screen is doing that the first draft did not:

- **Sprint scope changes are stated as arithmetic**, not as a note. "+14 pts (20 -> 34)" is the
  thing a team lead needs to see before agreeing.
- **Same-title tasks are surfaced but not merged.** The default is visible, the count is small
  enough to review, and reviewing is one click rather than the price of importing.
- **The absent plugin names its version**, so "drop" is an informed choice and "install this and try
  again" is available without leaving to go hunting.

### Result

```
| Imported 142 tasks as AGP-319 to AGP-460.                      |
| 3 imported unassigned, 1 state remapped, 2 links dropped.      |
|                                          [ View them ]         |
```

## Permissions

Export needs project read; it is the data the user can already see, in a file. Import needs project
**edit**, because it creates work items - and it should be capped at a sensible item count per
request so a malformed or hostile file cannot be used to fill a database.

An import is a bulk write by one person. Every created item should be attributed to the importing
user in the audit trail, with the original author preserved as text on the item, so the record says
what actually happened here without pretending someone else did it.

## Decisions taken

Recorded because each one closes a question that was open, and the reasoning matters more than the
answer:

1. **A second import of the same file is additive**, except where the user chooses replace on a
   collision. Idempotent-by-default needs a stable external id and a definition of "already
   imported" that survives editing; additive is predictable and the UI says so plainly.
2. **Plugin data for absent plugins is dropped by default, with the choice offered** and the plugin
   named and versioned so the alternative is actionable.
3. **Export lives in three places**, none of which require selecting tasks by hand: per bucket in
   planning, over a whole search query, and whole-project in settings.
4. **No signing or checksum.** Import is an edit-permission action and that is the control. More
   importantly, **export, edit, re-import is a supported workflow** - a file the product refuses
   because someone changed it would break the most convenient thing about having files at all.
5. **Limits bind both ends.** A count of items rather than bytes, enforced on export and import
   alike, so the product cannot produce a file it will not accept.

## As built

Seven things the implementation had to decide that this document did not, each recorded because the
next person will otherwise read the code as a deviation rather than an answer.

1. **A sprint that does not exist here is created only when someone ticks the box.** The resolution
   table says "import unassigned"; the preview wireframe shows a new sprint with `create` beside it.
   Both are honored: unassigned is the default and what an unattended import does, and the preview
   offers creating it as an explicit per-sprint choice. Nothing is created implicitly, and the
   choice the wireframe promised is still there.
2. **Replace applies the fields the file carried, where "carried" means a value is present.** JSON
   cannot distinguish an absent field from an explicit null, so a null is read as "not carried" and
   leaves the target alone. Clearing a field is something you do in the app; an import never blanks
   one. This is what makes the minimal-export round trip non-destructive.
3. **Workflow categories are derived, not stored.** There is no category column: a workflow is a
   name and a position, bracketed by the fixed "New" and "Closed". So New -> New, Closed -> Done,
   everything between -> InProgress (`WorkflowCategory`). Adding a column to serve a file format
   would have been the tail wagging the dog.
4. **Internal resource nodes do not travel.** `agileplanner://card/42` is a database id wearing a
   URI, and the file's whole premise is that it holds none. External references are kept verbatim -
   never resolved through the provider registry, which would drop them on any deployment missing the
   plugin.
5. **Plugin data is importable only where a contributor declares fields.** A plugin that writes card
   state from a lifecycle hook declares nothing to filter an import against, and its data describes
   events that happened in *that* deployment - so its section is dropped (or kept unread, if chosen),
   never merged as though the hook had run here.
6. **The import preview needs edit rights, not read.** It resolves the file against the project's
   members, sprints and titles and reports what it found. Offered to someone who could not import
   anyway, that is a way to read a project's shape sideways.
7. **The item cap is 1000, in one constant used by both ends** (`TaskTransferLimits`). This answers
   open question 2: a thousand tasks is one to two megabytes of JSON, high enough that nobody meets
   it by accident and low enough to bound a request. The export dialog shows the count before the
   download and refuses over it, so the product cannot produce a file it will not accept.

## Open questions

1. **Is a batched import resumable, or is it one transaction?** Still open, and still the largest
   question here - deliberately untouched. The single-request import writes in a small number of
   batched saves (the cards, then their comments, links and resources), which is enough at these
   sizes and is where the answer will be needed when it is not.
2. ~~**What is the item cap?**~~ Answered above: 1000 items, bound on both ends.
3. **Does minimal mode include comments?** Still no. A comment is content someone wrote, and its
   absence may surprise people who think of it as part of the task. The counter-argument is that
   comments carry authorship, which is the thing minimal mode exists to avoid deciding about.
4. **Should an export from a search remember the query?** Still open. The query travels from the
   client to the export endpoint, but is not recorded in the file. Recording it in `exportedFrom`
   would make the file self-describing; it would also embed a query language in a file format,
   which is a commitment.

# Task import and export

## Status

Design. Nothing here is implemented.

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
  "exportedFrom": { "projectKey": "AGP", "projectName": "AgilePlanner" },  // provenance only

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
knowing what any of it means. Two rules:

- **Only for plugins installed AND enabled in the target project.** Writing a section for a plugin
  that is not there stores data nothing will ever read, and re-enables it invisibly if the plugin is
  installed later.
- **Filtered against the contributor's declared fields**, exactly as the editor's writes are. An
  import is a client-supplied payload; it must not be a way around the rule that a plugin can only
  store the fields it declared.

Sections for absent plugins are **reported and dropped** in the first pass. Preserving them for a
later install is defensible and is an open question below.

Resource references are trickier than they look: the URL is portable, but a Gitea branch exported
from one deployment points at *that* Gitea. Importing keeps the reference and lets it resolve or
fail on its own - the alternative is dropping the most useful links in the file.

## Scope

**First pass:** title, body, type, state, story points, dates, tags, parent/child, epic, sprint by
name, assignee by email, comments, card-to-card links, and plugin state for installed plugins.

**Not in the first pass**, each for a reason:

- **Attachments** - needs a container format and a size story.
- **History and audit** - the audit trail is attribution for actions taken in *this* deployment;
  importing it would fabricate a record of things that did not happen here.
- **Archived and deleted items** - exportable later behind a flag; including them by default makes
  every export bigger and most of them are not wanted.
- **Board layout, columns, swimlanes** - project configuration rather than tasks. Worth its own
  feature; conflating them makes both harder.
- **Test plans, requirements, pipelines** - separate entities with their own graphs.

## The flows

Export is a download. Import is a **preview and confirm**, matching how plugin installs already
work here: nothing is written until someone has seen what will happen.

### Export

```
+---------------------------------------------------------------+
| Export tasks                                                   |
|                                                                |
| Project: AgilePlanner (AGP)                                    |
|                                                                |
| What to include                                                |
|   (o) All open tasks                    142 items              |
|   ( ) All tasks including closed        318 items              |
|   ( ) Current sprint only                23 items              |
|                                                                |
|   [x] Comments                                                 |
|   [x] Links between exported tasks                             |
|   [x] Plugin data                                              |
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
| Resolved                                                       |
|   Types        Bug, Story, Task                 matched        |
|   States       New, In Progress, Closed         matched        |
|   Sprints      Sprint 14                        matched        |
|                                                                |
| Needs attention                                        4 items |
|   ! State "Awaiting QA" is not in this project                 |
|       -> import as "In Progress" (same category)               |
|   ! 3 assignees are not members here                           |
|       -> import unassigned:  sam@..., alex@..., kim@...        |
|   ! Sprint "Sprint 13" does not exist                          |
|       -> import without a sprint                               |
|   ! Plugin data for "jenkins" - plugin not installed           |
|       -> dropped                                               |
|                                                                |
| 2 links point at tasks not in this file and will be dropped.   |
|                                                                |
|                        [ Cancel ]  [ Import 142 tasks ]        |
+---------------------------------------------------------------+
```

The preview is the feature. An import that silently does its best is one nobody can trust twice.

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

## Open questions

1. **Is a second import of the same file additive or idempotent?** Additive is simpler and matches
   "restore into a fresh project". Idempotent needs a stable external id per item and a decision
   about what "already imported" means after someone edits it. Suggest additive first, and say so
   plainly in the UI, because a surprise duplicate of 142 tasks is a bad afternoon.
2. **Should plugin data for absent plugins be preserved rather than dropped?** Keeping it would let
   a later install pick it up, but it means storing data no installed code has declared, which is
   exactly what the card-fields filter exists to prevent. Leaning towards dropping, with the count
   reported.
3. **Where does export live in the UI?** Project settings is the obvious home; a "select tasks ->
   export" action from the board is the more useful one and is a bigger change.
4. **Does the exported file need signing or a checksum?** It is an input that creates work items. A
   checksum catches corruption but not tampering, and the honest answer may be that import is an
   edit-permission action and that is the control.
5. **How big is too big?** 142 items is a small file; 50,000 is a different feature. A cap with a
   clear message beats a request that times out halfway.

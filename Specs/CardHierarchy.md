# Card hierarchy: levels, containers and checklists

> **Status:** Implemented - all seven phases, decisions H1-H6 as confirmed. Builds on
> `CardTypes.md` (Implemented) and replaces its containment model (D2, D5, D6) and its subtasks
> (Step 3). Everything else in that spec stands.
>
> **Not built yet:** a sprint view that groups planned work by container and counts the work added
> since ("3 items not in this sprint"); the parent path in the board chip's tooltip; the "Containers"
> label for the project's Epics feature switch. Contract 3.7.0 is not yet published to the package
> feed. The sections below say where the build differs from the design.

## Summary

Every card type sits on a **level**. Level 0 is work: the cards that go on boards and into
sprints. Each level above it holds the levels below it. The levels are data, so a new one can be
added on top later without code. Each container type can **restrict which types it holds**, can
be **plannable** (dropping it on a sprint commits its work), and can **roll up** completion. A card
has **one parent column** instead of three. **Subtasks stop being cards** and become a checklist
on the card, with a done/total count on the board and an optional rule that a card cannot close
until its checklist is done. No behavior anywhere asks which built-in type a card is.

Seeded ladder, smallest to largest:

| Rank | Level | Seeded types | Plannable | Lives in |
| --- | --- | --- | --- | --- |
| 0 | Work | Task, Story, Bug | (always) | projects |
| 1 | Feature | Feature | yes | projects |
| 2 | Epic | Epic | no | projects |
| 3 | Program Epic | Program Epic | no | programs |
| - | (no level) | Milestone (a marker) | no | both |

---

## Where things stand

`CardTypes.md` moved type behavior into data: capability flags on `CardTypeDefinition`, custom
types per project, and a `Level` number. What it left behind is why this spec exists.

**Three parent columns, each with its own rules.** `Card.EpicId` (a card in an epic),
`Card.ParentId` (a subtask under a task) and `Card.ProgramEpicId` (an epic under a program epic in
the parent program). Each has its own validator, endpoint, query and roll-up branch. A fourth tier
would mean a fourth column. `CardTypes.md` planned to unify them (D2-B) and deferred it because
`EpicId` was load-bearing. It still is, and every step of this design needs it done.

**Custom containers cannot hold anything.** `CardService.ValidateEpicAsync` drops any epic that is
not the built-in Epic (`epic.BuiltInType != CardType.Epic`), logging a warning and saving the card
without it. A project that defines "Initiative" gets a type that shows on the Epics page (which
asks for the Container kind, correctly) but can never have a child. The capability model shipped,
and this one check undoes it.

**`CanContainChildren` means two things.** Task sets it because tasks host subtasks, so every test
of "is this a container" on that flag treated every task as an epic. `CardRepository.EpicWorkItems`
and `CardService.GetEpicsAsync` both carry comments explaining why they test `Kind` instead. Two
bugs have come from that overlap already.

**Feature is a work item named like a container.** Task, Story, Bug and Feature behave
identically: level 10, schedulable, no children. That is fine for Task, Story and Bug, which differ
in meaning and workflow. Feature is the odd one: teams use the word for a group of stories, and the
product gives them no way to make it one.

**Subtasks are full cards used as a checklist.** A subtask has a ref number, a workflow, an
audit trail, a description field nobody sees and a sprint field it is forbidden to use. The only
interface is `CardSubtasks`, a list of titles with check boxes. Deleting a task deletes its
subtasks through a special cascade in `CardService.RemoveAsync`. Every query that counts work has
to exclude them (`ParentId == null` in `EpicWorkItems`, the Subtask exclusion in the backlog).

**Only the built-in Epic can be planned.** The planning page's third panel is
`cards.filter((c) => c.type === CardType.Epic)`, its add box creates `CardType.Epic`, and its drop
targets assign `epicId`. No container can be put in a sprint: the sprint guard refuses every
non-schedulable card, which is right for the card itself but leaves no way to say "this feature
is in Sprint 12".

**Specific types are still baked in.** Roughly 55 references to a named built-in remain in the API
outside migrations (most in `CardService`, `ProgramService`, `ProgramPlanning` and the seed itself),
roughly 130 in the web client across 15 files, and 2 in the Planning poker plugin. Most of them are
the program rules (`ProgramEpic`, `Milestone`) and the epic panel.

## Goals

1. Custom container types can be planned.
2. A container can restrict which types it holds.
3. Containers nest: feature in epic in program epic, and further levels later.
4. Planning a plannable container commits all the work under it. Only types marked plannable can
   be planned.
5. Subtasks become a checklist: a done/total count on the board, and a per-type rule that a card
   cannot close with open checklist items.
6. No behavior is keyed to a specific type. Built-ins become seeded rows that behave only through
   their level and flags.

**Not goals.** Putting containers on the board. Per-card fields that differ by type. Changing how
sprints, boards or workflows work for level-0 cards.

---

## Options for the hierarchy

Four shapes were considered.

| | A. Levels only (Jira) | B. Allowed-children graph only | C. Levels plus allowed children | D. A column per relationship (today) |
| --- | --- | --- | --- | --- |
| How a parent is legal | parent's level is higher | parent type lists the child type | both: higher level, and in the list if the list is set | each column's own validator |
| Restricting child types (goal 2) | no | yes | yes | per column, hand-written |
| Cycles | impossible by construction | possible; checked on every write | impossible by construction | impossible, by having few columns |
| A natural order for views | yes: panels, timeline depth, "what is work" | no; has to be inferred from the graph | yes | fixed in code |
| Adding a level later | add a row | add rows and edges | add a row | migration and code |
| Same rules across projects | yes, if levels are shared | only if graphs agree | yes, if levels are shared | yes |

**C is recommended.** Levels are the backbone. They give an order that views can use: one planning
panel per level, timeline indentation, progress counted over level-0 descendants. They also make
cycles impossible without a check. Allowed-children lists add the restriction that levels alone
cannot express, for example "Program Epic holds epics, not features". An empty list means "any type
on a lower level", so most types never need one.

A was rejected because it fails goal 2. B was rejected because nothing in it says what work is, or
in which order to draw things. D is what exists today, and the reason this spec exists.

---

## The model

### Levels

```
HierarchyLevel                      (application-wide; system admins manage it)
  Id        long
  Name      string      "Feature"
  NameKey   string?     i18n key for a seeded level, used until the name is edited
  Rank      int         0 = work; higher holds lower; unique
```

- **Rank 0 always exists** and cannot be deleted or moved. It is what "work" means: the board,
  the backlog, sprints and every report count only rank-0 cards.
- **The ladder is application-wide, not per project.** A program and its child projects parent
  across the project boundary (epic to program epic), and that only works when both sides agree on
  what an epic is. One ladder avoids mapping one project's levels to another's. A project picks the
  levels it uses by which types it has. A level with no type in a project simply does not appear
  there.
- **Levels can be added anywhere and renamed, but not reordered.** Inserting a level between two
  others keeps every existing parent above its children. Reordering could invert existing pairs, so
  it is not offered: delete and recreate instead. A level that any type uses cannot be deleted.
- **The user-facing numbering starts at 0.** Task and Story are rank 0, Feature is 1, and so on.
  This matches Jira's convention.

### Types

`CardTypeDefinition` keeps its identity, name, color, sort order and project scope. Its behavior
fields change:

| Field | Meaning | Replaces |
| --- | --- | --- |
| `LevelId` | The level the type sits on; null for a marker | `Level` (int), `Kind`, `Schedulable`, `CanContainChildren` |
| `TimelineMarker` | Single date, timeline only, no children, never counted | unchanged: the existing flag, now the only marker test |
| `Scope` | Where it can be created: `Project`, `Program` or `Both` | the `ProgramEpic` and `Milestone` special cases |
| `Plannable` | A container that can be dropped on a sprint (goal 4) | new |
| `RollUpCompletion` | Closes when all its children close, reopens when one opens | unchanged |
| `ChildrenWithinDates` | Children's dates default from it and must fall inside it | the `ProgramEpic` date rules |
| `AllowedChildTypeIds` | Types it may hold; empty = any type on a lower level (goal 2) | new; a join table `CardTypeAllowedChild` |
| `ChecklistBlocksClose` | Cannot close while its checklist has open items (goal 5) | new |
| `IsRetired` | Cannot be chosen for new cards; existing cards keep it | new |
| `NameKey` | i18n key for a seeded type, used until the name is edited | the `cardTypeLabel` switch |

**Derived, not stored:** a type is *work* when its level is rank 0, a *container* when the rank
is above 0, and a *marker* when `TimelineMarker` is set. `Kind`, `Schedulable` and `CanContainChildren`
stay on the DTOs, computed from these, so nothing that reads them breaks. Storing them as well would
give two answers to the same question, which is how the Task bug above happened.

**Seeded rows:**

| Type | Level | Scope | Plannable | Roll-up | Children within dates | Allowed children |
| --- | --- | --- | --- | --- | --- | --- |
| Task, Story, Bug | Work (0) | Project | - | - | - | - |
| Feature (new) | Feature (1) | Project | yes | yes | - | any lower |
| Epic | Epic (2) | Project | - | yes | - | any lower |
| Program Epic | Program Epic (3) | Program | - | yes | yes | Epic, Program Epic |
| Milestone | marker | Both | - | - | - | - |

These rows match today's behavior. The only new things are the Feature container and the
restriction on Program Epic, which today is enforced in code. Built-ins keep their fixed ids
(0..7), so `Card.CardTypeId` and the numeric `type` on the DTO keep their values. The new Feature
container takes the next free seeded id (8), below the custom range that starts at 1000.

### One parent

`Card.ParentId` becomes the only parent. `EpicId` and `ProgramEpicId` are copied into it and
dropped (see Migration). The rule lives in one place, `CardHierarchy.CanParent`, and every path
that sets a parent goes through it: create, the editor, the planning page, imports and plugin data
commands.

```
CanParent(child, parent):
  parent is a marker, or parent is work (rank 0)          -> no  (work holds a checklist, not cards)
  child is a marker                                       -> parent must be a container in the same project
  same project                                            -> parent.rank >  child.rank
  parent in the child's project's parent program          -> parent.scope includes Program
                                                             and parent.rank >= child.rank
  anywhere else                                           -> no
  parent type has allowed children                        -> child type must be one of them
```

**Why there can be no cycles.** Inside a project every step up a parent chain raises the rank, so
the chain cannot return to where it started. Across projects, a parent is only ever in the parent
program, and the program tree has no cycles. A chain can go up the tree but never down, so it cannot
return either.

**Why `>=` across a program boundary.** A program epic in a child program parents to a program epic
in its parent program today (`Programs.md`, Program Planning rule 3). Both cards are the same type
on the same level. Allowing equal ranks across the boundary keeps that working without a level per
program depth.

**Skip-level is allowed.** A story may sit directly in an epic. Most projects will not use features
for everything, and today's data has stories in epics. A team that wants features required removes
the work types from Epic's allowed children.

**Changing the rules later is forward-only**, as the program rules already are. Removing a type from
a container's allowed list stops new children of that type. Existing children stay, and nothing is
rewritten.

**Changing a card's type** is refused when the change would break one of its pairs, and the error
says which one. A container with children cannot become a work type, and an epic with stories under
it cannot become a feature that does not allow stories. A card that leaves rank 0 loses its sprint
and board placement, as the sprint guard does today.

**Changing a type's level** is refused while it would break an existing pair. Moving a type to or
from rank 0 is refused while the type has cards, because it would move those cards on or off every
board.

**Deleting a container leaves its children where they are**, and does not delete them. Today the
special cascade in `RemoveAsync` deletes a card's subtasks with it. That cascade goes: checklist
items are owned rows and cascade through the database instead. Children of an archived container
keep their `ParentId`, so restoring the container restores the grouping. Queries treat an archived
parent as no parent, which is what `EpicId` does today. Restore already re-checks a card's parent
(`ArchivePage.md`) and keeps doing so through `CanParent`.

### Program boundaries without program types

The program rules in `CardService.ValidateProgramRulesAsync` become type fields:

| Rule today | Becomes |
| --- | --- |
| A program holds only Program Epics and Milestones | A program creates only types whose scope includes Program |
| A Program Epic exists only in a program | Program Epic's scope is Program |
| A Milestone's two dates mirror each other | Markers have one date |
| An epic or program epic may parent to a program epic in the parent program | `CanParent`, cross-program branch |
| Children's dates default from the program epic and must fall inside it; its dates cannot strand them | `ChildrenWithinDates` on the parent's type |
| Program editors may plan "epic-like" cards in child projects (`CanPlanCardViaProgram`) | ...may plan containers and markers in child projects |

A future "Portfolio" level above Program Epic, scoped to programs, then works with no code change.

---

## Planning a container (goals 1 and 4)

**Planning a container is a bulk action on its work, not a placement of the container.** The
container never gets a `SprintId`. Dropping a plannable container on a sprint commits the open work
under it, at any depth, to that sprint. The sprint answers "which features are in this sprint?" from
its work, by grouping on parent.

Why the container is not placed itself: a sprint would then have two truths about its scope, its
own items and its containers' items. Reports would have to choose between them. Work added to a
feature later would silently join a running sprint, which is the scope change that burnup exists to
show.

**What moves.** The table covers every rank-0 descendant of the container:

| The item is | Plan into sprint S | Plan back to the backlog |
| --- | --- | --- |
| open, in the backlog | moves to S | stays |
| open, in a sprint that has not started | moves to S | moves to the backlog |
| open, in the running sprint | stays, and is listed | stays, and is listed |
| closed | stays | stays |

Work in the running sprint stays put. Pulling it out of a running sprint changes that sprint's
scope, and that should be a deliberate act on the card. Closed work stays because moving it would
rewrite the history of the sprint it was done in.

**Preview, then commit.** The planning page asks first, with the counts:
*"Plan Login page into Sprint 12: 5 items move (13 points). 2 stay in Sprint 11, which is running.
3 are already closed."*

```
GET api/v1/cards/{id}/plan?sprintId={s}    preview: what would move and what would stay, and why
PUT api/v1/cards/{id}/plan  { sprintId }   do it: one transaction; null sprintId = back to the backlog
```

A non-plannable container, a marker or a rank-0 card gets a coded 400. Rank-0 cards keep
`PUT cards/{id}/sprint`. Every moved card records its own `SprintScopeEvent` and audit entry, as
if each had been dragged one at a time, so burnup, velocity and the card history need no changes.

Work added to a container after it was planned is not pulled in; planning it again brings it in.
A sprint view that shows the gap ("3 items not in this sprint") is not built yet.

**Estimates do not double count.** A container may carry story points as a rough size. Sprint
totals, velocity and burnup count rank-0 cards only, as they do today.

## Views

**Planning page.** The third panel ("Epics") becomes a panel of containers, with a level switcher
listing the levels that the project has types for: *Features | Epics*. Each bucket lists its direct
children. Child containers show as rows with their own counts and can be expanded. Dragging a card
onto a bucket sets its parent. While a card is dragged, buckets it cannot join are dimmed, and the
client can tell which ones from the type data alone. Dragging a plannable bucket's header onto a
sprint plans it. The add box creates a card of the level's first type, or offers a choice when the
level has several. Until a project has containers, the panel shows the lowest level it can create
one on. The project's "Epics" feature switch keeps its stored key and, for now, its label.

**Epics page.** It already lists every container kind, correctly. It gains a level filter, and the
detail page shows nested containers as expandable rows. Progress counts rank-0 descendants at every
depth, not only direct children, so an epic's progress includes the stories inside its features.
The route `/projects/{id}/epics` stays so links keep working.

**Timeline.** Containers draw as bars grouped under their parent to any depth, collapsed by
default, as Program Epic groups are today. Rank-0 cards draw under their direct parent. The program
timeline keeps its shape: the program's own containers, then child-project containers whose parent is
in the program. It no longer asks for the Program Epic type to find them.

**Board.** The chip under a card's title shows its direct parent when that parent is in the same
project, through the derived `EpicTitle`. The full path in a tooltip is not built yet. Only rank-0
cards are on the board, as today.

**Card editor.** One "Parent" picker replaces the epic and program epic pickers. It offers only
containers that `CanParent` allows, and finds them across the parent program when the card's type
may cross. The type picker lists the project's effective types that are not retired or hidden,
grouped by level.

**Progress and roll-up.**
- *Completion roll-up* (`RollUpCompletion`) still looks at direct children and recurses upward. A
  feature closes when its stories close, which may close its epic, which may close its program epic.
- *Progress* (done / total, points) counts rank-0 descendants at any depth, across the program
  boundary for program-scope containers. That is what the program dashboard already promises
  ("tied to the progress of each child epic by tasks completed"). It is computed with one recursive
  query over `ParentId`, which gets an index.

## Checklists (goal 5)

```
CardChecklistItem                   (owned by a card; deleted with it)
  Id, CardId, Title (up to 500), IsDone, Position, CompletedAt?
```

- **Any card can have one.** A checklist is a property of the card, so no type gate is needed. It
  is not a card: no ref, no workflow, no sprint, nothing to exclude from counts.
- **API:** `GET/POST cards/{id}/checklist`, `PATCH/DELETE cards/{id}/checklist/{itemId}` and
  `PUT cards/{id}/checklist/order`. Changes are audited on the card's history, which is also where
  who ticked an item is recorded; the item itself does not store it.
- **Counts on every card.** `CardDto` gains `ChecklistDone` and `ChecklistTotal`, filled by one
  grouped query in `EnrichAsync` as comment counts are. Board cards and backlog rows show a small
  checklist badge, *2/5*. It turns green when everything is done and is hidden when there is no
  checklist.
- **The close rule.** With `ChecklistBlocksClose` on the type, a card cannot enter Closed while any
  item is open. This is checked in `CardChanges`, at the one place `CompletedAt` is stamped, so it
  covers every path: the editor, the state endpoint, a board drag onto a column mapped to Closed,
  and plugin data commands. Plugins cannot exceed the acting user, and here they cannot exceed the
  rule either. The refusal is a coded 400: *"2 of 5 checklist items are still open."*
  - Reopening is never blocked. Adding an open item to a closed card does not reopen it, because the
    rule guards the transition, not the state.
  - A container roll-up that would close a card under this rule leaves it open instead of failing the
    child's save.
  - Imports are exempt, because they record history that already happened.
  - The client knows the rule and the counts from the DTO. The editor disables Closed with the
    reason, and the board refuses the drop with the same message.
- **The editor** shows the checklist where the Subtasks section is today: add, rename, check, drag
  to reorder, delete. `CardSubtasks`, `GET cards/{id}/subtasks` and the subtask cascade are
  removed. `PUT cards/{id}/parent` stays and becomes the one parent endpoint.

## Types that behave the same (snag 1)

Task, Story and Bug will still behave identically, and that is correct. They differ in what a team
means by them, their color and their workflow, which is what a type is for. Feature, the one that
did not fit, becomes a container. A project that does not want one of them:

- **Hides it.** Project admins can hide an inherited type (`ProjectHiddenCardType`, inherited down
  the program chain like custom types). It leaves that project's pickers. Existing cards keep it.
- **Or a system admin retires it everywhere** (`IsRetired`). The effect is the same in every project.

Neither touches existing cards. A type with no cards can also be deleted.

## No types in code (goal 6)

After this work, behavior asks a card about its **level, scope and flags**, never which type it
is. The `CardType` enum stays, because it is in the plugin contract and names the seeded ids. It
carries no behavior.

| Where | Asks today | Asks instead |
| --- | --- | --- |
| `ValidateEpicAsync`, the subtask parent check, the program-epic assignment | Epic / Task / ProgramEpic | `CanParent` |
| `ValidateProgramRulesAsync`, `ValidateNoStrandedChildrenAsync` | ProgramEpic, Milestone | `Scope`, `TimelineMarker`, `ChildrenWithinDates` |
| `CardChanges.RollUpAsync` | ProgramEpic picks the child column | one column |
| `ProgramService`, `ProgramPlanning`, `CardsController.CanPlanCardViaProgram` | Epic, ProgramEpic, Milestone | rank above 0, marker, scope |
| `TaskImportService`, `CardTypeCatalog` fallback | Task | the project's first work type |
| Planning page, Epics page, timeline, program dashboard | Epic, ProgramEpic, Milestone | level, marker, scope |
| Card editor, quick add, search filter, settings | lists of built-ins | the project's effective types |
| `labels.ts` `cardTypeLabel` | a switch over built-ins | `typeNameKey` when set, else `typeName` |
| Planning poker backlog | Epic, ProgramEpic, Milestone | the SDK's `isWorkItem` / `isContainer` |

**A guard test in each repository** fails on a comparison with a named `CardType` member outside an
allowlist: the enum, the seed and migrations, and the compatibility mapping below. The
`cardColors.test.ts` check, which keeps pages from defining their own palettes, is the precedent.

**Names.** A seeded type or level shows its translated `NameKey` until someone renames it, then the
stored name. The DTO sends both `typeName` and `typeNameKey`, and the client needs no switch.

## Plugin contract

`AgilePlanner.Dtos` and the SDKs are the plugin contract (`DtoContractPackaging.md`). No member
changes type. This is a minor bump, and the next free minor is **3.7.0**: 3.6.0 is already published
from the parked live-updates branch. Both version files carry 3.7.0; publishing it to the feed is a
separate, approved step.

- **Added to `CardDto`:** `LevelRank`, `LevelName`, `Plannable`, `ChecklistDone`, `ChecklistTotal`,
  `TypeNameKey`. `Kind`, `Schedulable` and `CanContainChildren` stay, derived.
- **`ParentId` widens** from "subtask parent" to "parent". Every non-null `ParentId` today is a
  subtask's, and subtasks stop being cards, so the old meaning has no remaining values. No bundled
  plugin reads it.
- **`EpicId` and `ProgramEpicId` stay, derived and deprecated.** `EpicId` is the parent when the
  parent is in the same project, and `ProgramEpicId` is the parent when it is in the parent program.
  For today's data both produce exactly the values they hold now, without naming a type. On writes
  (`CreateCardDto`, `UpdateCardDto`, `AssignCardEpicDto`, `AssignCardProgramEpicDto`,
  `PluginDataCommands`), either one sets the parent and goes through `CanParent`.
- **`CardTypeDefinitionDto`** gains the new type fields. New DTOs: `HierarchyLevelDto` and
  `UpsertHierarchyLevelDto`; `ChecklistItemDto` and its create, update and reorder bodies;
  `PlanContainerDto` (`SprintId`), and `PlanPreviewDto`, which lists the `Moving` and
  `InRunningSprint` work as `PlanItemDto` rows and counts the `Closed` and `AlreadyThere` work;
  `SetCardTypeHiddenDto`.
- **The web SDK** keeps exporting `CardType` and adds `isWorkItem(card)`, `isContainer(card)` and
  `isMarker(card)`, so plugins stop comparing types. The .NET SDK needs no helpers: `CardDto`
  already carries `Kind`. Planning poker moves to them in the same release, and its epic filter
  becomes a parent filter.

## Migration

Each phase below has its own migration. Each is value-preserving and hand-written where EF's
scaffold would drop data, as the `CardTypeDefinitions` migration was. Each has a `Down` that
restores the previous columns, because the old values are derivable from the new ones.

1. **Subtasks to checklists.** Create `CardChecklistItems`. For each live subtask card, insert an
   item on its parent: the title, done when the card is Closed, its position, and its `CompletedAt`.
   Then archive the subtask cards (soft delete, whatever the project's archive setting, because a
   migration never destroys data) and retire the Subtask type. Their `ParentId` stays, so the
   archive still shows where each one came from. A restore re-checks the parent and clears it,
   because a work item can no longer be a parent. The migration logs how many subtasks carried
   more than a title and a state (description, assignee, comments, links, points). That detail
   stays on the archived card and does not move to the checklist item.
2. **Levels and type fields.** Create `HierarchyLevels` with the four seeded rows. Map the old
   `Level`: 5 and 10 to Work, 20 to Epic, 30 to Program Epic. Custom types follow the same mapping,
   and a custom marker stays a marker. Add the new type fields with the seeded values above, and
   derive `Scope` for the built-ins from today's program rules. Seed the Feature container (id 8).
   Retire the old work-item Feature (id 4) and rename it "Feature (work item)". Its cards keep their
   type, sprint, board place and history. A project that wants them as containers retypes them,
   which works cleanly for any that were never in a sprint. Drop `Level`, `Kind`, `Schedulable` and
   `CanContainChildren`.
3. **One parent.** Copy `EpicId` into `ParentId`, then `ProgramEpicId` into `ParentId`, skipping
   archived subtasks, which already hold their old parent. No live card holds both today: epics never
   have `EpicId` and tasks never have `ProgramEpicId`. The migration asserts this, and logs and keeps
   `ProgramEpicId` if it ever finds both. Index `ParentId`, then drop the two columns.

**The test data tool** (`AgilePlanner.TestTools`) writes these columns directly and moves with
each phase.

## Phases

All seven phases went into one PR, a commit or more per phase, each leaving the product working.

| # | Phase | Ships | Done when |
| --- | --- | --- | --- |
| 1 | Checklists replace subtasks | Checklist table, API and editor section; board and backlog badge; the close rule; migration 1 | A task shows *2/5* on the board, cannot close with the rule on, and old subtasks appear as its checklist |
| 2 | Levels as data | Level table, the new type fields and catalog; read-only display in settings; migration 2 | Every type resolves a level; nothing behaves differently except the new Feature type in pickers |
| 3 | One parent, one rule | `CanParent`, migration 3, compatibility DTO fields, roll-up and progress over `ParentId`, the editor's Parent picker | A story goes in a feature in an epic in a program epic; a custom container holds children; a cycle or a disallowed pair is refused |
| 4 | Views | Planning page container panel with levels, nested Epics detail, timeline nesting, board parent chip | Every view above works for a custom container on a custom level |
| 5 | Planning containers | Plan preview and commit endpoints, drag to plan (the sprint view's grouping is not built yet) | Dropping a feature on a sprint moves its open work, by the table above, with scope events |
| 6 | Authoring | System settings: levels and global types. Project settings: level, scope, allowed children, plannable, roll-up, dates, checklist rule, hide | An admin adds a "Portfolio" level and a type on it, and uses it, with no code change |
| 7 | Last named types out | Remaining type checks replaced; guard tests in both repositories; Planning poker on the SDK helpers | The guard test passes with an empty allowlist outside seed, migrations and compatibility |

Phase 1 is independent of the rest and the smallest piece of user-visible value. It goes first
because it also frees `ParentId`. Phases 2 and 3 are the risky ones, and 3 is the riskiest, for the
reason `CardTypes.md` gave in August. Phases 4 to 7 build on them and can be reordered.

## Considered and rejected

- **Subtasks as a level below work** (Jira's level -1). They would remain cards with a workflow, a
  ref and an exclusion in every count, to deliver a list of titles with check boxes.
- **Containers holding a sprint themselves.** Covered under "Planning a container".
- **Nesting on the same level inside a project** (a feature in a feature). It reopens cycles, and it
  makes a level's progress ambiguous. A deeper grouping is a higher level.
- **Strict adjacency** (stories only in features, features only in epics). It makes every level
  mandatory, and a project without features could not put stories in epics. Allowed-children lists
  give the same restriction to the teams that want it.
- **A ladder per project or per program tree.** Cross-project parenting would need a mapping
  between ladders. One ladder, with each project using a subset, costs nothing and needs none.
- **Converting the old Feature cards to containers in place.** It clears their sprint and board
  placement, which rewrites the history of every sprint they were in. Retiring the old type changes
  nothing that exists.
- **Keeping the program rules as program-only code.** They are the largest remaining group of named
  types, and the first thing a "Portfolio" level would break.

## Decisions

All six were confirmed as recommended, on 2026-11-25. The sections above already describe the
confirmed choice; each row points at where.

| # | Decision | Confirmed | Where |
| --- | --- | --- | --- |
| H1 | Is the level ladder application-wide, or per program tree? | Application-wide. | Levels |
| H2 | What happens to existing Feature cards? | The old type is retired and its cards are left as they are. | Migration, step 2 |
| H3 | Does subtask detail beyond the title and done state move to the checklist? | No. It stays on the archived subtask card, and the migration logs counts. | Migration, step 1 |
| H4 | Does planning a container move work out of the running sprint? | No. That work stays and is listed. | Planning a container |
| H5 | Seed Task and Story both, or only one? | Both, with per-project hiding for teams that use one. | Types that behave the same |
| H6 | Can a checklist go on any card, or only on work? | Any card. | Checklists |

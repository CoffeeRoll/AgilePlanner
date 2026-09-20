# Quick add

> **Status:** Partial - Phases 1-4 done. Phase 5 (dropping the database column) deliberately not yet.

Replacing the title-only add boxes with one modal that can create any type into any bucket, and
retiring the per-project default card type.

Phases 1 to 4 are implemented. Phase 5 (dropping the database column) is not, deliberately: the
code stopped reading and writing `Project.DefaultCardType` first, so the column can be dropped in
its own migration once the change has held.

## The problem

Creating work today means typing a title into a box and getting a card of whatever type the
project settings happen to name. The type is almost never the one you wanted, so the real
workflow is: add the card, open it, change the type, set the epic, set the sprint, save. The
planning session stops while you do paperwork.

The default-type setting exists to make that first guess less wrong. It cannot succeed. A
project has one default and a planning session produces bugs, stories and spikes in the same
five minutes, so the setting is right for some fraction of cards and silently wrong for the
rest. Worse, being silently wrong is cheap to create and expensive to notice: nothing about a
card that is the wrong type looks wrong until someone filters by type and the numbers are off.

## What exists today

### Four add paths, three different answers

| Where | Creates | Type it uses | Other context it sets |
| --- | --- | --- | --- |
| [`BacklogBucket.tsx`](../AgilePlanner.WebReact/src/components/planning/BacklogBucket.tsx) | Backlog item | `project.defaultCardType` | none |
| [`EpicBucket.tsx`](../AgilePlanner.WebReact/src/components/planning/EpicBucket.tsx) via `ProjectDetailPage` | Task in an epic | **hardcoded `CardType.Task`** | `epicId` |
| [`BoardPage.tsx`](../AgilePlanner.WebReact/src/pages/BoardPage.tsx) | Card in a board cell | `project.defaultCardType` | `columnId`, `swimlaneId` or `assignedUserId`, `sprintId` |
| [`SprintBucket.tsx`](../AgilePlanner.WebReact/src/components/planning/SprintBucket.tsx) | nothing | n/a | **there is no add box at all** |

Three things fall out of that table.

The epic path **ignores the setting entirely** and hardcodes Task. So the one setting that is
supposed to control this already does not control all of it, and a user who sets their project
to default to Bug still gets Tasks when adding inside an epic.

There is **no way to create a card directly into a sprint** from the planning page. You add to
the backlog and then drag. That is the gap "any available bucket" names.

The board path is the only one that is context-rich, and it is the one whose context is most
easily lost: it already resolves column, lane, assignee and the current sprint scope correctly.
Whatever replaces these must not throw that away.

### What the default type is wired into

`Project.DefaultCardType` is not only a UI convenience, which matters for removing it:

| Consumer | What it does |
| --- | --- |
| `ProjectService` project creation | Presets `Bug` for an IssueTracker project and `ProgramEpic` for a Program |
| `ProjectService.UpdateAsync` | Applies `UpdateProjectDto.DefaultCardType` |
| `ProjectSettingsPage` | The "New tasks default to" select, offering Task/Bug/Story/Feature |
| **`TaskImportService`** | **The fallback type when an imported item names a type the project does not have** |

The importer is the one that is not cosmetic. `SnapshotAsync` resolves
`target.DefaultType` from `project.DefaultCardType`, and `PlanItemAsync` falls back to it
whenever `ImportResolver.CardType` cannot match the incoming type name. Delete the column
without replacing that and every unmatched import silently becomes a Task, which is the same
class of quiet wrongness this change is meant to remove.

### The type system already carries what a picker needs

`CardTypeDefinitionDto` reaches the client with `schedulable`, `timelineMarker`,
`canContainChildren`, `rollUpCompletion`, `kind` and `level`. So a picker can decide what is
offered from capabilities rather than from a hardcoded list of type ids. That matters because
custom types exist: a project can define its own, and a hardcoded list would never include them.

The constraints a picker has to respect are real and already enforced server-side:

- `Epic` and `ProgramEpic` are Containers with `schedulable: false`, so they cannot go in a
  sprint. `CardService.AddAsync` nulls `SprintId` for a non-schedulable type rather than failing.
- `Milestone` is a Marker: timeline only, never backlog or board.
- `Subtask` is `schedulable: false` and lives under a parent Task.
- `ValidateProgramRulesAsync` throws if a Program gets anything but ProgramEpic or Milestone, or
  if a non-Program gets a ProgramEpic.

`CardEditorDialog` already filters its type list, but with a hardcoded `pickableBuiltins` array
rather than from capabilities. Worth fixing on the way past, since the new picker needs the
capability-driven version anyway.

## Decisions

### D1. One "+" per bucket, opening a modal

Replace the persistent textbox in each bucket footer with a single `+` button, and open a modal.

**Why a modal and not an expanding inline form.** The inline form is what the board already does
(`addCell` swaps the button for a text field), and it works there because the board asks for a
title and nothing else. The moment the form carries type, destination and description it is
taller than the card rows around it, and it pushes the bucket's contents down while you type.
A modal keeps the planning surface still.

The `+` goes in the bucket header rather than the footer. A footer button on a long backlog is
below the fold; a header button is always where the bucket's title is.

### D2. What the modal asks for

In order:

| Field | Behaviour |
| --- | --- |
| **Type** | Required, preselected per D3. Rendered as chips rather than a select, so it is one tap and the colors are the same ones the cards use. |
| **Title** | Required. Autofocused. |
| **Destination** | Prefilled from where the `+` was pressed, changeable per D4. |
| **Description** | Optional, collapsed behind "Add description" so the common case stays two fields. |

Nothing else. Estimate, assignee, dates, priority and tags are all still triage decisions, and
putting them here recreates the full editor. The escape hatch is D6.

### D3. Where the preselected type comes from

This is the crux. Removing the setting does not remove the need for a first guess, it moves it
from configuration to convention, and the convention has to be better than the setting was or
this change is a downgrade.

**Recommendation: remember the last type the user picked, per project, and preselect that.**

```ts
/** Last card type this user created in a project, per project. Seeds the quick-add picker. */
lastCardType: (projectId: number) => `agileplanner.quickadd.lastType.${projectId}`,
```

It beats a configured default on every axis that matters:

- It is **self-tuning**. Someone triaging twenty bugs picks Bug once and the next nineteen are
  already right. A configured default cannot do that, because it is one value for the whole
  project and for everyone in it.
- It is **per user**. A tester and a developer working the same project want different first
  guesses, and neither of them wants to change a project setting to get one.
- It **needs no decision from anyone**. Nobody has to find the setting, and a new project is
  never wrong for longer than one card.

Falling back when there is nothing stored: the lowest-level schedulable type offered for the
project, which is Task for a default project and the only legal option in a Program
(ProgramEpic). Derived from capabilities rather than named, so a project whose types are all
custom still gets a sensible answer.

The value is a convenience, not data: `localStorage` per D3's key, no server round trip, and a
missing or stale value simply falls back. A type id that no longer exists is ignored.

### D4. Destination, and the constraint between type and destination

Destination is prefilled by where the `+` was pressed:

| Pressed in | Prefills |
| --- | --- |
| Backlog bucket | Backlog |
| Sprint bucket | That sprint |
| Epic bucket | That epic (and no sprint) |
| Board cell | That column, that lane or assignee, and the board's current sprint scope |

The board case is the one to be careful with. `BoardPage.addCard` already resolves
`swimlaneId` versus `assignedUserId` by lane mode and picks `scopeSprintId ?? activeSprints[0]?.id
?? null`. That logic moves into the modal's caller unchanged; it should not be rewritten.

**Type and destination constrain each other**, and only one of them can win. The choice:

| Option | Consequence |
| --- | --- |
| Filter the type list by destination | Pressing `+` in a sprint hides Epic and Milestone. Correct, but the type you want silently is not there and nothing says why. |
| Filter destinations by type | Picking Epic empties the sprint list. Same problem, other end. |
| **Offer everything; adjust the destination when the type demands it, and say so** | Picking Epic while "Sprint 4" is selected switches the destination to Backlog with a one-line note: "Epics are not scheduled into sprints." |

**Recommendation: the third.** It is the only one where the user learns the rule instead of
running into a gap. It also matches what the server already does: `AddAsync` nulls `SprintId`
for a non-schedulable type rather than rejecting the card, so the modal is showing the user a
decision the backend was going to make anyway.

Two cases are hard filters rather than adjustments, because there is no sensible destination to
fall back to:

- In a **Program**, the type list is ProgramEpic and Milestone only. Anything else is refused
  server-side, so offering it would be a lie.
- **Subtask** is not offered at all. It is created from inside its parent task
  (`CardSubtasks.tsx`), which is the only place a parent is known.

### D5. What happens to `DefaultCardType`

| Piece | Action |
| --- | --- |
| `ProjectSettingsPage` select | Removed |
| `UpdateProjectDto.DefaultCardType` | Removed |
| `ProjectDto.DefaultCardType`, `features.defaultCardType` | Removed |
| IssueTracker preset (`Bug`) | Dropped. D3's last-used memory covers it after one card, and an issue tracker's first card being a Task is a smaller cost than a setting nobody finds. |
| Program preset (`ProgramEpic`) | Dropped as a *setting*, kept as *behaviour*: a Program only permits ProgramEpic and Milestone, so D3's fallback already lands there. This was never really a default, it was the constraint stated twice. |
| **`TaskImportService` fallback** | **Needs a replacement. See below.** |
| The database column | Keep for now; drop in a later migration. |

**Keeping the column initially is deliberate.** Dropping a column and changing the UI in one
step means a rollback has to restore data, and there is no reason to couple them. Stop writing
it, stop reading it, ship that, then drop it in its own migration once the change has held.

**The importer's fallback** needs an answer, and there are three:

1. **Hardcode Task.** Cheapest. Also the exact silent-wrongness this spec is about, applied to
   the one path where a human is not watching each card.
2. **Lowest-level schedulable type for the project.** Consistent with D3's fallback, and for a
   default project it resolves to Task anyway. No new UI.
3. **Ask during the import decision flow.** `ImportDecisionsDto` and the notices mechanism
   already exist, and `ImportResolver.CardType` already records a notice when it cannot match.
   So the plumbing to surface "3 items named a type this project does not have, what should they
   become?" is mostly built.

**Recommendation: (2) now, (3) as a follow-up ticket.** (2) is a strictly better fallback than
today's, because today's silently uses whatever the project setting happened to be. (3) is the
right answer and should not hold up this change.

### D6. Escaping to the full editor

The modal has a secondary action: **Create and open**. It creates the card and opens it in
`CardEditorDialog`, for the case where you knew at capture time that you also wanted an
estimate and an assignee.

Also **Create another** (a checkbox, not a second button): keeps the modal open, keeps the type
and destination, clears the title. Entering ten backlog items should not mean pressing `+` ten
times, and this is what stops the modal being slower than the textbox it replaced. Without it,
this change makes bulk entry worse, which is the main risk in the whole spec.

### D7. This is the same component as the mobile capture screen

[`MobileLayout.md`](MobileLayout.md) D9 specifies a capture screen: project, type, title,
description, landing in the backlog with a `needs-triage` tag. That is this modal with a
different destination default and one extra field.

**Build one component.** The differences are props:

| | Planning quick add | Mobile capture |
| --- | --- | --- |
| Project | Fixed (you are in it) | A picker, defaulting to `prefKeys.sidebarProject` |
| Destination | Prefilled from the bucket | Always backlog, not shown |
| Tag | none | `needs-triage` |
| Layout | Modal | Full screen below `sm` (MobileLayout D4) |

If these ship as two components they will drift, and the drift will be exactly the kind this
spec is fixing: two create paths that disagree about what a new card gets. The open question in
MobileLayout about whether capture should be phone-only resolves itself here: it is the same
screen at a different width.

### D8. What stays out

- **The board's inline add is not replaced.** Press `+` in a board cell and you get the modal,
  but the existing inline behaviour where Enter creates and keeps you typing is the faster path
  on a board and should survive as the Enter-key behaviour inside the modal (D6's Create
  another).
- **No bulk paste.** "Paste ten lines, get ten cards" is a real feature and a different one.
- **No templates.** A card type plus a title is as far as this goes.

## Sequencing

**Phase 1 - The component.** *(done)* `QuickAddDialog` with type chips, title, destination and collapsed
description. Capability-driven type filtering, shared with `CardEditorDialog` so the hardcoded
`pickableBuiltins` array goes away. Last-used type memory. Not wired to anything yet.

**Phase 2 - Wire the planning buckets.** *(done)* Backlog, epic, and a `+` on the sprint bucket, which is
new capability rather than a replacement. Remove the three footer textboxes.

**Phase 3 - Wire the board.** *(done)* Replace the inline add, preserving the column/lane/assignee/sprint
resolution exactly.

**Phase 4 - Retire the setting.** *(done)* Remove the select, the DTO fields and the presets; switch the
importer to the D5 fallback. Column stays.

**Phase 5 - Drop the column.** *(not done)* Its own migration, once phase 4 has held.
`Project.DefaultCardType` is now written by nothing and read by nothing.

Phases 1 and 2 are the shippable unit: after them the planning page works the way this spec
describes and the setting is merely redundant rather than gone.

### What landed

| Piece | Where |
| --- | --- |
| The rules, as pure functions | `AgilePlanner.WebReact/src/quickAdd.ts` |
| Their tests (32) | `AgilePlanner.WebReact/src/quickAdd.test.ts` |
| The dialog | `AgilePlanner.WebReact/src/components/QuickAddDialog.tsx` |
| Last-used type key | `prefs.ts` (`lastCardType`) |
| Buckets | `BacklogBucket` and `EpicBucket` lost their footer boxes; `SprintBucket` gained a "+" it never had |
| Board | The inline form is gone; `cellDestination` keeps the column/lane/assignee/sprint resolution |
| Setting removed from | `ProjectSettingsPage`, `features.ts`, `ProjectDto`, `UpdateProjectDto`, `ProjectService` (both project-type presets) |
| Importer fallback | `TaskImportService.SnapshotAsync`, now lowest-level schedulable rather than the setting |

One thing the implementation added that the spec did not call for: the dialog derives its type and
destination rather than holding them in state synced by effects. The keyed remount in
`QuickAddDialog` is what makes that work, and it means a "+" always opens a form whose initial
state is already correct rather than one that corrects itself on the next render.

## Testing

Consistent with the repo's frontend style, which is pure logic with no rendering (145 tests, no
jsdom). The decisions worth extracting as functions:

- **Which types are offered** for a project, destination and capability set. This is the whole
  of D4's hard-filter rules plus the Program constraint, and it is a pure function of the type
  list and the destination.
- **What a type change does to the destination** (D4's third option): given a type and a current
  destination, the adjusted destination and the note to show. Pure, and it is where the "Epics
  are not scheduled into sprints" behaviour lives.
- **The preselected type** (D3): given a stored value, the project's type list and the project
  type, the type to select. Covers the stale-id and empty-storage fallbacks.

Backend: removing `DefaultCardType` should not need new tests, but the importer's new fallback
does, and `TaskImportServiceTests` already exists to take it. The case to pin is the one the
column was serving: an imported item naming a type the project does not have.

## Resolved

The four questions this spec opened, answered before implementation.

1. **The board does not keep an inline fast path.** The modal replaces it. The reasoning is that
   the speed of the current inline add is not a real saving: cards added that way lack the
   information that makes them usable, so the work reappears later as editing. A create path
   that is slightly slower and produces a finished card is faster end to end.
2. **Last-used type is per project, per user.** Projects can define their own custom types, so a
   global memory would keep offering a type that does not exist where you are standing.
3. **A thinner project settings page is not a concern now.** Revisit in a later pass if it reads
   badly.
4. **No plugin creates cards today**, so removing the default type breaks nothing. Every plugin
   is first-party, so anything found later can be updated in place.

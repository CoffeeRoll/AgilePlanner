# Sprint and container pages: a job each

> **Status:** Implemented - all six phases, on 2026-12-08, decisions S1-S8 as confirmed.
> Deviations are recorded under "As built" at the end. Revisits "creation stays on the planning
> page" in `SprintsPage.md` and `EpicsPage.md`, and the Containers page in `PlanningLayouts.md`
> section 3. `Teams.md` builds on this spec; nothing here needs teams.

The Sprints and Containers pages list things that are made and changed somewhere else. This spec
gives each page one job the planning page does badly:

- **Sprints:** setting up the cadence;
- **Containers:** shaping the hierarchy.

It also says what happens if the pages are removed instead.

## Summary

Today both pages are for reading. Everything they show is also reachable from the planning page,
the board, the reports or a card. Their own intros send the reader away: "Create sprints and plan
work into them on the planning page."

This spec proposes:

- **A table first.** Every browse page opens as a table on a desktop. Phones keep cards.
- **Sprints are created on the Sprints page.** They come with dates, one at a time or as a run of
  several, prefilled from the last sprint.
- **The Containers page becomes an outline.**
  - Containers nest under their parents, and any row expands to show what is inside it, work
    included, then collapses again.
  - A container dragged onto another goes inside it.
  - New containers, and new work inside them, are added in place.

The planning page stays where work goes into sprints, and it loses nothing.

## What the pages do today

| Page | What it offers | Also offered by |
| --- | --- | --- |
| Sprints (`SprintsPage.tsx`) | Search, status filter (active and planned by default), sort, health strip, progress per sprint, cards or table | The planning page's Sprints column lists open sprints with progress. Reports has each sprint's burndown |
| Sprint (`SprintDetailPage.tsx`) | The sprint's work, filtered and grouped; Edit, Activate, Complete; a link to its report | The planning page's sprint bucket (its work, Activate, Complete) and the board |
| Containers (`ContainersPage.tsx`) | Every container, a type filter, a parent column and filter for one level, "Move to..." on many rows, health strip | The planning page's level columns. With the Breakdown layout, they nest by drag |
| Container (`ContainerPage.tsx`) | Breadcrumb, child containers, the work, roll-up progress | The planning page's container bucket |

Only these pages have three things:

- a URL for a sprint or a container;
- one searchable list that includes completed sprints and closed containers;
- "Move to..." for many containers at once.

The planning page does two jobs, and it is good at only one of them.

- **Planning** (putting work into sprints) works well.
- **Shaping** (making sprints and containers and nesting them) is cramped there:
  - A sprint is created from a name box, without dates. Dates are asked for later, when the
    sprint is activated.
  - A container is created in its level's column, one level at a time.
  - Nesting by drag needs the Breakdown layout, and nothing on the page points to it.

## Goals

1. A browse page opens as a table on a desktop.
2. Sprints can be created on the Sprints page, with dates, one at a time or several at once.
3. Containers can be created on the Containers page, at the top or inside another container.
4. The Containers page shows how containers nest. A container dragged onto another goes inside it.
5. Any container expands to show what is inside it, and collapses again.

## Non-goals

- Taking anything away from the planning page.
- Reordering sprints or containers by hand. The sort decides the order.
- Teams. `Teams.md` adds them on top of this spec.
- Planning work into sprints from these pages, beyond what the sprint and container pages already
  do.

## 1. A table by default

`useListView` picks "cards" when nothing is stored. It will pick "table" instead.

- The hook is shared by the four browse pages: Sprints, Containers, Requirements and Test plans.
  The new default applies to all four (decision S1).
- A stored choice still wins, so someone who picked cards keeps cards.
- Phones still get cards, as `MobileLayout.md` D3 requires. The one exception is the Containers
  outline (section 3).
- On the Containers page, the table is the outline. With one type chosen, it is the flat table it
  is today.

It is a one-line change, with its test.

## 2. Creating sprints

### New sprint

A "New sprint" button sits in the title row, for anyone who can edit the project. It opens the
sprint dialog (`EditSprintDialog`, in a create mode), prefilled from the latest sprint:

```
+------------------------------------------------------+
| New sprint                                           |
|                                                      |
| Name   [ Sprint 28                     ]             |
| Start  [ Mar 17, 2027 ]   End  [ Mar 30, 2027 ]      |
|        2 weeks, like Sprint 27                       |
|        ! Overlaps Sprint 27 (Mar 3 - Mar 17)         |
| Goal   [                               ]             |
|                                                      |
|                           [ Cancel ]  [ Create ]     |
+------------------------------------------------------+
```

The prefill is a pure function, `nextSprint(sprints, today)`, with tests:

| Field | Prefilled with |
| --- | --- |
| Name | The latest sprint's name with its last number raised by one: "Sprint 27" becomes "Sprint 28", and "PI 3.4" becomes "PI 3.5". If the name has no number, "Sprint {count + 1}" |
| Start | The day after the latest end date among the project's sprints. If no sprint has dates, or that day has passed, today |
| End | Start plus the length of the latest sprint that has dates. With none, 14 days |
| Goal | Empty |

Other rules:

- **Dates can be cleared.** A sprint without dates is still allowed, as it is from the planning
  page. Activating it still asks for dates.
- **Overlap warns, and does not block.** Several sprints can be active at once
  (`SprintService.ActivateAsync`), so an overlap is legal, but it is usually a slip.

### Several at once

The button's menu also offers "Plan several...". It takes a start date, a length and a count from
1 to 12, and shows what it will create before it does:

```
+------------------------------------------------------+
| Plan sprints                                         |
|                                                      |
| First start [ Mar 17 ]  Length [ 2 weeks v ]         |
| How many    [ 4 ]                                    |
|                                                      |
|   Sprint 28    Mar 17 - Mar 30                       |
|   Sprint 29    Mar 31 - Apr 13                       |
|   Sprint 30    Apr 14 - Apr 27                       |
|   Sprint 31    Apr 28 - May 11                       |
|                                                      |
|                           [ Cancel ]  [ Create 4 ]   |
+------------------------------------------------------+
```

- **One request:** `POST api/v1/projects/{id}/sprints/batch`, taking a list of the same create
  DTO. It runs in one transaction, so a failure creates none. Each sprint still raises its own
  lifecycle event.
- **The names follow on** from the latest sprint, as for one sprint.

### Projects with sprints off

The Sprints page is not in the menu then, and boards are still made on the planning page. Nothing
changes for those projects.

### The planning page keeps its box

The name box on the planning page stays, for a sprint made in the middle of planning. So there are
two ways in: a quick one and a complete one.

`SprintsPage.md` rejected a "New sprint" button as "a second, worse entry point to the same flow".
That was right while both would have been a name box. A dialog with dates and runs is a different
flow.

The page's intro becomes "Time-boxed batches of work. Plan work into them on the planning page."

## 3. The Containers page as an outline

### What it shows

On a desktop, the table view with every type shown becomes an outline:

```
+----------------------------------------------------------------------------------------------------+
| Containers                                        [ New v ]                    [ Outline | Cards ] |
| 14 open - 3 overdue - 2 not in an Epic                                                             |
| [ Search...      ]  Type: [ All v ]  Status: [ Open v ]   Show: [ Epics ][ + Features ][ + Work ]  |
|                                                                                                    |
|   Title                                  Type      State         Progress        Due      Points   |
| v :: Accounts                            Epic      In progress   ======--  60%   Dec 20   34       |
|     v :: Login                           Feature   In progress   ======--  3/5   Dec 12   13       |
|            AGP-12 Remember me            Story     Done                                    2       |
|            AGP-13 Lockout                Story     New                                     3       |
|     > :: Search                          Feature   New           --------  0/4   -         8       |
|       + Add to Accounts                                                                            |
| > :: Billing                             Epic      In progress   ==------  20%   Jan 30   21       |
| > :: Export                              Feature   New           ==------  1/6   -        13       |
+----------------------------------------------------------------------------------------------------+

  v and > open and close a row. :: is the grip.
  "Export" is in no epic, so it is a top row beside the epics.
```

What the outline shows:

- **Top rows** are containers with no parent container in this project. A feature in no epic is a
  top row beside the epics, as on the timeline (`PlanningLayouts.md` section 4).
- **Order:** higher levels first, then the page's sort, applied among siblings at every depth.
- **Inside a row:** first its child containers, then its own work. Work rows are leaves and carry
  their ref.
- **Progress** counts work at any depth, as it does today.
- **The "No {level}" rows** of today are not needed here. What is in no container is already a top
  row. They stay in the flat table for one level.

### Opening and closing rows

- **A chevron** on every row that holds something opens or closes it.
- **The depth control** from the timeline, `Show: [Epics] [+ Features] [+ Work]`, opens or closes a
  whole level at once. Its buttons are built from the levels in use, as on the timeline.
- **Open rows are remembered** per project in `localStorage`, as on the timeline. The first visit
  shows the top rows closed, so a big project reads as a summary.
- **The keyboard** works as in a tree grid (`role="treegrid"`): Right opens the focused row, and
  Left closes it or moves to its parent (`Accessibility.md`).
- **Work loads when it is first shown.** The page's endpoint returns containers with their roll-ups,
  not their work.
  - Opening one container fetches its items with the container page's query
    (`useGetEpicItemsQuery`), once, and keeps them cached.
  - "+ Work" fetches the project's cards once with the timeline's query, rather than making a
    request per container.

### Filters on an outline

- **A matching row keeps its ancestors on screen**, as muted rows, so a feature that matches never
  appears without its epic. The muted rows are not counted as matches.
- **A search opens the path to every match.**
- **"Open" hides closed containers**, except a closed one with an open container inside it, which
  stays as a muted row.
- **One chosen type shows today's flat table**, with its parent column and filter, its "No
  {level}" row and "Move to..." (decision S3). The outline is the view of every type.

### Nesting by drag

- **Every row has a grip**, work rows included. Dropping a row on a container row calls
  `PUT cards/{id}/parent`, the same call the planning page makes, with the same `canParent` rule.
  While a row is dragged, the rows that would refuse it are dimmed, as on the planning page.
- **To take a container out of every container,** drop it on a strip above the first row, "Drop
  here to take it out of its container". The strip appears only while dragging.
- **After a drop** the row moves under its new parent, and the parent opens to show it. A toast
  offers to undo: "Search moved into Accounts. Undo".
- **Drops land on rows, never between them.** The order is the sort (decision S4).
- **The drag is the planning page's pointer drag** (`MobileLayout.md` phase 7). A mouse lifts after
  a small move, and a finger after a long press.
- **On a phone there is no dragging** (`MobileLayout.md` D6). A row's menu has "Move to...", as on
  the planning page.
- **Moving many at once:** row selection and "Move to..." work in the outline as they do in the
  flat table. Rows picked from different levels are offered only the containers above them all
  (`containerBrowse.ts`).

### Phones

A phone shows the outline as an indented list: chevron, title and progress, with no other columns.
This makes it the one browse view a phone gets besides cards, because nesting is the point of the
page (decision S6). Cards stay one tap away.

## 4. Creating containers

### The "New" button

- **It is in the title row.** In a project with several levels it opens a menu: "New Epic", "New
  Feature" and so on, from the project's container types.
- **It opens the quick-add dialog** (`QuickAdd.md`), offering container types only, with a Parent
  picker that `canParent` filters.
- **The new container appears in the outline**, with its parents opened so it can be seen.

### Adding inside a container

- **The last row of an open container is "+ Add to {name}".** It is an inline title box with a
  type select. The select offers the types that container may hold, work types included.
- **Enter creates the card and keeps the box open** for the next one, as the planning page's add
  box does. Breaking an epic into features, and a feature into stories, happens in one place.
- **Only people who can edit the project see either control**, as everywhere else.

The page's intro becomes "{Levels} and the work in them. Plan them into sprints on the planning
page."

## 5. The planning page

Nothing on the planning page changes.

Its Breakdown preset, two level columns side by side, also nests by drag. With the outline there
are two ways to nest, both through the same call and rule. Both are kept (decision S7). The preset
costs nothing to keep, and it suits someone in the middle of planning.

## API and contract

| Change | Where |
| --- | --- |
| `POST api/v1/projects/{id}/sprints/batch` | `SprintsController`, `SprintService`. One transaction |
| `CreateSprintsDto { Sprints: CreateSprintDto[] }` | `AgilePlanner.Dtos`. An addition, so the contract's minor version moves, in both version files |

Everything else uses endpoints that exist: creating a sprint or a card, and setting a parent.

## Phases

Each phase ships alone and leaves the product working. Each one adds browser tests in
`AgilePlanner.IntegrationTests` for what it adds.

| # | Phase | Done when |
| --- | --- | --- |
| 1 | Table by default | A new browser opens every browse page as a table; phones still show cards |
| 2 | New sprint | A sprint is created on the Sprints page with prefilled dates, and an overlap warns |
| 3 | Several sprints | Four sprints are created in one action, or none if one fails |
| 4 | The outline, read-only | Rows nest, open and close at any depth, keep their state, and filter with their ancestors shown |
| 5 | Nesting by drag | A feature is dragged into an epic on the Containers page and the move can be undone; a phone does it with "Move to..." |
| 6 | Creating containers | An epic is created, then broken into features and stories, without leaving the page |

Phases 1 to 3 are small. Phase 4 is the largest, and 5 and 6 build on it.

## Decisions

All eight were confirmed as recommended, on 2026-12-08. The sections above describe the
confirmed choice.

| # | Decision | Options | Confirmed |
| --- | --- | --- | --- |
| S1 | Which pages open as a table | (a) All four browse pages. (b) Sprints and Containers only | **(a)**. They share the hook, and one rule is easier to explain than two |
| S2 | Creating sprints | (a) One at a time, and several at once. (b) One at a time | **(a)**. Teams that run a fixed cadence set up a quarter at once |
| S3 | The outline and the type filter | (a) The outline shows every type; one chosen type is today's flat table. (b) One type shows an outline rooted at that level | **(a)**. One level already has a parent column and moving many rows at once |
| S4 | Reordering siblings by drag | (a) No, the sort decides. (b) A drop between rows reorders, writing the planning page's manual order | **(a)**. A manual order fights the sort. It can be added later as its own sort |
| S5 | Work in the outline | (a) Containers and their work, loaded when opened. (b) Containers only | **(a)**. Seeing what is inside a container is the point of opening it |
| S6 | The outline on a phone | (a) Yes, as an indented list without drag. (b) Cards only | **(a)**. A card grid cannot show nesting |
| S7 | The planning page's Breakdown preset | (a) Keep it. (b) Retire it in favour of the outline | **(a)**. It costs nothing, and it suits planning |
| S8 | Keep the pages at all | (a) Keep them and give each a job (this spec). (b) Remove the lists and keep the sprint and container pages. (c) Leave them as they are | **(a)**. See below |

## Considered and rejected

- **Removing the Sprints and Containers pages.** The sprint and container pages would have to stay:
  - card pages, search results, reports and breadcrumbs all link to `/sprints/{id}` and
    `/containers/{id}`;
  - the lists are the only search over completed sprints and closed containers.

  Removing only the lists saves little, and loses that search.
- **A backlog column beside the outline.** That is the planning page with the Breakdown layout,
  built a second time.
- **Containers as nested cards.** A grid of cards inside cards reads badly past two levels, and it
  wastes the width a desktop has.
- **Creating sprints without dates, as the planning page does.** Dates are what make a sprint more
  than a list, and the Sprints page is where they can be seen.

## As built

All six phases shipped on 2026-12-08, in one pull request with a commit or more per phase. Each
phase added the browser tests its "Done when" names, in `SprintsTests`, `EpicsTests` and
`PhoneTests`.

### Deviations from the design

| Designed | Built | Why |
| --- | --- | --- |
| "New sprint" for anyone who can edit the project | For project admins only | The server lets only a project admin create a sprint, and the planning page shows its name box to admins alone. A member would have met a refusal |
| `POST api/v1/projects/{id}/sprints/batch`, taking a new `CreateSprintsDto` | `POST api/v1/sprints/batch`, taking a list of `CreateSprintDto`: 1 to 12 sprints, all in one project | One sprint is created at `POST api/v1/sprints`, and its DTO already names the project. No DTO is added, so the contract does not move |
| "Each sprint still raises its own lifecycle event" | No event on creation, for one sprint or many | Creating a sprint has never raised one. Activating and completing do. A "created" event is a change of its own |
| End is the start plus the last sprint's length | A length counts its first and last day | Counted from start to end, two weeks from a Monday ended on a Monday, and each sprint of a run began a weekday later than the one before |
| A phone shows the outline (S6) | A phone opens Containers as cards, and its view switch offers the outline. The choice made at a phone's width is remembered apart from a desktop's | `MobileLayout.md` D3 gives phones cards first, and the outline is one tap away |
| The depth control from the timeline, `Show: [Epics] [+ Features] [+ Work]` | One "Expand all" / "Collapse all" button in the outline's header. It opens every container that holds something | It is how the planning page's columns expand. Each row's chevron already opens one level at a time |
| A strip above the first row takes a container out | While a row in a container is dragged, the header row becomes the strip | At the header's own height, nothing under the pointer moves when the drag starts |
| On a phone, a row's menu has "Move to..." | Each row has a "Move" button that opens the same dialog | A phone row has no menu, and one action does not need one |
| "New" opens the quick-add dialog | A form of its own (`NewContainerDialog`): title, type when a level has several, and parent | Quick add places a card in a sprint, a board cell or an epic, and its rules take a container out of an epic, so it cannot put a feature in one. A parent picker there would change every quick add |
| The last row of an open container adds to it | For an editor, every container opens, an empty one too | An empty container could not be opened, so nothing could be added to it |
| Intro: "{Levels} and the work in them. Plan them into sprints on the planning page." | "The {levels} and the work in them. Plan the work on the planning page." | Containers are not planned into sprints; their work is |

### Decided during implementation

- **Only a container's own work is fetched.** The roll-up counts work at any depth, so a container
  whose work all sits in its children would ask for items it does not hold. Its own work is its
  roll-up less its child containers' roll-ups (`ownWork` in `containerOutline.ts`).
- **Picking rows came with the outline** (phase 4), not with dragging (phase 5). The flat table's
  selection tests ran on the outline as soon as it became the default.
- **"Plan several" offers whole weeks**, one to four, and the last sprint's length when that is not
  a whole number of weeks.
- **A sprint is edited from its row.** Each row of the sprints table ends in a pencil that opens
  the edit dialog in place, so dates change without opening the sprint.
- **Picking rows moves nothing.** The row of actions for picked containers takes the place of the
  counts above the table, at the same height. When the picks include the top level, it says why
  "Move to..." is disabled.
- **Every move gets its own notice.** A move made while the last notice showed would otherwise
  inherit its timer, and the click a drag makes would close it, Undo and all.

# Planning layouts and container views

> **Status:** Implemented - all five phases, decisions P1-P8 as confirmed. Builds on
> `CardHierarchy.md` (Implemented) and `EpicsPage.md` (Implemented). Replaces the planning page's
> fixed backlog/sprints/epics columns. The sections below say where the build differs from the
> design.

## Summary

The card hierarchy made containers data: a project can have features, epics and its own levels.
Four screens still assume there is one container type:

1. **The planning page** shows one level of containers at a time, so a feature that is in no epic
   appears nowhere while epics are shown. It cannot be dragged into an epic.
2. **The Epics page** lists every level behind a filter, but its name, its navigation entry and
   its URLs say "epics". There is no page that reads as "Features".
3. **The timeline** nests features under epics, but only the top row of each group can be
   collapsed, and a container's bar knows nothing about the dates of the work inside it.
4. **The planning page's columns** are a fixed set of three toggles. A team that plans features
   into epics, and then features into sprints, needs different columns for each job.

This spec proposes:

- **Layouts** for the planning page: an ordered set of one to three columns, each one of Backlog,
  Sprints, or a hierarchy level. Built-in presets cover the common jobs. Users save their own and
  switch between them from one menu. Project admins can share a layout with the project.
- **Containers that move like cards.** A container's grip can be dragged onto a sprint (plans it,
  as today) or onto a container on a higher level (puts it in that container). Each level column
  starts with a "No {level}" bucket listing the containers that are not in one yet.
- **One page per level.** The Epics page becomes the browse page for any level: "Features",
  "Epics", or a custom level, each with its own navigation entry, URL and heading.
- **A timeline that expands at every depth and rolls dates up.** Every container row can be
  expanded. A roll-up span shows where the work inside a container actually falls, and an undated
  container gets a ghost bar from its children.

## What the code does today

| Problem | Where | What happens |
| --- | --- | --- |
| No way to put a feature in an epic from planning | `ProjectDetailPage.tsx`, the containers panel | The panel shows containers on one level (`containerRank`). Buckets list direct children as card rows. A feature with no parent is only listed when the Features level is picked, and then no epic is on screen to drop it on. The card editor's Parent picker works, one card at a time. |
| Child containers are flat rows | `EpicBucket.tsx`, `BucketShell.tsx` | A feature inside an epic bucket is a plain card row. It cannot be expanded, and its own count is not shown. `CardHierarchy.md` asked for expandable child rows; they were not built. |
| The Epics page is epics by name only | `EpicsPage.tsx`, `AppLayout.tsx` | The page lists every container with an "any level" filter. The nav entry, heading, URLs (`/epics`, `/epics/{id}`, `/epics/none`) and empty states all say "epic". |
| Nested timeline rows do not collapse | `TimelineChart.tsx`, `TimelineRow` | The expand button is drawn only when `depth === 0`. A feature under an epic always shows all of its work. |
| No date roll-up | `TimelinePage.tsx`, `toItem` | A bar is drawn from the card's own start and due dates. A container without dates shows "Unscheduled" even when all of its work is scheduled. |
| Fixed columns | `ProjectDetailPage.tsx`, `PANELS_WITH_EPICS` | Two or three of `backlog`, `sprints`, `epics`, stored in `localStorage` per project. One level column at most, in a fixed position. |

## Goals

- Put a feature in an epic, or move it to another epic, by dragging, with the same rule
  (`canParent`) that the server applies.
- Let a user arrange the planning page for the job at hand and come back to it.
- Make every level a first-class page: features get the browse page epics have.
- Show the real schedule of a container on the timeline, at any depth.
- Name no level or type in code. Everything reads levels, ranks and type flags, as
  `CardHierarchy.md` requires.

## Non-goals

- Programs keep their own planning page. Layouts are for regular projects.
- Columns do not get their own filters in this work. "Hide completed" and the sort stay page-wide.
- Column widths are equal. Resizable columns can come later without changing the stored layout.
- Dragging a container's bar on the timeline does not move its children (decision P7).

## 1. Layouts on the planning page

### What a layout is

A **layout** is a name and an ordered list of one to three **columns**. A column is one of:

| Column kind | Shows | Notes |
| --- | --- | --- |
| `backlog` | Open work in no sprint, as today | One per layout |
| `sprints` | Sprint buckets, as today | Reads "Boards" when the project has sprints off. One per layout |
| `level` + `levelId` | A bucket per container on that level, with a "No {level}" bucket first | One per level per layout |

A layout names levels by id, never by type, so a custom level works the same as Epic. A layout
holds no project ids, sprint ids or card ids, so the same layout works in every project.

```mermaid
classDiagram
    class PlanningLayout {
        long Id
        Guid OwnerUserId
        long? ProjectId
        string Name
        int SortOrder
        DateTime UpdatedAt
    }
    class PlanningLayoutColumn {
        long Id
        long LayoutId
        int Position
        string Kind
        long? LevelId
    }
    class HierarchyLevel {
        long Id
        int Rank
        string Name
    }
    PlanningLayout "1" --> "1..3" PlanningLayoutColumn : columns
    PlanningLayoutColumn --> "0..1" HierarchyLevel : level column
```

- **`ProjectId` is null for a personal layout**, which the owner sees in every project. It is set
  when a project admin shares a layout with a project; everyone in that project then sees it
  (decision P1).
- **Columns are rows, not JSON.** A level column has a foreign key to its level with
  `ON DELETE CASCADE`, so deleting a level removes the column instead of leaving a dangling id.
  That can leave a gap in the positions, so a column has an id of its own and its position only
  orders it.
  A layout left with no columns falls back to the default preset when opened.
- **Limits:** 1 to 3 columns, names up to 80 characters, 25 personal layouts per user.

### Presets

Presets are not stored. The client builds them from the project's features and the levels its
types use, so they fit each project without setup. A project with sprints off reads "Boards" in
place of "Sprints".

| Preset | Columns | For |
| --- | --- | --- |
| Backlog and sprints | Backlog, Sprints | Sprint planning. Today's default |
| Sprints and {top level} | Backlog, Sprints, {top level} | Today's three-column view |
| Breakdown | {top level}, {next level}, Backlog | Putting features in epics, and work in features |
| Plan {lowest plannable level} | {lowest plannable level}, Sprints | Dropping features on sprints |

"Top level" is the highest level the project's types use below the program boundary, usually
Epic. A preset that would repeat a column, or needs a level the project does not use, is not
offered. For example, Breakdown needs two container levels.

### Choosing a layout

The column toggle buttons are replaced by a layout menu in the page header. The last layout used
is remembered per project in `localStorage`. It is a convenience: losing it opens the default
preset, which is today's behavior.

```
+--------------------------------------------------------------------------------------------------+
| Planning                                Layout: [ Breakdown        v ]   Hide completed [x]      |
|                                                                          Sort: [ Default  v ]    |
+--------------------------------------------------------------------------------------------------+
                                        +--------------------------------------+
                                        | PRESETS                              |
                                        |   Backlog and sprints                |
                                        |   Sprints and Epics                  |
                                        | * Breakdown                          |
                                        |   Plan Features                      |
                                        | MY LAYOUTS                           |
                                        |   Release review                     |
                                        | SHARED IN THIS PROJECT               |
                                        |   Team refinement                    |
                                        |--------------------------------------|
                                        |   Save as new layout...              |
                                        |   Manage layouts...                  |
                                        +--------------------------------------+
```

### Changing columns

Each column header has a menu. Changes apply at once, so the page is never in an edit mode.

```
+-------------------------------+-------------------------------+-------------------------------+
| Epics                  [v][x] | Features               [v][x] | Backlog                [v][x] |
+-------------------------------+-------------------------------+-------------------------------+
         +---------------------------+
         | SHOW IN THIS COLUMN       |
         |   Backlog                 |   (disabled: already shown)
         |   Sprints                 |
         |   Features                |   (disabled: already shown)
         | * Epics                   |
         |   Initiatives             |
         |---------------------------|
         |   Move left               |
         |   Move right              |
         |   Remove column           |
         +---------------------------+
```

- **Add a column:** with fewer than three columns, a narrow "+ Add column" strip sits at the right
  edge. It opens the same "Show in this column" list.
- **Remove:** the `[x]` is hidden when only one column is left (decision P3).
- **Unsaved changes** show next to the menu: `Layout: Breakdown (changed)  [Save] [Save as...]`.
  - **Save** writes to the layout when it is the user's own, or a shared one and the user is a
    project admin.
  - **Save as** is always offered. A preset can only be saved as a new layout.
  - Leaving the page keeps the changes for this project until the user picks another layout. They
    are kept in `localStorage`, like the last layout used.

**Manage layouts** is a dialog: rename, reorder, delete, and (project admins) "Share with this
project" / "Stop sharing". A shared layout stays owned by the admin who shared it. Other admins can
edit it, and members can only "Save as".

### Columns a project cannot show

A layout works in every project, but not every project has every column. A sprints column in a
project with sprints off still reads "Boards" and works. A level column whose level the project's
types do not use, or any column when the project's containers feature is off, shows a muted card
in its place:

```
+-------------------------------+
| Initiatives                   |
|                               |
|   This project has no         |
|   Initiative types.           |
|   [ Change column v ]         |
+-------------------------------+
```

The layout keeps its shape, so switching projects does not shuffle columns.

### Phones

On narrow screens (`Specs/MobileLayout.md`) the columns stack today. With layouts, a phone shows
one column at a time, with the layout's columns as tabs at the top. A phone gets no dragging
between columns; the card editor's Parent and Sprint pickers do the same job there. So does
"Move to..." in a card's menu, which offers every level and sprint whatever the layout's columns
are ([MobileLayout.md](MobileLayout.md) D6).

### API

```
GET    api/v1/projects/{id}/planning-layouts     my personal layouts + layouts shared in this project
POST   api/v1/projects/{id}/planning-layouts     { name, columns[], shared }
PUT    api/v1/planning-layouts/{layoutId}        { name?, columns?, sortOrder? }
PUT    api/v1/planning-layouts/{layoutId}/share  { projectId | null }   project admins only
DELETE api/v1/planning-layouts/{layoutId}
```

- `columns[]` is `{ kind, levelId? }` in order. The server checks the count, the kinds, that no
  column repeats, and that each level exists.
- Coded errors, in the usual way: `planningLayouts.nameRequired`, `planningLayouts.nameTooLong`,
  `planningLayouts.columnCount`, `planningLayouts.unknownColumn`, `planningLayouts.duplicateColumn`,
  `planningLayouts.levelNotFound` and `planningLayouts.tooMany`. A change the caller may not make
  is a 403, and someone else's personal layout reads as not found.
- New DTOs: `PlanningLayoutDto`, `PlanningLayoutColumnDto`, `SavePlanningLayoutDto` and
  `SharePlanningLayoutDto`. They live in `AgilePlanner.Dtos` with every other DTO, so they are
  additions to contract 3.7.0, which is not yet published; no version moves.

### Moving off the old columns

Today's `agileplanner.planning.panels.{projectId}` value maps onto a preset the first time the page
opens: backlog+sprints is "Backlog and sprints", any choice with epics is "Sprints and {top level}".
Nothing changes on the server, and the old key is removed once read.

## 2. Putting features in epics

### Containers move like cards

A container bucket's grip (the `::` handle that plans it today) becomes a general move handle. What
a drop does depends on where it lands:

```mermaid
flowchart TD
    G["Drag a container's grip"] --> T{"Dropped on"}
    T -->|"a sprint"| P["Plan it: preview, then move its open work (as today)"]
    T -->|"a container on a higher level"| C{"canParent allows it?"}
    C -->|yes| S["PUT cards/{id}/parent: it is now inside that container"]
    C -->|no| R["Bucket was dimmed while dragging; nothing happens"]
    T -->|"a 'No {level}' bucket"| N["PUT cards/{id}/parent with null: it leaves its container"]
    T -->|"the backlog"| X["Plannable: plan its work back to the backlog. Otherwise refused."]
```

While anything is dragged, every bucket that would refuse it is dimmed, using the same
`canParent` check the planning page already runs for cards. A drop runs no new server rule:
`PUT cards/{id}/parent` already applies `CardHierarchy.CanParent`.

### The "No {level}" bucket

Every level column starts with a bucket of the containers that could go in this level but are in
none. For the Epics column, that is every feature (or other lower container) that no container on
the Epic level holds. It is the source the planning page lacks today.

- It lists **containers only**. Work with no parent is already in the Backlog column, and listing
  it twice would make the column long and confusing (decision P8). An "Include work" toggle that
  added it was removed on 2026-12-05: turned on, it repeated most of the backlog.
- It shows only when it holds something, or while a card it can take out is dragged, so that there
  is somewhere to drop it. An empty `No Epic (0)` above every column was noise. It appears a moment
  after the drag starts, so that it does not shift the dragged row out from under the pointer.
- Dropping a card on it clears the card's parent when that parent is on the column's level. A story
  in a feature leaves the feature by the Features column's bucket; the Epics column's refuses it,
  since clearing the parent there would take the story out of its feature. The
  "Remove from epic" strip that appeared while dragging is replaced by it.

### Child containers expand inside a bucket

A feature inside an epic bucket becomes an expandable row with its own count, so an epic reads as
a tree. Its work shows when expanded.

```
+-------------------------------+-------------------------------+-------------------------------+
| Epics                  [v][x] | Features               [v][x] | Backlog                [v][x] |
+-------------------------------+-------------------------------+-------------------------------+
| > No Epic (2)                 | > No Feature (3)              | AGP-41 Login form          3  |
|     :: Search          0/4    |     AGP-41 Login form         | AGP-44 Reset email         2  |
|     :: Export          1/6    |     AGP-44 Reset email        | AGP-45 Audit log           5  |
|                               |     AGP-45 Audit log          |                               |
| v :: Accounts   60%   [+][e] | v :: Login       3/5  [+][e]  |                               |
|     v :: Login         3/5    |     AGP-12 Remember me     2  |                               |
|         AGP-12 Remember me    |     AGP-13 Lockout         3  |                               |
|         AGP-13 Lockout        | > :: Search      0/4  [+][e]  |                               |
|     AGP-50 SSO spike          | > :: Export      1/6  [+][e]  |                               |
| > :: Billing    20%   [+][e] |                               |                               |
+-------------------------------+-------------------------------+-------------------------------+

  Drag ":: Search" from "No Epic" (or from the Features column) onto "Accounts":
  Search's parent becomes Accounts, and it moves under Accounts in both columns.
```

`::` is the grip, `[+]` adds a card into the container, `[e]` opens it in the card editor.

### Many at once

Dragging moves one container. Moving twenty features is a job for the level page (section 3),
whose table gets row selection and a "Move to..." action with a container picker. The picker
applies the same `canParent` filter as the card editor's Parent picker.

## 3. One page for every level

### One page, narrowed by level

Revised on 2026-12-06 (decisions P4 and P5). Each level first had a page and a navigation entry
of its own, which filled the menu with entries that shared one icon. They are now one Containers
page.

The Epics page and its detail page become the pages for any level. The project navigation has one
"Containers" entry, a page listing the containers on every level the project's types use. A type
filter narrows the list to one level.

```
Project nav (a project using Feature and Epic types)

  Planning
  Board
  Sprints
  Containers      -> /projects/{id}/containers                     every level
                     /projects/{id}/containers?level={featureLevelId}  Type: Features
  Timeline
  ...
```

```mermaid
graph LR
    N["Nav: Containers"] --> H["Containers page<br/>/containers"]
    H -->|"Type: Features"| H1["/containers?level={featureId}"]
    H -->|open| D["Container page<br/>/containers/{cardId}"]
    H1 -->|open| D
    H -->|"No Feature"| U1["/levels/{featureId}/none"]
    D -->|"breadcrumb: Epic"| D2["Container page<br/>(its parent)"]
    O1["/epics"] -.->|redirect| H2["/containers?level={epicId}"]
    O2["/epics/{cardId}"] -.->|redirect| D
    O3["/levels/{levelId}"] -.->|redirect| H1
```

- **Routes:**
  - `/projects/{id}/containers` lists every container, and `?level={levelId}` narrows it to one
    level. A project whose types use one level gets that level without the parameter, and no
    type filter.
  - `/projects/{id}/levels/{levelId}/none` is the work and containers in no container of that
    level.
  - `/projects/{id}/containers/{cardId}` is one container.
  - The URLs use the level's id, since a level can be renamed.
  - The old `/epics`, `/epics/none` and `/epics/{id}` routes redirect, and so does each level's
    own page from before, `/levels/{levelId}`, so bookmarks and links keep working (decision P5).
- **Navigation:** one "Containers" entry, where "Epics" was, with the same icon. It stays marked
  on a container's page and on a "No {level}" page. The project's "Containers" feature switch
  gates it (decision P4).
- **Plural names:** a level gains a `PluralName` (and `PluralNameKey` for the seeded ones:
  "Features", "Epics", "Program Epics"). System admins edit it next to the name in Settings, Card
  hierarchy. The type filter uses it (decision P6).

### Every level, and one level

The page keeps the Epics page's search, filters, cards/table switch and health summary.

With every level shown, the table has a Type column and each card names its level. Every level
with something in its "No {level}" bucket gets a row of its own at the end.

Once the type filter picks one level, the page is that level's. It shows its own "No {level}" row,
and two things that need the level above:

```
+----------------------------------------------------------------------------------------------+
| Containers                                                        [Cards | Table]            |
| 12 open - 3 overdue - 2 not in an Epic                                                       |
|                                                                                              |
| [ Search features... ]  Type: [Features v]  Status: [Open v]  Epic: [Any v]  Sort: [Due v]   |
|                                                                                              |
| [ ] Ref      Title              Epic         State        Progress        Due        Points   |
| [x] AGP-20   Login              Accounts     In progress  ======--  3/5   Dec 12     13       |
| [x] AGP-31   Search             -            New          --------  0/4   -           8       |
| [ ] AGP-33   Export             -            New          ==------  1/6   Jan 30     21       |
| [ ] AGP-36   Invoices           Billing      In progress  ====----  2/4   Jan 9      13       |
|                                                                                              |
| 2 selected   [ Move to... v ]  [ Clear ]                                                     |
| -------------------------------------------------------------------------------------------- |
| Not in a Feature: 14 items                                                         [ Open ]  |
+----------------------------------------------------------------------------------------------+
```

- **A parent column and filter**, named for the level above ("Epic"). The filter has "Any",
  "None" and each container on that level.
- **Row selection and "Move to..."**, in the table view, for moving many containers at once.
  "Move to" offers containers that `canParent` allows, and "No Epic".
  - With every level shown, the picks may be on different levels. They are offered only the
    containers above them all, and the way out only when the project has a level above them all,
    named "No container" since they leave containers on different levels.
  - Picks with nowhere to go, such as an epic with a feature in a project without program epics,
    leave "Move to..." disabled.
- **Creation stays on the planning page**, as `EpicsPage.md` decided, which the menu reaches.

### The container page

The epic detail page becomes the container page, for any level:

- A breadcrumb of its parents: `Program Epic: Platform  >  Epic: Accounts  >  Feature: Login`.
- Its child containers, as expandable rows with their own progress. The detail page already
  shows them.
- Its work. The list shows what sits straight in it, and its progress counts work at any depth,
  as now.

## 4. The timeline

### Every container expands

The expand control moves from "groups" to "any row that has children". A feature under an epic
expands and collapses on its own. Which rows are open is remembered per project in `localStorage`.

A **depth control** in the header opens or closes a whole level at once:

```
Show: [ Epics ] [ + Features ] [ + Work ]
```

"Epics" shows the top containers only, "+ Features" opens them one level, and "+ Work" opens
everything. The buttons are built from the levels on the timeline, so a project with Initiatives
gets four.

### Dates roll up

Each container row draws up to two things:

- **Its own bar**, from its start and due dates, as today. It can still be dragged and resized.
- **A roll-up span** from the earliest start to the latest due date of everything under it, at
  any depth, open or collapsed. It is a thin line under the bar. It cannot be dragged, because it
  is not stored.

```
                                 Nov            Dec            Jan            Feb
                                 |              |              |              |
v Accounts     Epic      60%     [==============================]
                                 :--------------------------------------:          roll-up
    v Login    Feature   3/5        [============]
        AGP-12 Remember me            [====]
        AGP-13 Lockout                     [======]
    > Search   Feature   0/4     (no dates)       {////////////////////}           ghost bar
> Billing      Epic      20%                 [================]
                                             :-----------------------------!       runs late
```

| Case | Drawn | Why |
| --- | --- | --- |
| The span is inside the container's own dates | Own bar, span underneath | Normal |
| The container has no dates | A ghost bar `{////}` over the span, with a "Set dates from work" button after it | The container is scheduled in practice, through its work |
| The span runs past the container's due date | The span's overflow is drawn in the warning color and ends in `!` | The plan and the work disagree. The warning color is the one the timeline already uses for late items |
| Nothing under it is dated | Nothing beyond the own bar | No span to draw |

- **What counts:** cards under the container at any depth that have a start or a due date.
  Markers are not counted, and nor are closed cards, so a container's span is where its open work
  falls. On a program timeline the span includes child projects' work, as the progress figure
  already does.
- **"Set dates from work"** writes the span to the container with the existing schedule call
  (`PUT cards/{id}/schedule`), one card. It is offered for a container that has no dates, or whose
  span runs outside them. Types with `ChildrenWithinDates` are unaffected: their work cannot fall
  outside their dates, because the server refuses it.
- **Computed in the browser** from the cards the timeline already loads (`useGetProjectCardsQuery`,
  and `ProgramTimelineItemDto` on programs). No new endpoint.

### Features without an epic

A feature in no epic is already a top row of its own (`nest()` treats any container whose parent
is not on the timeline as a group). With the depth control set to "Epics", those rows stay visible
among the epics, collapsed, so turning the depth down never hides a container.

## Phases

All phases go into one PR, one or more commits per phase, as the card hierarchy did. Each phase
leaves the product working. Plural level names came first, ahead of phase 1, because the
timeline's depth control names its steps by them.

| # | Phase | Ships | Done when |
| --- | --- | --- | --- |
| 1 | Timeline depth | Expand at any depth, the depth control, remembered rows | A feature under an epic collapses on its own, and "+ Features" opens every epic one level |
| 2 | Timeline roll-up | Roll-up spans, ghost bars, overflow, "Set dates from work" | An undated epic whose work is scheduled shows a ghost bar, and one click dates it |
| 3 | Containers move | The general grip, "No {level}" bucket, expandable child rows in buckets | A feature in no epic is dragged into an epic on today's planning page |
| 4 | Level pages | Level and container routes, redirects, nav per level, outside-level counts, parent column and filter, "Move to..." | Features have a page in the nav, and twenty features move to an epic in one action |
| 5 | Layouts | Tables, API, presets, layout menu, column menus, save, manage, share | A user builds "Epics, Features, Sprints", saves it, and opens it in another project |

Phases 1 and 2 are independent of the rest and the quickest to show. Phase 3 fixes problem 1 on
today's page, before layouts exist. Phase 5 is the largest and builds on 3, because the Breakdown
preset is only useful once containers can be dragged.

## Decisions

All eight were confirmed as recommended, on 2026-11-28. The sections above describe the confirmed
choice.

| # | Decision | Options | Confirmed |
| --- | --- | --- | --- |
| P1 | Who owns a layout? | (a) Personal only. (b) Personal, plus layouts a project admin shares with the project. (c) Every layout is the project's, editable by its members | **(b)**. A team refinement session can open the same columns, and personal layouts stay personal |
| P2 | Where does a personal layout apply? | (a) In every project. (b) In the project it was made in | **(a)**. Layouts name levels, not projects. Columns a project cannot show become a placeholder, so the layout keeps its shape |
| P3 | How many columns? | (a) 2 to 3, as today. (b) 1 to 3 | **(b)**. One wide Breakdown column is useful on a laptop, and nothing is lost by allowing it |
| P4 | Navigation for levels | (a) One entry per level used, with the plural name. (b) One "Containers" entry with level tabs on the page | **(a)**. Features are as easy to find as epics, the entry count is bounded by the levels (three by default), and a project that only uses epics sees no change. Revised on 2026-12-06 to **(b)**, with a type filter in place of tabs: an entry per level filled the menu with entries that shared one icon |
| P5 | URLs | (a) New `/levels/{levelId}` and `/containers/{cardId}`, old routes redirect. (b) Keep `/epics` and add `?level=` | **(a)**. A feature at `/epics/42` would read wrong in every shared link. Revised on 2026-12-06 with P4: the list is `/containers`, with `?level={levelId}` for one level, and `/levels/{levelId}` redirects there. `/levels/{levelId}/none` stays |
| P6 | Plural level names | (a) Add `PluralName`, editable. (b) Use the singular everywhere ("Feature", "Epic") | **(a)**. Headings and nav read "Features" and "Epics", as the app does today for epics |
| P7 | Dragging a container's bar on the timeline | (a) Moves the container only, as today. (b) Moves its children by the same number of days | **(a)** for now. Moving children rewrites many cards' dates in one drag; it can come later as an explicit "Move with work" action |
| P8 | What the "No {level}" bucket lists | (a) Containers only, with an "Include work" toggle. (b) Containers and work | **(a)**. Unparented work is already the backlog column. The toggle was removed on 2026-12-05: turned on, it repeated most of the backlog |

## Considered and rejected

- **Saved layouts in `localStorage`.** Layouts are worth keeping across devices, and sharing needs
  the server. The last layout used stays in the browser, since losing it costs nothing.
- **A free-form board builder** (any filter in any column). It overlaps saved searches and the
  board, and makes drag targets ambiguous: what does dropping on "my overdue bugs" do? Each column
  kind here has exactly one meaning for a drop.
- **Two-level columns in one bucket list** (epics with their features inline as the only view).
  It works for two levels and breaks down at three or more. Separate level columns scale with the
  hierarchy.
- **Auto-extending a container's dates to its work.** It hides the disagreement the overflow marker
  is meant to show. "Set dates from work" does the same thing on purpose.

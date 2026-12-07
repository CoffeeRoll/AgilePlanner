# Dependency graph

> **Status:** Implemented - all six phases, decisions G1-G9 as confirmed. Builds on card links
> (`CardLinksController`) and link types (Settings, Link types), `CardHierarchy.md` (Implemented)
> and `PlanningLayouts.md`. "Where the build differs", below the summary, lists what changed on the
> way.

## Summary

Cards can already be linked: "Blocks", "Enables", "Must be done before", "Relates to", and any
custom type a system admin adds. Links are made one at a time in the card editor, and only that
card's links can be seen. Nothing shows the links among a sprint's work. A team cannot see that a
story planned for this sprint waits on a task planned for the next one, or that half of a sprint is
one chain of work that has to happen in order.

This spec proposes a **Dependencies page**: a directed graph of the cards in a scope and the links
between them, edited in place.

- **A scope** picks what to show: one card and the cards linked to it, a sprint, a container (a
  feature, an epic, or any other level) with everything inside it, the whole backlog, or
  everything: the backlog with every sprint that is not completed.
- **The graph** draws each linked card as a node and each link as an arrow, from the card that
  finishes first to the card that waits on it. Cards outside the scope that are linked into it show
  as muted nodes, so a link to another sprint is never hidden.
- **The side list** holds the cards in the scope that have no links. It can be searched, and a card
  dragged from it onto the graph can then be linked.
- **Editing:** drag from a node's dot to another node to link them. Select an arrow to change its
  type, reverse it, or remove it.
- **Checks:** every link that sets an order is checked against the plan. A prerequisite planned
  later than the card that waits on it, or not planned at all, is an error. Two linked cards in the
  same sprint are a warning, because the team has to sequence them inside the sprint. Loops are
  errors. Problems are listed beside the graph and counted on the planning page's sprint headers.
- **Two layouts:** Flow (left to right, in dependency order) and Sprint lanes (one column per
  sprint, in sprint order). In Sprint lanes, an arrow that points backwards is out of order, which
  can be seen at a glance.

## Where the build differs

- **Done cards.** A link to a done card is fine as well as one from it: once the waiting card is
  done, nothing waits.
- **Inside a lane,** cards run left to right by their chains rather than top to bottom, so a chain
  inside one sprint reads the same way as the Flow layout. A lane grows wider for a long chain.
- **Dropping a link on a card.** React Flow connects only when a drag ends on a dot; the page also
  links when it ends anywhere on a card, which is what "drop on a card" in the spec means.
- **Level names in the scope picker** are the level's name as the card carries it ("Epic"), since
  plural names arrive with `PlanningLayouts.md`.
- **Entry points.** A sprint's and a container's bucket on the planning page get a graph icon in
  their header; the sprint and epic pages get a "Show dependencies" button. The card editor's
  "Show in graph" is beside "Linked work", which only the full editor shows.
- **Problem counts** list only the sprints that have problems.
- **Planning from any scope.** Added once the first build was tried (2026-12-01): an Everything
  scope, Sprint lanes as the default wherever the project uses sprints, a lane for every open
  sprint, and a New sprint button. A backlog card dragged into a sprint left the backlog scope's
  graph, and a container's graph opened with no sprint lanes to drag into.
- **The backlog column on the right** (2026-12-02). Sprint lanes first put the backlog after the
  sprints, then before them; it is after them again by default, with both as choices. Unplanned work
  comes after everything planned, so a sprint card that waits on a backlog card points right to
  left like any other out-of-order pair.
- **A feature switch** (decision G7, revisited on 2026-12-01). Projects can turn the page off in
  their settings, as with the timeline. See "Where it lives" and "Projects", below.
- **Libraries.** `@xyflow/react` 12.12 (the 12 line; 13 had been out a week) and `@dagrejs/dagre`
  3.1.3. An incremental `npm install` added them without re-resolving the workspace.

## What the code does today

| Area | Where | What happens |
| --- | --- | --- |
| Links | `CardLink`, `CardLinksController`, `CardLinkService` | A link is directed: source, target, link type. It can cross projects the caller can see. Self-links and a second link between the same two cards, in either direction, are refused. Nothing checks for loops. |
| Link types | `LinkType`, Settings, Link types (system admins) | Built-ins: Blocks / Is blocked by (id 1), Enables / Is enabled by (2), Relates to (3, symmetric), Must be done before / Must be done after (4). A type is two labels. Nothing says which types mean "this has to happen first". |
| Reading links | `GET cardlinks?cardId=` | One card at a time. `CardLinkRepository.GetForCardsAsync` can read the links of many cards, but no endpoint uses it, so no screen can show a sprint's links. |
| Making links | `CardEditorDialog.tsx`, Links section | Pick a relation and a card from a typeahead, one link at a time. Links save at once. There is no way to change a link's type or direction; it has to be removed and made again. |
| Planning | Planning page, Sprints page, timeline | None of them show links. A card that waits on work in a later sprint looks like any other card. The "Blocked" marker (`IsBlocked`) is a manual flag and is not related to links. |
| Libraries | `AgilePlanner.WebReact/package.json` | No graph or diagram editor. `mermaid` is there to render Markdown, and it cannot edit. |

## Goals

- See every dependency among a sprint's, a container's, or the backlog's work on one screen.
- Find, before a sprint starts, work that waits on something planned later or not planned at all,
  and chains of dependent work inside one sprint.
- Add, change, reverse and remove links without opening cards one by one.
- Keep the rule about which links mean order in data (on the link type), not in code.
- Usable without a mouse: every action on the graph has a keyboard path, and a table view shows
  and edits the same links.

## Non-goals

- **Program-wide graphs.** A program's child projects can link to each other, and a program scope
  can come later on the same API. This work is for regular projects.
- **Arrows on the timeline.** The checks here could drive them, but drawing links on the timeline
  is a separate change.
- **Scheduling from links.** Nothing moves a card's sprint or dates because of a link, except the
  optional drag in phase 6, which the user does on purpose.
- **Saved positions, notes and frames.** Node positions are computed (decision G4). Boxes around a
  parent's children are not drawn; a node shows its parent as a chip instead.
- **Live updates.** The page refetches after its own changes. Another user's changes show on the
  next load, as on every other page today.

## 1. Which links set an order

A link type gets one new setting: **Sets an order**. When it is on, "A {type} B" means A has to
finish before B can start, and links of that type are drawn as arrows and checked against the plan.
When it is off, the link is drawn but never checked.

| Type | Reads | Sets an order |
| --- | --- | --- |
| Blocks / Is blocked by | A blocks B | On |
| Enables / Is enabled by | A enables B | On |
| Must be done before / Must be done after | A must be done before B | On |
| Relates to | A relates to B | Off, and cannot be turned on |
| A custom type | as its labels say | Off until a system admin turns it on |

A symmetric type (the same label both ways, like "Relates to") has no direction, so it cannot set
an order. The server refuses it with `linkTypes.symmetricCannotOrder`.

The setting is a column on the existing table in Settings, Link types:

```
+---------------------------------------------------------------------------------------------+
| Link types                                                                                  |
| How cards can be linked. A type that sets an order means the first card has to finish       |
| before the second can start; the dependency graph checks those links against the plan.      |
|                                                                                             |
|  Forward               Reverse                Sets an order                                 |
|  Blocks                Is blocked by          [x]                          built-in         |
|  Enables               Is enabled by          [x]                          built-in         |
|  Relates to            Relates to             [ ]  (no direction)          built-in         |
|  Must be done before   Must be done after     [x]                          built-in         |
|  Duplicates            Is duplicated by       [ ]                          [ Delete ]       |
|                                                                                             |
|  [ Forward label ]  [ Reverse label ]  [ ] Sets an order                   [ Add ]          |
+---------------------------------------------------------------------------------------------+
```

**Arrows always point from the card that finishes first.** A link is stored as "source
{ForwardLabel} target" (the card editor swaps the two ends when the reverse label is picked), so
the arrow is always source to target. For "Must be done before" that is already the order. A custom
type whose forward label reads the other way ("Depends on") would draw its arrows backwards; the
settings text says so, and such a type should be added as "Is needed by / Depends on".

## 2. The page

### Where it lives

- **Route:** `/projects/{projectId}/dependencies`, with the scope in the query, so every view can
  be linked and bookmarked:
  - `?sprint={sprintId}`
  - `?container={cardId}`
  - `?card={cardId}&depth={1-3}`
  - `?backlog`
  - `?all`, for Everything
  - none: the active sprint, or the backlog when no sprint is active or sprints are off.
- **Navigation:** a "Dependencies" entry after the level entries and before Timeline, in every
  regular project that has the page on (decision G7).
- **Feature switch:** project settings, Features, "Dependencies". On for every regular project,
  including each one that existed before the switch did; off for programs, which never showed the
  page. Off, the navigation entry and every shortcut below are gone, the planning page stops asking
  for problem counts, and the page itself says the graph is off, with a link to the settings for a
  project admin, as the timeline does. Like the other switches, it hides the page; the API stays
  open.
- **Shortcuts in:**
  - a sprint's menu, on the planning page and the Sprints page: "Show dependencies";
  - a container's menu, in its planning bucket and on its container page: "Show dependencies";
  - the card editor's Links section: "Show in graph", which opens the card's scope.

### What a scope holds

| Scope | In scope | Notes |
| --- | --- | --- |
| A card | The card and every card within 1 to 3 links of it, in either direction, over any type | Depth 2 by default (decision G6). Any card can be picked, a story or a container |
| A sprint | Every card planned in the sprint, done or not | A plannable container in the sprint is a card like any other |
| A container | Every card under it, at any depth | The container itself is not a node; its own links show in its parent's scope |
| The backlog | Every open card in no sprint | Allowed at first, with limits ("Size and the backlog scope", below) |
| Everything | The backlog, and every card in an active or planned sprint | A card moved between the backlog and a sprint stays in scope. Completed sprints come in only as the other ends of links |

Then:

- **On the graph:** each card in scope with at least one link the user can see, plus the card at
  the other end of each of those links. Those other ends are **outside** cards: drawn muted, with
  their sprint, and with their project's key when it is another project.
- **In the side list:** each card in scope with no links.

A card scope has no outside cards: everything it reaches is in scope. Its outer ring may have more
links than are drawn, and a node with links past the edge shows a "+3" marker that opens the scope
on that card.

### The page at a glance

```
+----------------------------------------------------------------------------------------------------+
| Dependencies   Show: [ Sprint 15 - Checkout         v ]    Layout: ( Flow ) (*Sprint lanes )       |
|                Backlog: [ On the right v ] [x] Every sprint  [ + New sprint ]                      |
|                New links: [ Blocks v ]  [ ] Hide done  [ ] Only problems  [ Links: All v ]         |
|                                                          [ Fit ] [ Tidy ]  [ Graph | Table ]       |
+----------------------------------------------------------------------------------------------------+
| 8 on the graph - 1 out of order - 1 not planned - 2 in the same sprint                             |
| Longest chain in Sprint 15: 3 cards                                                                |
+-------------------------+----------------------------------------------------+---------------------+
| NOT LINKED (6)          |                                                    | PROBLEMS (4)      < |
| [ Search...         ]   |                                                    |                     |
| [ ] Whole project       |    ( graph canvas: see "Nodes",                    | ! Out of order      |
|                         |      "Arrows" and "Layouts" )                      |   PAY-4 > CHK-13    |
| [S] CHK-18              |                                                    |   [ Show ]          |
|     Promo codes         |                                                    | ! Not planned       |
| [B] CHK-19              |                                                    |   CHK-30 > CHK-16   |
|     Rounding on refunds |                                                    |   [ Show ]          |
| [T] CHK-20              |                                                    | = Same sprint       |
|     Receipt email       |                                                    |   CHK-15 > CHK-12   |
| [T] CHK-22              |                                                    |   [ Show ]          |
|     Address lookup      |                                                    | = Same sprint       |
| ...                     |                                              [map] |   CHK-12 > CHK-13   |
+-------------------------+----------------------------------------------------+---------------------+
```

- **Show** is the scope picker. **Layout** switches between Flow and Sprint lanes. **Backlog**,
  **Every sprint** and **New sprint** belong to Sprint lanes and show only there (see "Layouts").
  **New links** is the type a drawn link gets. **Links** filters which link types are drawn.
- The strip under the toolbar sums up the scope. The longest chain is shown for a sprint scope: the
  most cards in one line of order links inside the sprint, counting open cards only.
- The side list and the problems panel collapse to a thin bar, to give the graph the width.
- `[map]` is a minimap, shown when the graph has more than 40 nodes.

### Picking a scope

```
Show: [ Sprint 15 - Checkout          v ]
      +---------------------------------------------+
      | [ Search sprints, containers and cards... ] |
      | EVERYTHING                                  |
      |     The backlog and every sprint that is    |
      |     not completed                           |
      | SPRINTS                                     |
      |   * Sprint 15 - Checkout        (active)    |
      |     Sprint 16 - Payments        (planned)   |
      |     Sprint 17                   (planned)   |
      |     Sprint 14 - Cart            (completed) |
      | EPICS                                       |
      |     CHK-2  Checkout                         |
      |     CHK-3  Payments                         |
      | FEATURES                                    |
      |     CHK-40 Tax rules                        |
      | BACKLOG                                     |
      |     Every open card in no sprint            |
      | A CARD                                      |
      |     Type to search for a story, task, ...   |
      +---------------------------------------------+
```

- Everything comes first, then the sprints: active, then planned, then the last three completed.
  Older ones appear when searched.
- Each container level the project uses gets its own group, under its level's name, highest level
  first. Picking a container opens its contents.
- "A card" searches every card in the project with the existing typeahead (`GET cards?search=`).
  Picking one opens its card scope, with a depth control (1, 2, 3) beside the picker.
- The sprints group is hidden when sprints are off, and the level groups when containers are off.

### Nodes

```
  in                                              out
   o +------------------------------------------+ o
     | [S] CHK-12  Story                    ! 1 |     type icon, ref, type, problem count
     | Cart totals use the new tax rules        |     title, two lines at most
     | Sprint 15     F: Tax rules     AB    5   |     sprint, parent, assignee, points
     +------------------------------------------+

     +- - - - - - - - - - - - - - - - - - - - - +
     : [T] PAY-4  Task           outside        :      outside: dashed edge, muted,
     : Fraud check service                      :      project key when not this project
     : Sprint 16 (PAY)                          :
     +- - - - - - - - - - - - - - - - - - - - - +
```

- **Done** cards get a check icon and the done pattern (`Accessibility.md`, D5), and fade.
- **Staged** cards, dropped from the side list and not linked yet, get a dashed accent edge and the
  hint "Drag from a dot to link".
- The dots (handles) are drawn only on cards the user can link from (see "Making a link").
- Clicking a node selects it. Double-click or Enter opens the card editor, in place, as on the
  board.

### Arrows

| Link | Drawn as | Second cue (not color alone) |
| --- | --- | --- |
| Sets an order, fine | Solid gray arrow | None needed |
| Sets an order, prerequisite done | Thin, faded arrow | Check icon at its middle |
| Sets an order, same sprint or overlapping | Amber arrow | "=" badge at its middle |
| Sets an order, out of order or not planned | Red, thicker arrow | "!" badge at its middle |
| Sets an order, part of a loop | Red, dashed arrow | Loop badge at its middle |
| No order, one direction | Thin neutral arrow | Its label on hover |
| No order, symmetric ("Relates to") | Dashed line, no head | Its label on hover |

Hovering, focusing or selecting an arrow shows its label ("CHK-9 blocks CHK-12") and, for a
problem, the reason. With `prefers-reduced-motion`, nothing animates.

### Layouts

**Flow** lays the graph out left to right in layers: a card is to the right of everything it waits
on. Links with no order are drawn but do not push cards apart. This is the default where the
project does not use sprints.

```mermaid
flowchart LR
    C9["CHK-9 Payment API<br/>Sprint 14, done"]
    C15["CHK-15 Tax rules<br/>Sprint 15"]
    C12["CHK-12 Cart totals<br/>Sprint 15"]
    C13["CHK-13 Checkout page<br/>Sprint 15"]
    P4["PAY-4 Fraud check<br/>Sprint 16 (PAY)"]
    C16["CHK-16 Order email<br/>Sprint 15"]
    C30["CHK-30 Mail templates<br/>Backlog"]
    C31["CHK-31 Help text<br/>Backlog"]
    C9 -->|blocks| C12
    C15 -->|blocks| C12
    C12 -->|blocks| C13
    P4 -->|"! planned later"| C13
    C30 -->|"! not planned"| C16
    C13 -. relates to .- C31
    linkStyle 0 stroke:#9e9e9e,stroke-width:1px
    linkStyle 1 stroke:#b26a00,stroke-width:2px
    linkStyle 2 stroke:#b26a00,stroke-width:2px
    linkStyle 3 stroke:#c62828,stroke-width:3px
    linkStyle 4 stroke:#c62828,stroke-width:3px
```

**Sprint lanes** fixes each card's column by when it is planned: completed sprints (one "Earlier"
lane), the active sprint, each planned sprint in order, and the backlog. A card from another
project, or one planned by its own dates, goes in the lane whose dates hold its start; one that
cannot be placed goes in a last lane, "Elsewhere". Inside a lane, cards run left to right by their
chains. An arrow that runs right to left between lanes is out of order or not planned, and one that
stays inside a lane is a same-sprint pair. This is the
default for every scope where the project uses sprints, containers and cards included, so a
planning problem can be fixed by dragging a card wherever it is found.

```
    Earlier               Sprint 15 (active)                 Sprint 16              Backlog
 +---------------+   +----------------------------------+   +----------------+   +----------------+
 |               |   |                                  |   |                |   |                |
 | CHK-9   done -+---+--> CHK-12 --=---> CHK-13 <-------+-!-+- PAY-4         |   |                |
 | Payment API   |   |      ^            Checkout page  |   |  Fraud check   |   |                |
 |               |   |      =                           |   |  (PAY)         |   |                |
 |               |   |    CHK-15                        |   |                |   |                |
 |               |   |    Tax rules                     |   |                |   |                |
 |               |   |                                  |   |                |   |                |
 |               |   |    CHK-16 <----------------------+---+----------------+-!-+- CHK-30        |
 |               |   |    Order email                   |   |                |   |  Mail templates|
 +---------------+   +----------------------------------+   +----------------+   +----------------+
     "!"  out of order or not planned: the arrow runs right to left
     "="  same sprint: inside Sprint 15, CHK-15 comes before CHK-12, and CHK-12 before CHK-13
```

**Backlog placement.** By default the backlog is the column after the sprints, as drawn above:
unplanned work comes after everything planned, so a card that waits on backlog work points right to
left, like any other card that waits on later work. A **Backlog** setting beside the layout picker,
shown only in Sprint lanes, can make it the first column instead, so every arrow out of it runs
left to right, or put it in a row below the sprint columns. In the row, each backlog card sits under
the cards it links to, so its arrows stay short. Arrows into the row run up and down; a not-planned
link is still marked by its color and "!" badge. A card dragged into the row is moved to the
backlog, as with a column.

**Every sprint.** A setting beside Backlog, on by default, gives each active and planned sprint of
the project a lane even when no card on the graph is in it, so a card can be dragged into any of
them. Off, a lane is drawn only for a sprint a card lands in, and for the scope's own sprint.

**New sprint.** A project admin (the only role the server lets make sprints) gets a New sprint
button beside the lane settings. It asks for a name, offering the newest sprint's name counted up
("Sprint 15" to "Sprint 16"), and makes the sprint as the planning page does: without dates, after
the other planned sprints. The graph zooms out to show the new lane, which stays while the page is
open even with Every sprint off, so a card can be dragged into it at once.

The layout picked is remembered per user and per scope kind, in `localStorage`, as a convenience.
The backlog placement and Every sprint are remembered per user the same way, once for every scope.
**Tidy** lays the graph out again, dropping any nodes the user has dragged.

### The side list

- Lists the cards in scope with no links: type icon, ref, title, and sprint for a container or
  backlog scope. Ordered as the planning page orders them.
- **Search** filters the list by ref or title as the user types.
- **Whole project** switches the search to every card in the project, through the existing
  typeahead. A card found this way that is outside the scope can be dragged in too; once linked, it
  is an outside card. A second box, "All projects", appears with it, with the card editor's rule
  for cross-project links.
- **Drag a row onto the canvas:** the card becomes a staged node where it was dropped.
- **Drag a row onto a node:** links them in one step. A small menu asks which way: "CHK-18 blocks
  CHK-12", "CHK-12 blocks CHK-18", and the other relations, as in the card editor.
- **Without dragging:** each row has "Add to graph" (placed in the next free spot) and "Link to..."
  (a picker of the cards on the graph, then the relation).
- A staged card goes back to the list when the page is loaded again, or with "Back to list" in its
  menu.

### Making a link

```
     +-----------------+                         +-----------------+
     | CHK-18          o - - - - - - - - - - - ->| CHK-12          |
     | Promo codes     |   drag from a dot ...   | Cart totals     |
     +-----------------+                         +-----------------+
                                                      ... drop on a card
     +-----------------+                         +-----------------+
     | CHK-18          o------------------------>| CHK-12          |
     | Promo codes     |     "CHK-18 blocks      | Cart totals     |
     +-----------------+      CHK-12"            +-----------------+
```

- Drag from either dot of a node and drop on another node. **The arrow points the way it was
  drawn:** the first card is the one that finishes first. The link gets the **New links** type,
  which defaults to Blocks and is remembered.
- With a symmetric type picked, direction does not matter.
- Two cards that are already linked, either way, are refused before anything is sent: "Already
  linked: CHK-12 blocks CHK-18."
- A link that would close a loop of order links asks first (decision G5):

  ```
  +--------------------------------------------------------------+
  | This makes a loop                                            |
  |                                                              |
  | CHK-15 -> CHK-12 -> CHK-13 -> CHK-15                         |
  | Cards in a loop wait on each other, so none of them can      |
  | start. It will show as a problem until one link is removed.  |
  |                                                              |
  |                               [ Cancel ]  [ Link anyway ]    |
  +--------------------------------------------------------------+
  ```

- **Who can link:** the server's rule today is that the user can edit the source card's project
  and see the target's. The page follows it: dots are drawn on cards whose project the user can
  edit, and any card on the graph can be dropped on. A read-only member sees the graph, the list
  and the problems, with no dots and no dragging.
- A refusal from the server (`cardLinks.cannotLink`) shows in a snackbar, and the drawn arrow is
  taken back.

### Changing and removing a link

Selecting an arrow, by click or by keyboard, opens a small bar at its middle:

```
                  +--------------------------------------------------------------------+
                  | CHK-9 blocks CHK-12    [ Blocks       v ]  [ Reverse ]  [ Remove ] |
                  +--------------------------------------------------------------------+
                                           ^
          CHK-9 ---------------------------+---------------------------> CHK-12
```

- **Type** and **Reverse** change the link in place, in one request (decision G8).
- **Remove**, or Delete on a selected arrow, removes it at once, as the card editor does, with
  "Link removed. Undo" in a snackbar. Undo makes the same link again.
- A card in scope that loses its last link stays on the graph as a staged card, so it can be linked
  again. It goes back to the list on the next load.
- A link the user cannot change (a read-only member, or a cross-project link where the user can
  edit neither side) shows the bar with its label only.

### Problems

**When a card is planned.** Each card has a slot: its sprint if it is in one; otherwise its own
start and due dates if it has them; otherwise it is not planned. A done card needs no slot: a link
to or from a done card is always fine.

**Which slot is later.** Two sprints of the same project are compared by sprint order: completed,
then active, then planned, each by start date (undated last), then by creation. Anything else (two
projects' sprints, a sprint and a card's dates, two cards' dates) is compared by dates. A pair
without dates on one side cannot be compared. It is not a problem, and its arrow's tooltip says
why ("Sprint 3 in OPS has no dates").

For each link that sets an order, from a prerequisite P to the card D that waits on it:

```mermaid
flowchart TD
    A{"Is P or D done?"} -->|yes| OK1["Fine"]
    A -->|no| B{"Is D planned?"}
    B -->|no| OK2["Fine: nothing is planned yet"]
    B -->|yes| C{"Is P planned?"}
    C -->|no| E1["Error: not planned"]
    C -->|yes| D1{"Same sprint?"}
    D1 -->|yes| W1["Warning: same sprint"]
    D1 -->|no| F{"Can the slots be compared?"}
    F -->|no| OK3["Fine, with a note"]
    F -->|yes| G{"Does P end after D starts?"}
    G -->|no| OK4["Fine"]
    G -->|"yes, and P starts after D ends"| E2["Error: out of order"]
    G -->|"yes, they overlap"| W2["Warning: overlaps"]
```

Two sprints of one project never overlap in this sense: a later sprint is out of order, the same
sprint is "same sprint". Loops are found separately, among open cards and order links.

| Code | Severity | Shown as |
| --- | --- | --- |
| `outOfOrder` | Error | "CHK-13 waits on PAY-4, which is planned later (Sprint 16 in PAY)." |
| `notPlanned` | Error | "CHK-16 is in Sprint 15, but CHK-30, which it waits on, is not planned." |
| `loop` | Error | "These cards wait on each other: CHK-15, CHK-12, CHK-13. None of them can start." |
| `sameSprint` | Warning | "CHK-15 and CHK-12 are both in Sprint 15. Do CHK-15 first." |
| `overlaps` | Warning | "PAY-7 (Sprint 9 in PAY) runs at the same time as CHK-14 (Sprint 15)." |

The server returns codes and the cards and links each problem is about. The page writes the
sentences from its catalog.

**Where problems show:**

- on the arrow and the nodes, as in "Arrows" and "Nodes";
- in the problems panel, errors first. Each row has **Show**, which selects the arrow and pans to
  it, and opens the card on Enter;
- in the strip under the toolbar, as counts;
- on the planning page, as a badge on each sprint's header: "! 2" for errors, "= 1" for warnings.
  The badge opens the sprint's scope with **Only problems** on. A problem counts on every sprint it
  touches, since moving either card can fix it.

### Keeping it readable

- **Hide done** drops done cards and the links from them.
- **Only problems** dims every node and arrow that is not part of a problem.
- **Links** picks which link types are drawn. All by default.
- **Focus** (a node's menu, or F) shows only that card's chain, everything it waits on and
  everything that waits on it, at any distance. Escape goes back.
- **Fit** zooms to the whole graph; the mouse wheel zooms and dragging the background pans.

### Table view

**Graph | Table** switches the canvas for a table of the same links. It is the keyboard and screen
reader path to everything the graph does.

```
+----------------------------------------------------------------------------------------------------+
| Check           From                   Relation       To                     From     To           |
|----------------------------------------------------------------------------------------------------|
| ! Out of order  PAY-4  Fraud check     [ blocks  v ]  CHK-13 Checkout page   S16 PAY  S15      [x] |
| ! Not planned   CHK-30 Mail templates  [ blocks  v ]  CHK-16 Order email     Backlog  S15      [x] |
| = Same sprint   CHK-15 Tax rules       [ blocks  v ]  CHK-12 Cart totals     S15      S15      [x] |
| = Same sprint   CHK-12 Cart totals     [ blocks  v ]  CHK-13 Checkout page   S15      S15      [x] |
|   Done          CHK-9  Payment API     [ blocks  v ]  CHK-12 Cart totals     S14      S15      [x] |
|   -             CHK-13 Checkout page   [ relates v ]  CHK-31 Help text       S15      Backlog  [x] |
|----------------------------------------------------------------------------------------------------|
| Add:  [ From: card...         ]  [ blocks      v ]  [ To: card...           ]          [ Add ]     |
+----------------------------------------------------------------------------------------------------+
```

- Problems first, then by the "To" card. Every column sorts.
- `[x]` removes a link, with the same Undo. The relation cell is a select, for changing the type or
  direction.
- The add row uses the card editor's typeahead and relation list.

### Keyboard

- Tab moves through the toolbar, the side list, the nodes (in layout order, left to right then top
  to bottom), the arrows, and the problems panel.
- On a node: Enter opens the card; the menu key or Shift+F10 opens its menu (Open, Link to...,
  Focus, Back to list); F focuses its chain.
- **Link to...** is the keyboard way to link: a picker of every card on the graph and in the list,
  then the relation.
- On an arrow: Enter opens its bar; Delete removes it.
- Every change is announced in the page's live region (`Accessibility.md`, D9).

### Phones

Phones do not get this page ([MobileLayout.md](MobileLayout.md) D12, 2026-12-06). It leaves the
menu on a phone either way up, and its address shows a note that it needs a bigger screen. Every
shortcut in goes as well (`DependencyGraphGate`), the planning page's problem counts with them. A
card's own links are on its page. One switch, `DEPENDENCY_GRAPH_ON_PHONES` in `phonePages.ts`,
brings the page and every way into it back to phones at once. The phone layout this section first described (Table view by default, a
read-only graph, a bottom sheet for the unlinked list) was built and then removed with D12.

## 3. A card in the editor

```mermaid
stateDiagram-v2
    [*] --> Listed: in scope, no links
    [*] --> Linked: in scope, has links
    Listed --> Staged: dragged onto the canvas, or Add to graph
    Listed --> Linked: dropped on a node, or Link to...
    Staged --> Linked: a link is drawn
    Staged --> Listed: Back to list, or the page loads again
    Linked --> Staged: its last link is removed
```

```mermaid
sequenceDiagram
    participant U as User
    participant P as Dependencies page
    participant A as API
    U->>P: Show Sprint 15
    P->>A: GET projects/7/dependencies?scope=sprint&id=15
    A-->>P: cards, links, sprints, problems
    P->>P: lay out, draw graph and side list
    U->>P: drag CHK-18 from the list onto CHK-12
    P->>U: menu: which way?
    U->>P: CHK-18 blocks CHK-12
    P->>A: POST cardlinks
    A-->>P: the new link
    P->>A: refetch the graph (Links tag)
    A-->>P: new problems
    P->>U: arrow drawn, problems and strip updated
```

The page keeps the positions it has and lays out only the cards that are new, so an edit does not
reshuffle the graph.

## 4. API and data

### The graph

`GET api/v1/projects/{projectId}/dependencies?scope={card|sprint|container|backlog|all}&id={id}&depth={1-3}`

- The caller must be able to see the project. The sprint, container or card must belong to it;
  otherwise `dependencies.scopeNotFound` (404). A missing or unknown scope is
  `dependencies.badScope` (400).
- `depth` is for the card scope only: 1 to 3, default 2.
- Cards in projects the caller cannot see are left out with their links, as `GET cardlinks` does.
  Archived cards are left out.
- **Limits:** up to 400 cards on the graph and up to 500 in the list. Past a limit the response
  says `Truncated`, the totals give the real counts, and the graph keeps the cards with the most
  links. The page then says "Showing 400 of 1,240 linked cards. Pick a sprint or a container to see
  all of them."

```
DependencyGraphDto
  Scope          DependencyScopeDto       { Kind, Id, Title }
  Cards          DependencyCardDto[]      the graph's cards and the list's cards
  Links          CardLinkDto[]            every visible link touching a card in scope (existing DTO)
  Sprints        DependencySprintDto[]    every sprint a returned card is planned in, and every
                                          active or planned sprint of the project, even an empty one
  Problems       DependencyProblemDto[]
  LinkedTotal    int                      cards that belong on the graph, before the limit
  ListedTotal    int                      cards that belong in the list, before the limit
  Truncated      bool
  LongestChain   int?                     sprint scope only

DependencyCardDto
  Id, ProjectId, Ref, Title, CardTypeId, IsDone,
  SprintId?, StartDate?, DueDate?, ParentId?, AssignedUserId?, StoryPoints?,
  InScope        false for an outside card
  Listed         true for a card in scope with no visible links

DependencySprintDto
  Id, ProjectId, ProjectKey, Name, StartDate?, EndDate?, Status,
  Ordinal        its place in its project's sprint order

DependencyProblemDto
  Kind           "outOfOrder" | "notPlanned" | "loop" | "sameSprint" | "overlaps"
  Severity       "error" | "warning"
  LinkIds        long[]    the link, or every link of a loop
  CardIds        long[]    prerequisite first, then the card that waits; a loop's cards in order
```

### Problem counts for the planning page

`GET api/v1/projects/{projectId}/dependencies/problems` returns, for each active and planned sprint
of the project that has problems, `{ SprintId, Errors, Warnings }`. It runs the same checks over each sprint's links
in one pass, so the planning page makes one call, not one per sprint. The page refetches it when
links, cards or sprints change (the existing `Links`, `Cards` and `Sprints` tags).

### Links

- **New:** `PUT api/v1/cardlinks/{id}` with `UpdateCardLinkDto { LinkTypeId, Reverse }`. It changes
  the type, swaps the two ends when `Reverse` is true, or both. The result has to pass the same
  rules as a new link, including who may make it, and the same error, `cardLinks.cannotLink`.
- `POST cardlinks` and `DELETE cardlinks/{id}` do not change. The server does not refuse loops
  (decision G5).

### Link types

- `LinkType.SetsOrder`: a new boolean column, false by default. The migration sets it for the
  built-ins Blocks (1), Enables (2) and Must be done before (4).
- `LinkTypeDto.SetsOrder` and `CreateLinkTypeDto.SetsOrder` (optional, false).
- **New:** `PUT api/v1/linktypes/{id}` with `UpdateLinkTypeDto { SetsOrder }`, for system admins,
  like create and delete. A symmetric type is refused with `linkTypes.symmetricCannotOrder`. Labels
  are not editable here; that stays as it is.

### Projects

- `Project.EnableDependencies`: a new boolean column. The migration `ProjectEnableDependencies`
  adds it true, then sets it false for programs (`Type` 5); a new program starts with it off.
- `ProjectDto.EnableDependencies` and `UpdateProjectDto.EnableDependencies` (optional; null leaves
  it as it is), set through the existing `PUT api/v1/projects/{id}`.

No other table changes. Positions are not stored (decision G4). `CardLinks` is already indexed on
both ends.

### Plugin contract

Every DTO change is an addition: new DTOs, two new members on the link type DTOs, and one each on
`ProjectDto` and `UpdateProjectDto`. No member
changes type. The additions bump the contract minor in both version files, or join a minor that is
still unpublished when this is built (3.7.0 is unpublished today).

### Server structure

- `DependenciesController`: the two GET routes.
- `DependencyGraphService`: turns a scope into card ids, reads their links with
  `CardLinkRepository.GetForCardsAsync`, adds the outside ends, applies visibility and the limits.
- `DependencyChecks`: pure, with no database. Given cards, links, sprints and the ids of order
  types, it returns problems and the longest chain. Unit tested rule by rule, one test per row of
  the table in "Problems", plus loops and cross-project dates.
- `DependencyGraphProfile`: AutoMapper maps for the new DTOs (`CodeStandards.md`). `Ref` is
  assembled as `CardLinkDto.SourceRef` is, and listed in `HandWrittenConversionTests`.
- Error codes and their English text in `errors.json`.

### Web structure

- `pages/DependenciesPage.tsx`, a lazy route like the other pages.
- `components/dependencies/`: the graph, the card node, the link arrow and its bar, the side list,
  the problems panel, the table, the scope picker.
- `dependencies/layout.ts` (Flow and Sprint lanes) and `dependencies/problems.ts` (sentences from
  codes): pure, with tests.
- `store/endpoints/dependencies.ts`, providing the `Links`, `Cards`, `Sprints` and `LinkTypes`
  tags, so a link made in the card editor shows on the graph and the other way round.
- A new string catalog, `dependencies.json`.
- The graph library (decision G2) is imported only by the lazy page, so it is not in the bundle
  every other page loads.

## 5. Size and the backlog scope

The backlog scope is allowed from the start, as asked. It is the one most likely to be slow or
cluttered, so it is built to be measured and easy to turn off:

- **Measured in phase 3** against a seeded project with 1,000 open backlog cards and 400 links.
  Targets: the API answers in under 500 ms, and the graph is laid out and drawn in under one
  second on a laptop.
- **Everything** is the backlog and the open sprints together, so it has the same limits, and the
  same switch turns it off.
- **If it misses,** the limits come down first. If that is not enough, the Backlog group leaves the
  scope picker and the server refuses `scope=backlog`: one switch on each side.
- **If it is cluttered,** the tools are already there: Only problems, Hide done, the link type
  filter, and Focus.

## Phases

All phases go into one PR, one or more commits per phase. Each phase leaves the product working.

| # | Phase | Ships | Done when |
| --- | --- | --- | --- |
| 1 | Order-setting link types | `SetsOrder` (migration, DTOs, `PUT linktypes/{id}`), the Settings column | "Blocks" shows as setting an order, and "Relates to" cannot be switched on |
| 2 | Graph API and checks | `GET .../dependencies`, the new DTOs, `DependencyChecks` with its tests, the problem counts endpoint | Tests cover every scope, every problem kind, the limits, and a cross-project link the caller cannot see |
| 3 | A read-only page | Route, navigation, scope picker, Flow and Sprint lanes, nodes, arrows, problems panel, filters, Focus, table view, the size measurement | A sprint with a prerequisite in the next sprint shows a red arrow and a problem row |
| 4 | Editing | Side list with search and drag, staged cards, drawing links, the arrow bar, `PUT cardlinks/{id}`, Undo, the loop warning, Link to..., the table's add row | A card is dragged from the list, linked, reversed, retyped and unlinked without leaving the page |
| 5 | Into planning | "Show dependencies" in sprint and container menus, "Show in graph" in the card editor, problem badges on sprint headers | The planning page shows "! 1" on a sprint, and one click opens the problem |
| 6 | Moving cards between lanes (optional, decision G9) | In Sprint lanes, dragging a node to another lane plans it in that sprint or the backlog | Dragging PAY-4 into Sprint 15's lane turns its red arrow amber |

Phases 3 to 5 each add browser tests to `AgilePlanner.IntegrationTests` (a `DependencyTests` class)
for the flow they ship.

**Adding the graph library needs a working `npm install`.** npm 10.9.0 currently fails when it has
to resolve the workspace, so phase 3 needs either a newer npm or decision G2's option (b).

## Decisions

All nine were confirmed as recommended, on 2026-11-29. G7 was revisited on 2026-12-01.

| # | Decision | Options | Confirmed |
| --- | --- | --- | --- |
| G1 | Which links are checked? | (a) A "Sets an order" setting per link type, on for Blocks, Enables and Must be done before. (b) Only the built-in Blocks. (c) Every type with two different labels. (d) A three-way setting per type: no order, source first, target first | **(a)**. Teams name their own relations; which ones mean order is theirs to say, and the three built-ins that read as order are on from the start. (d) also handles a type like "Depends on", but a type that reads the other way can be added with its labels swapped, and one switch is easier to explain |
| G2 | How is the graph drawn? | (a) React Flow (`@xyflow/react`, MIT) for the canvas, with `@dagrejs/dagre` (MIT) for Flow layout, loaded only on this page. (b) Hand-built SVG, as the timeline is. (c) Cytoscape.js | **(a)**. Pan, zoom, drag, connecting handles, selection, a minimap and keyboard focus are built and maintained. (b) means writing all of that. (c) draws to a canvas, which is harder to make accessible and to style with the app's theme |
| G3 | Where are problems worked out? | (a) On the server, returned with the graph, and as counts for the planning page. (b) In the browser only | **(a)**. The planning page needs counts for every sprint without loading every graph, and one implementation serves both. The page refetches after each edit, which is one small request |
| G4 | Node positions | (a) Laid out on each load; a drag lasts until the page is left. (b) Saved per user and scope. (c) Saved per scope for the whole team | **(a)** for now. Positions go stale as soon as work moves between sprints, and Tidy is always one click. Saving can be added later without changing the graph API |
| G5 | Loops | (a) Warn before making one, list existing ones as problems; the server stays as it is. (b) The server refuses a link that closes a loop of order links | **(a)**. A loop can run through a project the user cannot see, and a refusal would hint at it. Imported links can bring loops in anyway, so the graph has to show them whatever the server does |
| G6 | How far does a card scope reach? | (a) 1 to 3 links, default 2. (b) Direct links only | **(a)**. One step shows what a card waits on, but not what those wait on, which is the part that surprises teams |
| G7 | Navigation | (a) A "Dependencies" entry in every project. (b) An entry behind a new project feature switch. (c) No entry; reached from sprint, container and card menus | **(a)** at first: links exist in every project, and the page explains itself when there are none. **Revisited on 2026-12-01: (b)**, asked for once the page was in use. The switch is on by default, so every regular project keeps the page |
| G8 | Changing a link's type or direction | (a) A new `PUT cardlinks/{id}`. (b) The page removes and remakes the link | **(a)**. One request that either happens or does not; with (b), a failure halfway loses the link |
| G9 | Moving cards from the graph | (a) In Sprint lanes, dragging a node to another lane plans it there, as phase 6. (b) The graph only edits links | **(a)**, in its own last phase so it can be dropped. Fixing a red arrow is usually moving one card, and the lane it belongs in is right there |

## Considered and rejected

- **Rendering with Mermaid**, which the app already loads. It draws a picture and cannot edit,
  drag or select, and it lays the whole graph out again on every change.
- **A matrix of cards against cards** as the main view. It is compact, but few teams read one
  easily. The table view covers what a matrix would give a keyboard or screen reader user.
- **A dependencies column in planning layouts.** A graph needs the width of the page. The sprint
  header badge and "Show dependencies" bring planning to the graph instead.
- **Storing an order inside a sprint.** The backlog rank already orders work in a sprint. The
  same-sprint warning says which card should come first; reordering stays on the planning page.
- **Turning the "Blocked" marker on from links.** The marker is a person's call ("blocked waiting
  on the vendor"). A card waiting on an open prerequisite is shown on the graph and in the problems
  instead, and the marker keeps its meaning.

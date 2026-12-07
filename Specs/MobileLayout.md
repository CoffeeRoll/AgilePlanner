# Mobile layouts

> **Status:** Implemented - All seven phases, and the SDK exports that let plugin pages follow the same rules (open question 6). On 2026-12-06, after use on a phone, D12 took the desk pages off phones, the board gained column tabs (D2), and a phone on its side became a phone too (D1). What emulated touch cannot prove is still to be checked on real phones.

What it takes for the installed PWA to be worth using on a phone.

Written on 2026-09-20 and measured again against `dev` at `da693c1` (2026-12-05). The second pass
is summarized in [Since the first draft](#since-the-first-draft); the rest of the document
describes the tree as it is now.

## The problem

The app installs as a PWA, so phones and tablets already get it on the home screen in a
standalone window. What they get inside that window is mostly the desktop layout. On a tablet that
is mostly fine. On a phone it is not, and the reasons are two very different kinds of failure:

1. **Things that do not fit.** Fixed-width tables, a board built from 280px columns, a
   1357-line editor in a modal sized for a laptop, and a top bar wider than the screen. Annoying,
   scrollable, survivable.
2. **Things that do not work at all.** The board and the planning page move work by HTML5 drag
   and drop, which touch input does not drive, and the card menu opens only on right-click.

The second used to mean the two main screens were read-only on a phone. That is no longer quite
true: the card editor now has State, Sprint and Parent fields, so a card can be moved by opening
it, changing a field and saving. The planning page already relies on that on narrow screens. But
that path runs through the worst-fitting dialog in the app, so the editor's layout now matters
as much as the missing gestures. Any plan that starts with breakpoints alone is still doing the
easy half first.

There is also a third thing, which is not a defect at all: **the most valuable phone feature is
one the desktop app does not have either.** Getting an idea into the backlog before it is lost
is the thing a phone is genuinely better at than a laptop. Quick add ([QuickAdd](QuickAdd.md))
now gives every bucket a short create form, but it is only reachable from inside the planning
page or a board cell, and it does not mark what still needs sorting. That is D9 and D10 below,
and it is first in the sequencing because it is additive: it fixes nothing and breaks nothing, it
just makes the phone worth having.

## Since the first draft

What the features shipped between 2026-09-20 and 2026-12-05 changed here:

| Feature | Effect on this spec |
| --- | --- |
| [QuickAdd](QuickAdd.md) | `QuickAddDialog` exists. The capture screen (D9) becomes a mode of it, not a new component, as QuickAdd D7 already decided. The per-project default type is retired, so the type comes from the last-used memory instead. Open question 3 is answered. |
| [CardHierarchy](CardHierarchy.md) | Container levels replace the Epics page with one browse page per level (`LevelPage`), checklists replace subtasks, and the editor gained a Parent picker. The nav is longer (D5), and checklists add a drag surface (D6). |
| [PlanningLayouts](PlanningLayouts.md) | The planning page shows **one column at a time** below `md`, picked from tabs, with no dragging. That part of D9 is done. Columns of containers add another drag surface. |
| [DependencyGraph](DependencyGraph.md) | A new page with its own phone layout, already built: Table view by default, a pan-and-zoom graph, "Link to..." in place of dragging, and a bottom sheet for unlinked work. Removed on 2026-12-06, when phones stopped getting the page (D12). |
| [AdvancedSearch](AdvancedSearch.md) | `tag:needs-triage` is now a query, and `/search?query=...` opens it, so the triage queue (D10) is a link. The results table sizes itself from the chosen columns (D3). |
| Banners, partner apps | The top bar gained a partner-apps menu, an advanced-search button and a banner strip. The overflow in D5 is worse. Both admin lists are ordered by drag (D6). |
| [Internationalization](Internationalization.md) | Every new string goes into the catalogs, through `t()`. |
| Browser tests | `AgilePlanner.IntegrationTests` drives every signed-in page in Playwright at 1600x1000. A phone-sized run is now a small addition (Testing). |
| Triage plugin | Uses the word "triage" for bug fields of its own (open question 4). |

The sequencing changed as a result: the shell and the card page move ahead of "Move to...",
because the editor is now the phone's way of moving work.

## What is actually wrong

Measured against the current tree rather than estimated: 233 source files in
`AgilePlanner.WebReact/src`, not counting tests.

### Drag and drop is desktop-only

Twelve files implement dragging, all of them with the HTML5 drag API (`draggable`,
`onDragStart`, `onDragOver`, `onDrop`):

| File | What it drags |
| --- | --- |
| [`components/planning/BucketShell.tsx`](../AgilePlanner.WebReact/src/components/planning/BucketShell.tsx) | The shared bucket: reorder within, drop between |
| [`components/planning/LevelColumn.tsx`](../AgilePlanner.WebReact/src/components/planning/LevelColumn.tsx) | Containers in a planning column, onto a new parent |
| [`components/planning/EpicBucket.tsx`](../AgilePlanner.WebReact/src/components/planning/EpicBucket.tsx) | Drop target for work moving into a container |
| [`components/planning/BacklogBucket.tsx`](../AgilePlanner.WebReact/src/components/planning/BacklogBucket.tsx) | Backlog drop target |
| [`pages/ProjectDetailPage.tsx`](../AgilePlanner.WebReact/src/pages/ProjectDetailPage.tsx) | Cards between planning columns |
| [`pages/BoardPage.tsx`](../AgilePlanner.WebReact/src/pages/BoardPage.tsx) | Cards between board columns and lanes |
| [`components/DropSlot.tsx`](../AgilePlanner.WebReact/src/components/DropSlot.tsx) | The insertion gap between rows |
| [`components/CardChecklist.tsx`](../AgilePlanner.WebReact/src/components/CardChecklist.tsx) | Checklist items, reordered (arrow keys also work) |
| [`pages/DependenciesPage.tsx`](../AgilePlanner.WebReact/src/pages/DependenciesPage.tsx), [`components/dependencies/UnlinkedList.tsx`](../AgilePlanner.WebReact/src/components/dependencies/UnlinkedList.tsx) | Unlinked work from the side list onto the graph |
| [`components/BannerSettings.tsx`](../AgilePlanner.WebReact/src/components/BannerSettings.tsx), [`components/PartnerAppsSettings.tsx`](../AgilePlanner.WebReact/src/components/PartnerAppsSettings.tsx) | Admin lists, reordered |

The unparent strip the first draft listed (`RemoveFromEpicStrip.tsx`) is gone.

A grep for `onTouchStart`, `onPointerDown`, `touch-action` or `pointermove` still returns
**exactly one file**:
[`components/timeline/TimelineChart.tsx`](../AgilePlanner.WebReact/src/components/timeline/TimelineChart.tsx),
which drives its bar drag and its two resize handles from `onPointerDown` plus window-level
`pointermove`. The dependency graph is the other surface that works under a finger, but not
through code in this repository: it is drawn with React Flow (`@xyflow/react`), which handles
touch panning and pinch zoom itself. On a phone the page turns off node dragging and connecting
on purpose, so the graph is read and tapped, not edited by gesture.

So the timeline is still the one hand-rolled draggable surface that works under a finger, and
the pattern to migrate the others toward is already in the repository.

> **Confirm this on the device before building on it.** The claim that HTML5 drag never starts
> from touch is a platform behaviour that could not be exercised from a desktop. With the
> Meshnet dev cluster it is a ten-second check on the installed PWA: open a board and try to
> move a card. If a card does move, phase 4 below changes and phase 7 may not be needed.

### The card menu opens only on right-click

The flag and block menu ([`useCardFlagMenu.tsx`](../AgilePlanner.WebReact/src/components/useCardFlagMenu.tsx))
is attached to `onContextMenu` on board cards, planning rows and work item rows. Chrome on
Android fires `contextmenu` on a long press; Safari on iOS does not. So on an iPhone the card menu
cannot be opened at all, and on Android it is reachable only by a gesture nobody is told about.
This is the same gap [Accessibility](Accessibility.md) D8 names for keyboards, and it matters
here because "Move to..." (D6) is planned as an item in that menu.

### Layout adaptation barely exists

**17 of 233** source files reference a breakpoint or a media query at all, and several of those
are only a dialog `maxWidth`. The concrete consequences on a 375px viewport:

| Symptom | Where | Detail |
| --- | --- | --- |
| Board shows 1.3 columns | `BoardPage.tsx` | `COL_WIDTH = 280` fixed, plus 16px gaps |
| Seven tables force horizontal scroll | Requirements, TestPlans, TestRun, TestPlanRuns, StepsGrid, StepSetsLibrary, TestPlanEditor | `minWidth` of 620 to 760px, set explicitly |
| Search results scroll sideways | `SearchResults.tsx` | `tableLayout: "fixed"` with a width summed from the chosen columns |
| The dependency table squeezes seven columns into the screen | `LinkTable.tsx` | Check, From, Relation (a select), To, both sprints, remove. It is the phone default on that page. |
| The top bar asks for more than the screen | `AppLayout.tsx`, `QuickSearch.tsx`, `PartnerAppsMenu.tsx` | Menu, partner apps, logo, a 180px search field, advanced search, system settings and the avatar, plus gaps and gutters: about 400px for a member and 500px for an administrator with partner apps configured, in a 375px bar. The search field is the only part that shrinks, so it is squeezed to a few characters, and the bar overflows once it cannot shrink further. |
| Banners stack under the bar | `BannerStrip.tsx` | Inside the fixed AppBar, so every published banner takes height from a short screen until it is dismissed |
| Every dialog is a windowed modal | 30 files render `<Dialog>` | `fullScreen` appears **zero** times in the codebase |
| The card editor is the worst of those | `CardEditorDialog.tsx`, 1357 lines | `maxWidth="md"` with tabs, plugin fields, a checklist, references and comments inside. It is now also how a phone moves work. |
| Page padding eats 13% of the width | `AppLayout.tsx` | `<Box component="main" sx={{ p: 3 }}>` is 24px each side, unconditionally |

### What already works, and should be built on rather than replaced

Worth stating because it changes the size of the job:

- **The shell is already responsive.** `AppLayout` swaps a permanent drawer for a temporary one
  below `md`, has the hamburger, and hides the brand wordmark below `sm`. Navigation on a phone
  is largely done.
- **Four kinds of browse page already have a card view.** Sprints, Containers (which replaced
  the Epics page, and later the page per level), Requirements and Test plans. They share
  `useListView`, which owns the mode and its persistence, so the phone rule in D3 has one home.
  The shared component is designed in [DataView](DataView.md).
- **The planning page already has a phone layout.** Below `md` it shows one column of the
  current layout at a time, picked from tabs, hides "Add column", and does not drag between
  columns; the card editor's Parent and Sprint pickers do that job
  ([PlanningLayouts](PlanningLayouts.md), "Phones").
- **The dependency page already has a phone layout.** Below `sm` it opens in Table view, the
  graph pans and pinch-zooms, a tapped node shows Open, Link to... and Focus, and the unlinked
  list is a bottom sheet ([DependencyGraph](DependencyGraph.md), "Phones").
- **Quick add exists.** `QuickAddDialog` has type chips, title, destination, a collapsed
  description, "Create and open" and "Create another", and its rules are pure functions in
  `quickAdd.ts`. Capture (D9) is a mode of it.
- **A card can be moved without dragging.** The editor's State, Sprint and Parent fields change
  where a card sits, on any device. Slow, but present.
- **Cards have a stable page.** `/cards/:cardRef` renders the editor embedded (`CardDetailPage`),
  so D4's routing change has somewhere to go.
- **Preferences are centralized** in [`prefs.ts`](../AgilePlanner.WebReact/src/prefs.ts), so a
  per-device layout preference has an obvious home.
- **The theme is centralized** in [`theme.ts`](../AgilePlanner.WebReact/src/theme.ts) with a
  `components` block (today only `MuiCssBaseline`), so touch target sizing is one edit rather
  than a hundred.
- **The PWA manifest is sound**: `display: standalone`, correct icons including maskable, and a
  prompt-based update flow. The only mobile-specific gap is `orientation: "any"` combined with
  a board that has no portrait layout, which is a design decision below rather than a bug.

## Decisions

The parts that are judgement rather than mechanics. Each has a recommendation, because a spec
that lists options without choosing is a meeting, not a plan.

### D1. What "phone" means

MUI's defaults are `xs: 0, sm: 600, md: 900, lg: 1200`. The shell switches its drawer at `md`,
which puts a portrait iPad (768px) on the hamburger and a landscape iPad (1024px) on the
permanent rail.

**Recommendation: keep the drawer switch at `md`, and treat `< sm` (600px) as "phone".** Two
breakpoints doing two different jobs is correct here, not sloppy: the drawer question is "is
there room for a 240px rail beside the content", and the phone question is "does this layout
need to be a different layout". Tablets were reported as usable, so they stay on the desktop
layout with the drawer collapsed and get no further work.

Two pages already ask with inline `useMediaQuery` calls, and they ask different questions:

| Page | Asks | Why |
| --- | --- | --- |
| `DependenciesPage` | `down("sm")` | A phone question: table instead of graph. Moves to `useIsPhone`. |
| `ProjectDetailPage` | `down("md")` | A room question, like the drawer: is there width for several planning columns? Stays as it is. |

Expose the phone question once as a hook rather than as more inline calls:

```ts
/** True on phone-width viewports, where layouts switch rather than merely reflow. */
export const useIsPhone = () => useMediaQuery((t: Theme) => t.breakpoints.down("sm"));
```

**Revised on 2026-12-06: a phone either way up.** Held sideways a phone is wider than `sm` (an
iPhone is 667 to 932px wide that way), so it got the desktop: the timelines, the dependency graph,
the board's editing and the desktop board, on a screen under 430px tall. A phone is now either:

- a viewport below `sm`, whatever the pointer, as before; or
- a touch screen (`pointer: coarse`) under 500px tall and under 960px wide.

The second leaves out a desktop window made short, whose pointer is a mouse; a tablet on its
side, which is taller than 500px; and a phone showing the desktop site, whose page is 980px wide,
so the browser's "desktop site" still brings everything back (D12). The query is `PHONE_QUERY` in
`useIsPhone.ts`. Everything that switches for a phone reads `useIsPhone()`, or the query itself
where it cannot (the theme's 44px icon buttons, D7), rather than an `xs`/`sm` style, so the two
never disagree on a phone on its side. Styles that only reflow, such as a dialog's fields going
from a row to a column, still follow the width.

On its side a phone has width and no height, so three things size themselves to that: the top
bar is 48px rather than 56px (MUI's own height for a phone on its side), the board's columns stop
at 360px so two show with a third peeking in (D2), and the sign-in page puts the name beside a
compact form (D12).

### D2. The board on a phone

Three candidates:

| Option | How it reads | Cost |
| --- | --- | --- |
| Horizontal scroll-snap, one column per screen | Column fills the viewport, swipe left/right between columns, header sticky with a position indicator | Low: `scroll-snap-type` plus a width change |
| Column picker, one column at a time | A select at the top chooses the visible column | Medium, and loses the sense of a board |
| Accordion of columns stacked vertically | Every column is a collapsible section | Medium, and scrolling through "Done" to reach "In Progress" is bad |

**Recommendation: scroll-snap.** It keeps the board a board, it is the cheapest, and swiping
between columns is the gesture people already expect. Set `COL_WIDTH` to `100vw` minus padding
below `sm`, add `scroll-snap-type: x mandatory` to the existing scroll container (at
`BoardPage.tsx` line 597) and `scroll-snap-align: start` to each column. Add a small "3 of 5"
indicator beside the column name so the position is legible.

**Revised on 2026-12-06, after use on a phone.** One column per screen with "3 of 5" said where
the reader was, but not what else there was or how much of it. The board now has a row of
**tabs** above the columns, one per column with its card count, so the whole flow is in view and
any column is one tap away, and each column is **85% of the screen** wide, so the next one peeks
in at the edge. A tap on a tab scrolls the board to its column; swiping the board moves the
marked tab (`columnAtScroll` in `boards.ts`). The tabs and the column headers stick to the top of
the board's box. Held sideways a phone is a phone still (D1), and there a column stops at 360px,
so two show side by side with a third peeking in. Two other ideas were weighed and not taken: one list with a collapsible
section per column (scrolling through Done to reach In Progress, as above), and two narrow
columns with title-only cards (too little of each card to act on).

This is deliberately not what the planning page does. Planning columns are different kinds of
list (backlog, sprints, a level), so picking one is natural; board columns are steps of one
flow, and swiping along a flow keeps it readable as a flow.

Lane grouping (the assignee or configured swimlane split) stays, stacked vertically as it already
is. A cell's `+` already opens `QuickAddDialog` with the column, lane and sprint filled in.

### D3. Tables

**Recommendation: below `sm`, force the existing card view and hide the toggle.** Not "default
to it" - force it. A table with a 720px `minWidth` on a 375px screen is never the right answer,
and leaving the toggle available invites someone to pick it once and then be stuck in a
sideways-scrolling table forever, because the preference persists.

The rule belongs in `useListView`: on a phone it returns `"cards"` whatever is stored, and does
not write. The four kinds of browse page get it at once, before [DataView](DataView.md) exists.

The tables with **no** card view:

- `SearchResults` (the search page, basic and advanced)
- `TestRunPage` and `TestPlanRunsPage` (run steps and run history)
- `LinkTable` (the dependency page's phone default)
- `StepsGrid`, `StepSetsLibrary`, `TestPlanEditor` (step editing)
- `ProgramReportsPage`, `ReportsPage`, `ProjectSettingsPage`, `SystemSettingsPage`

Not all of those deserve one - see D8. `SearchResults`, `TestRunPage` and `LinkTable` do: search
is how a phone finds a card, running a test is the strongest phone task in the product, and the
link table is what a phone gets instead of the graph.

### D4. Dialogs

**Recommendation: a shared `ResponsiveDialog` that sets `fullScreen` below `sm`,** and replace
the 30 files' `<Dialog>`s with it. MUI supports this directly; the work is mechanical.

`CardEditorDialog` is the exception worth thinking about rather than converting. It already has
a page form (`CardDetailPage` renders it with `variant="full"`). On a phone, **navigate to the
card page instead of opening the dialog** - the URL is already stable and linkable, back already
works, and it avoids a 1357-line component trying to be a bottom sheet. That is a routing change
at the call sites, not a layout change inside the editor. It matters more than it did: the
editor's State, Sprint and Parent fields are how a phone moves work until D6 lands, and the
planning page already relies on them there.

`QuickAddDialog` goes full screen below `sm` like every other dialog (QuickAdd D7), and its
"Create and open" follows the same routing: on a phone it opens the card page.

### D5. Navigation

**Recommendation: no bottom navigation bar.** It is the obvious mobile idiom and it is wrong
here, more so than when this was first written: the project nav is Board, Planning, Sprints, one
entry per container level, Dependencies, Timeline, Requirements, Reports, Test plans, Archive,
Team, Settings, plus plugin items. That does not reduce to four or five fixed tabs without
picking favourites the product does not have.

Instead: keep the drawer, and fix the top bar, which does not fit. Below `sm`:

- `QuickSearch` collapses from a 180px field to an icon that expands over the full bar width
  when tapped.
- The advanced-search button moves inside the expanded search, as a link beside the field, so
  it costs no width when search is closed.
- The partner-apps menu, system settings and the avatar stay as icons.

That brings the bar to about 310px at most (an administrator with partner apps), inside a 375px
screen.

Banners stay where they are, but below `sm` each one clamps to one line and expands when tapped,
so a long notice does not push the page down by a third of the screen. Dismissing still works as
it does now.

### D6. What replaces dragging

Three changes, in this order, because they carry very different risk:

**First, a card menu a finger can open.** Below `sm`, every card and row shows its menu button
all the time. Touch has no hover, and a long press is not discoverable and does not fire on iOS.
Desktops keep the right-click menu as it is (D11); the button on hover and focus that
[Accessibility](Accessibility.md) D8 plans for them is that spec's to add.

**Then, an explicit move action.** Every card gets "Move to..." in that menu, opening a list of
columns, sprints or parents depending on the surface. This works on every input device, is
reachable by keyboard and screen reader, and the decision of "what can this card move to from
here" is a pure function that can be unit tested in the existing style. It is the one-step
version of what the editor's fields already do. It shows on phones only (D11). Accessibility D8
specifies the same item for desktops; when that is built it reuses this one rather than adding a
second.

Containers already have a non-drag move: `ContainersPage`'s selection menu has "Move to" a new parent.
The card menu's version should call the same move, not a second one.

On the planning page "Move to..." first offered only what the layout's columns showed, as a drop
would. A phone shows one column at a time, so that hid most of what the card's own Sprint and
Parent fields allow: a story could not reach a feature from a layout with no Features column.
Since 2026-12-06 it offers the backlog, every open sprint and every level's containers, whatever
the layout is.

**Then, pointer-based dragging**, migrating `BucketShell`, `LevelColumn`, `EpicBucket`,
`BacklogBucket`, `BoardPage`, `DropSlot` and the planning page's drop handling from the HTML5
API to Pointer Events, following what `TimelineChart` already does. Long-press to lift, drag to
move, with `touch-action: none` on the card while lifted so the page does not scroll underneath.
This is the bigger and riskier change: it is the one path through the two most-used screens in
the product, and doing it badly regresses desktop.

The other drag surfaces do not join that migration:

| Surface | On a phone |
| --- | --- |
| Checklist items (`CardChecklist`) | Ticking works by tap, which is what a phone does with a checklist. Reordering gets move up and move down buttons on each item, on phones only. |
| Banners, partner apps | Admin lists, which D8 leaves as they are on a phone. Their move up and move down buttons are Accessibility D8's. |
| Unlinked list onto the graph | Already replaced on phones by "Link to..." (DependencyGraph). |

A library remains the alternative (`dnd-kit` and similar have touch sensors and solve autoscroll,
which hand-rolled pointer code will have to solve too). The repository still has no general drag
dependency; React Flow drags only inside the graph and does not help the board. The
recommendation stands: attempt the hand-rolled pointer migration first, because `TimelineChart`
proves the pattern works here, and fall back to a library if autoscroll and nested scroll
containers turn out to be the mess they often are.

### D7. Touch targets, safe areas, density

- **44px minimum** on anything tappable. `NavRow` already sets `minHeight: 44`; the many
  `<IconButton size="small">` instances render at about 30px. Fix once in `theme.ts` by giving
  `MuiIconButton` a min size under `sm` rather than editing call sites.
- **Safe areas.** Add `viewport-fit=cover` to the `index.html` viewport meta and pad the AppBar
  and any bottom-anchored element (the capture button, bottom sheets) with
  `env(safe-area-inset-*)`. Without it the app draws under the notch and the home indicator in
  standalone mode.
- **Page padding** becomes `p: { xs: 1.5, md: 3 }` in `AppLayout`.
- **Do not globally reduce density.** Desktop is fine; changing shared components for phone
  reasons is how a mobile pass makes the desktop app worse.

### D8. What phones deliberately do not get

Saying this explicitly, because an unmade decision here becomes an endless backlog:

| Surface | On a phone |
| --- | --- |
| Timeline / gantt | **Not on phones since 2026-12-06 (D12).** First decided: read and pan, roll-ups included. No editing. Drag already works via pointer events, but the handles are far too small to hit, and shrinking a gantt to 375px is not a solved problem worth solving here. |
| Dependency graph | **Not on phones since 2026-12-06 (D12).** First decided by DependencyGraph: table first, graph read, pan, zoom and tap, links made with "Link to...". |
| Planning layouts | Choosing a saved layout and its column, yes. Adding columns and saving or sharing layouts is desk work, and "Add column" is already hidden below `md`. |
| Test plan step editing (`StepsGrid`, `StepSetsLibrary`, `TestPlanEditor`) | Horizontally scrollable table, unchanged. Authoring a test procedure is a desk activity. |
| Reports and program reports | Charts reflow (MUI X charts are width-responsive already); the comparison tables stay scrollable. |
| The advanced search builder | Usable as it reflows; typing a query works. No phone-specific builder. The results get cards (D3). |
| System settings, plugin install/browse, card types, hierarchy and link-type settings | **Not on phones since 2026-12-06 (D12)**, with project settings and the archive. First decided: scrollable, unchanged. Administering an instance from a phone is not a use case worth designing for. |
| Planning (`ProjectDetailPage`) | One column at a time, already built, plus capture. See D9. |
| **Running** a test (`TestRunPage`) | **This one does get a phone layout.** Executing a test while away from a desk is the single most plausible phone task in the product. |

That last row is the interesting one, and it inverts the usual assumption: the test *authoring*
screens are desktop work and the test *execution* screen is the strongest mobile case in the app.

### D9. Planning on a phone is capture, not planning

Planning is a multi-column, drag-driven, whole-backlog activity. It is a desk activity, and no
phone layout makes it otherwise. But the thing people actually want to do from a phone is not
planning at all: it is **getting an idea into the system before it is lost**. A bug noticed in a
standup, a request from a hallway conversation, a thought on a commute. That is capture, and it
has almost nothing in common with the planning page except that both produce cards.

So phones get two things.

**Capture: `QuickAddDialog` in a capture mode.** QuickAdd D7 already settled that capture and
quick add are one component with different props, so this is not a new screen:

| | Quick add (today) | Capture (new) |
| --- | --- | --- |
| Opened from | A bucket's or board cell's `+` | A floating action button |
| Project | Fixed: the page's | A picker, defaulting to the sidebar's project (`prefKeys.sidebarProject`) |
| Type | Last used in the project, else the lowest-level schedulable type (QuickAdd D3) | The same |
| Destination | Prefilled from the bucket | Always the backlog, not shown |
| Tag | None | `needs-triage` (D10) |
| Layout | Modal; full screen below `sm` (D4) | The same |

- **Title** is the only required field, matching the API, where `CreateCardDto.Title` is
  `required` and every other field is optional.
- **Description** stays collapsed behind "Add description", as in quick add. It is what makes
  capture worth more than a title: a title alone is often not enough to reconstruct what was
  meant three days later.
- **Everything else is deliberately absent**: no estimate, no assignee, no sprint, no parent, no
  dates, no priority. Those are triage decisions, and asking for them at capture time is what
  makes people not bother capturing. "Create another" stays, for a list of ideas in one sitting.

A card created this way lands in the backlog with state `New`, which is what
`CardService.AddAsync` does when no `ColumnId` is supplied. `CreateCardDto.Tags` already exists
and is normalized on create. No backend change is needed.

The floating button goes on the home dashboard, the project dashboard, the planning page and the
board. It is the one thing a phone user is most likely to have opened the app to do, so it
should never be more than one tap away. It shows on phones only (D11, open question 3).

**The planning page itself** is already reduced on a phone (one column at a time, no dragging),
by [PlanningLayouts](PlanningLayouts.md). Moving cards there goes through the editor until
"Move to..." (D6) lands.

Photo attachment is the obvious next request (screenshot a bug, photograph a whiteboard) and is
deliberately **not** in scope here. Descriptions are markdown and the codebase already has
`images.ts` doing data-URL resizing for profile images, so it is achievable, but it is a separate
feature with its own storage question and it should not hold up capture.

### D10. Marking what was captured

The ask was to tag cards created on a phone so they can be found from a desk later. The
mechanism for that is already wired end to end, which makes this cheap:

| Layer | State |
| --- | --- |
| `Card.Tags` | `List<string>` on the entity |
| Normalization | `CardTags.Normalize` runs on create and update, dedupes case-insensitively |
| API filter | `GET /api/v1/cards/query?tag=` exists, scoped to accessible projects |
| Desktop UI | The basic search has a **Tag** filter, and the advanced search takes `tag:needs-triage` |
| A link to the queue | `/search?query=tag:needs-triage` opens the advanced search with it |
| Display | Tags render as chips on planning rows and search results |

So the whole feature is: have capture send one tag, and give the editor a way to clear it. There
is no backend work, no migration, and no new desktop screen.

**But name it for the state, not the device.** "Created on mobile" is provenance: it is true
forever and never needs clearing, so a filter on it grows without bound and six months in it
answers "which cards were once typed on a phone", which nobody is asking. What "easily found
later" actually means is a *queue*, and a queue has to shrink. Recommendation:

```ts
/** Applied by capture; cleared when someone completes the card's details. */
export const TRIAGE_TAG = "needs-triage";
```

Initially the two sets are identical, because capture is the only thing that applies the tag.
They diverge exactly where they should: as people triage, the queue empties, and the filter
keeps meaning something.

That only works if there is a way to clear it, so the tag needs a matching action: when a card
carrying `needs-triage` is opened, the editor shows a **Triaged** button that drops the tag. One
tap, explicit. Do not clear it automatically on save, because fixing a typo is not triage.

Four things to be honest about with a tag-based approach:

1. **It shares a namespace with user tags.** Someone can type `needs-triage` by hand, or delete
   it from a card. That is acceptable: it is a workflow hint, not an access control, and the
   alternative (a reserved-tag convention, or a separate column) costs a migration to protect
   something nobody is attacking.
2. **`CardTags.MaxTags` is 20 and `Normalize` stops at the cap.** A card that somehow already
   carries 20 tags would silently lose this one. Irrelevant for capture, which sends exactly one
   tag, and a real hazard if the tag ever starts being applied server-side to existing cards.
3. **It records nothing durable about origin.** Device provenance as a permanent fact is a
   genuinely different feature: a column on `Card`, a migration, a DTO field, mapping, and query
   support, in service of a question nobody has asked yet. Deferred, and recorded here as
   deferred.
4. **The Triage plugin also says "triage".** It adds severity, triage outcome and notes to work
   items. The **Triaged** button only removes the tag; it never writes the plugin's fields, and
   core reads plugin data without changing it. Its tooltip says so: "Removes the needs-triage
   tag".

### D11. Desktop stays as it is

Decided on 2026-12-05, when the work started: nothing in this spec changes what a desktop shows,
with one exception.

| Piece | Desktop |
| --- | --- |
| The capture button, "Move to...", the always-visible card menu button | Not shown |
| Full-screen dialogs, the card page instead of the editor, cards instead of tables, scroll-snap, the compact top bar, the one-line banners, page padding, touch target sizes | Below `sm` only |
| The **Triaged** button | **Shown**, but only on cards carrying `needs-triage`. The desk is where captured cards get sorted, so the button has to be there. Every other card looks as it does now. |
| Pointer dragging (phase 7) | Replaces the HTML5 drag on every device, so a desktop drags with the same gestures, the same highlights and the same results as before. The existing browser tests that drag are the check. |

Each phone-only piece reads `useIsPhone()`, so the desktop branch of every change is the code that
was there before.

### D12. What phones do not get at all

Decided on 2026-12-06, after using the phone layouts. D8 left the desk pages as they were, to be
scrolled. In use that was the worst of both: each one was too cramped to work in, and each still
cost a test and a fix with every change. A phone is for capture, checking and moving work; the
pages below are planning and admin, which happen at a desk, so phones do not get them.

| Page or feature | Why it is desk work |
| --- | --- |
| The timelines: a project's Gantt and a program's timeline | Too little room either way: not enough height to edit a bar, and bars too narrow to read. |
| Dependencies | The graph needs room, and on a phone the problems sat under a canvas that took the scroll. A card's own links are on its page. |
| Project settings, system settings, the plugin browser | Administering a project or an instance. |
| The archive | Restoring deleted work is rare and deliberate. |
| Changing the board: adding, moving, limiting and deleting columns, adding and deleting lanes | Changes the board's shape for everyone. A phone moves and opens cards. |

How they leave:

- **The menus.** Below `sm` their entries are left out of the project menu (`shownOn` in
  `phonePages.ts`), and the top bar leaves out the system settings icon.
- **The addresses stay.** A link or a bookmark opened on a phone shows `NotOnPhone`'s note, that
  the page needs a bigger screen, with a link to the project or the dashboard. The page is not
  rendered, so its chunk is not loaded.
- **The dependency graph's shortcuts go too.** Added on 2026-12-07, when they were found still
  on phones. Besides its menu entry, the graph opens from:
  - the planning page's sprint and container headers, with a button and the problem counts;
  - a sprint's page and a container's page;
  - a card's "Show in graph".

  Each of these goes through `DependencyGraphGate`, which leaves it out on a phone. One switch,
  `DEPENDENCY_GRAPH_ON_PHONES` in `phonePages.ts`, decides for all of them, and for the menu entry
  and the page's address as well. Bringing the graph back to phones is that one change.
- **Programs** have no planning page, so opening one went to its timeline. On a phone it goes to
  the program's dashboard (`programHome`), and the dashboard and reports drop their Timeline
  button.
- **The way back is the browser's.** "Desktop site" in Chrome or "Request Desktop Website" in
  Safari lays the page out wider than `sm`, which brings everything back. Nothing in the app needs
  a switch of its own.
- **Plugins** can do the same: `hideOnPhone` on a plugin leaves all of it off phones, and on one
  nav item and its route leaves out one page ([FrontendPlugins.md](FrontendPlugins.md#phones)).
- **What these pages had for phones is removed**, not kept out of reach: the dependency page's
  Table default, its bottom sheet and its link cards.

Two smaller cuts in the same pass:

- **The sign-in page** on a phone is the product's name, the tagline and the form, centred in the
  visible screen (`100dvh`), with nothing to scroll. The feature list and the "new here" note stay
  on desktops; the form's hint already says where an account comes from.
- **The board's header** drops its link to planning, which the menu has, so that without the
  editing buttons it is the board picker and the lane toggle.

D11 holds: every one of these is on a phone only, either way up (D1).

### D13. A list's filters tuck away

Decided on 2026-12-06, after using the phone layouts. A list page's row of search, filters, sort
and view switch wrapped to three or four rows on a phone, so the list started below the fold, and
most of those controls are rarely touched.

On a phone a list keeps one control in view, with an arrow to its right that opens the rest in a
row below it. They start closed. While closed, a dot on the arrow says that one of them is
narrowing the list, so a short list is never a mystery. The sort is not counted: it changes the
order, not what is shown.

| Page | In view | Behind the arrow |
| --- | --- | --- |
| Containers, Sprints, Requirements, Test plans | The search field | Type, status, contents, the level above, coverage, last run, sort |
| A sprint's and a container's work (`WorkItemBrowser`) | The search field | State, assignee, type, grouping, sort |
| Search | The search field | Project, type, state, tag, assignee |
| Planning | The layout picker, and Save, Save as and Discard when the layout has changed | Hide completed, sort |

`FilterBar` is the shared piece. On a desktop it is the row each page had, with the page's own
spacing, so the desktop is unchanged (D11). The search page and the planning page lay their
controls out differently on a desktop, so they keep that layout and use the phone half alone
(`PhoneFilters`). The board's header is already one row on a phone (D12) and is left alone.

### D14. A title keeps its toggle beside it

Decided on 2026-12-06, with D13. On a desktop the Sprints, Containers and Reports pages have the
Points/Tasks toggle on the title's row. On a phone it wrapped below, because a "Plan work" button
shared the row (since removed) or, on the reports, the export button and the sprint picker did.

On a phone the toggle stays on the title's row, and the title gives way before the row wraps, cut
short with an ellipsis (`TitleRow`). There is room for it: the longest title, "Containers", and the
toggle fit a phone 320px wide. The reports make the room by showing the export as an icon, and by
giving the sprint picker a row of its own below. On a desktop each header is as it was (D11).

## Approach: centralize, do not sprinkle

The failure mode for this kind of work is 400 inline `{ xs: ..., md: ... }` edits that nobody
can review and that drift the moment a new page is added. A few shared pieces carry most of it:

| Piece | Replaces |
| --- | --- |
| `useIsPhone()` | Ad-hoc `useMediaQuery` calls for the phone question (one today, in `DependenciesPage`) |
| `<ResponsiveDialog>` | The `<Dialog>`s in 30 files |
| The phone rule in `useListView` | Per-page decisions about cards or table |
| `<DataView>` ([DataView](DataView.md)) | The four hand-rolled filter bars, toggles and renderings |
| Theme defaults for touch target size | Per-call-site `size` props |
| `AppLayout` padding, top bar and banner changes | Per-page padding fixes |
| `QuickAddDialog`'s capture mode plus a FAB slot | Per-page "new item" affordances |

`<DataView>` has its own spec now, and the order it gives still holds: draw the abstraction from
the four working pages first, then add the phone rendering in one place rather than four.

## Sequencing

Ordered so that each phase is shippable and the phase that changes usability most comes first.

**Phase 1 - Capture (D9, D10).** `QuickAddDialog`'s capture mode (project picker, backlog
destination, the tag), the floating button, and the **Triaged** button that clears the tag. First
because it is the highest value for the least risk: it touches no existing layout, needs no
backend change, and it is the thing a phone is actually good for. It is also the only phase here
that desktop users notice, since the triage queue is their inbox.

**Phase 2 - The shell and the frame (D1, D5, D7).** `useIsPhone`, the top bar, banners, page
padding, safe areas and touch target minimums. Small, low-risk, and improves every screen at
once.

**Phase 3 - Dialogs and the card page (D4).** `ResponsiveDialog`, and phones sent to
`CardDetailPage` instead of the editor modal. Ahead of "Move to..." because the editor is how a
phone moves work today, and because it improves every edit, not only moves.

**Phase 4 - Moving without dragging (D6, first two parts).** The always-visible card menu button
on phones, and "Move to..." in it. Accessibility D8 reuses both for desktops later.

**Phase 5 - Tables to cards (D3).** The phone rule in `useListView`, then cards for
`SearchResults`, `TestRunPage` and `LinkTable`. Extract `<DataView>` here if the shapes agree.

**Phase 6 - The board (D2).** Scroll-snap columns with a position indicator. The planning page's
phone layout is already built.

**Phase 7 - Pointer dragging (D6, last part).** The `BucketShell` / `LevelColumn` /
`EpicBucket` / `BacklogBucket` / `BoardPage` / `DropSlot` migration. Last because it is the
riskiest and because phases 3 and 4 already removed the urgency.

Phases 1 through 6 are each a day or two. Phase 7 is the one that could take a week and regress
desktop, which is the argument for it being last rather than first.

**Phase 8 - Scope (D12), added 2026-12-06.** The desk pages and the board's editing leave phones,
plugins get `hideOnPhone`, the sign-in page fits one screen, the board gets column tabs (D2), and
the planning page's "Move to..." offers every level and sprint (D6). A phone on its side counts
as a phone (D1).

Phases 1 to 3 are the minimum that makes a phone worth installing: work goes in, the screen fits,
and any card can be opened and changed. Phase 4 makes moving work quick. Everything after that is
comfort.

## Testing

Two kinds of test exist now, and each covers a different half of this work.

**Unit tests: the decisions, as pure functions.** The web app has 566 tests across 58 files, run
by Vitest. They are pure logic: there is no jsdom and no `@testing-library`, and the few that
render a component do it with `renderToStaticMarkup`. Keep that style and extract the decisions
into pure functions next to their test, matching the existing `quickAdd.ts` + `quickAdd.test.ts`
pattern:

- What capture sends for a given project, type and title (phase 1): the destination, the tag,
  and the fields deliberately left unset. Pure, and it pins D9's "nothing else" rule against the
  drift that adds an estimate field six months from now. It extends `quickAdd.ts` rather than
  starting a new module.
- Whether a card still needs triage (phase 1). One predicate over its tags, and it is what the
  **Triaged** button and any queue count both read.
- Where a card may move from a given surface (phase 4) is a pure function of the board or
  planning layout, the card, and the caller's rights. That is the part with real logic in it,
  and it is testable exactly like `cardSort.ts` is today.
- Which view a browse page shows for a given width and stored preference (phase 5). It is where
  the D3 "force, do not default" rule actually lives, so it is worth pinning.

**Browser tests: whether the layout fits.** `AgilePlanner.IntegrationTests` drives every
signed-in page in Playwright, with one browser context at 1600x1000 (`WebBrowser.cs`). A second
context at phone size (375x812, `IsMobile` and `HasTouch` on) runs the same pages with checks
that are real assertions rather than screenshots. A third context is the same phone on its side
(812x375).

- No page scrolls sideways (`document.documentElement.scrollWidth` is not wider than the
  viewport), except the surfaces D8 leaves scrollable.
- The top bar's items all sit inside the viewport.
- A dialog opened on a phone fills the screen, and a card opens as its page.
- Capture end to end: the floating button, a title, and a card in the backlog carrying
  `needs-triage`.
- "Move to..." moves a card, using taps, and on the planning page reaches a feature from any layout.
- A list keeps its search in view and opens its other filters with the arrow, which carries a dot
  while a tucked filter narrows the list (D13).
- The Sprints, Containers and Reports titles keep the Points/Tasks toggle on their row, 320px wide
  (D14).
- The sign-in page fits a small phone's visible screen without scrolling.
- The pages of D12 show their note, and the menu, the board and every way into the dependency
  graph leave out what D12 takes away.
- The board's tabs bring a column on screen, and follow a swipe.
- On its side a phone is a phone still: the pages fit it, so does the sign-in page, the board has
  its tabs and no editing, and a D12 page shows its note. A desktop window made short, and a phone
  showing the desktop site, keep the desktop.

Emulated touch does not prove what a real finger does to HTML5 drag, long press or the safe
areas. Those are checked on a real device, on the Meshnet dev cluster.

Backend-side, phase 1 needs no new C#, which is worth stating because it means the existing
`CardTagsTests` already covers the normalization the tag depends on. The one case worth adding
there is that a tag survives a round trip through create when it is the only tag, since that is
the whole feature.

One warning, from section 1.4 of [CodeStandards.md](CodeStandards.md): the sideways-scroll check
above is a guard, so **break it on purpose and watch it fail first** (put a 600px box on a page).
A check that matches nothing passes.

## Open questions

1. **Does HTML5 drag really not fire on the target devices?** Phase 4 assumes it does not. Both
   iPhones and Android phones are in use (decided 2026-12-05), so the card menu needs its
   visible button either way; whether a card moves by drag is a minute on the installed PWA
   against the Meshnet dev cluster, on each, and should be settled before phase 4 is scheduled.
2. **Is the tablet experience actually fine?** The report is "usable for the most part". If
   "most part" means the board, then tablets have the same drag problem as phones and the
   priority order does not change - but the D1 decision to leave tablets on the desktop layout
   would need revisiting. The planning page already gives portrait tablets one column at a time.
3. **Should capture be phone-only?** The component is shared at every width (QuickAdd D7), but
   the floating button shows on phones only, to leave desktops as they are (D11). The tag
   belongs to the capture entry point, not to the width: a bucket's `+` adds no tag. Showing the
   button on desktops later is a one-line change.
4. **Is `needs-triage` the right name, and should it be configurable?** A constant is the right
   call for v1. A project setting is the obvious follow-up if teams want their own word for the
   inbox, and the tag is free-form already, so nothing blocks it later. The Triage plugin's use
   of the word (D10, point 4) is a reason to keep the button's tooltip precise, not to rename.
5. **Should `orientation` stay `"any"`?** Yes. Since 2026-12-06 a phone on its side is a phone
   (D1), with a shorter top bar, two board columns on screen and the sign-in page laid out
   across. Worth confirming nobody wants it locked.
6. **Plugin surfaces.** Decided 2026-12-05: mobile support is a property of the whole product.
   The SDK exports `useIsPhone` and `ResponsiveDialog`, as additions to contract 3.7.0, which is
   not yet published, and [FrontendPlugins.md](FrontendPlugins.md#phones) says what a plugin page
   does with them. The first-party plugins adopt them in AgilePlanner.Plugins once 3.7.0 is on
   the feed. Since 2026-12-06 3.7.0 also has `hideOnPhone`, for a plugin or a page of one that
   needs a desk (D12). No first-party plugin sets it: their pages already follow the phone rules.

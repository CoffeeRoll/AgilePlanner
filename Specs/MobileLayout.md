# Mobile layouts

> **Status:** Design - Not built. Seven phases, none started.

What it takes for the installed PWA to be worth using on a phone.

Nothing here is implemented. This is the design and the sequencing.

## The problem

The app installs as a PWA, so phones and tablets already get it on the home screen in a
standalone window. What they get inside that window is the desktop layout. On a tablet that is
mostly fine. On a phone it is not, and the reason is worth separating into two very different
kinds of failure:

1. **Things that do not fit.** Fixed-width tables, a board built from 280px columns, a
   1378-line editor in a modal sized for a laptop. Annoying, scrollable, survivable.
2. **Things that do not work at all.** The board and the planning page move work by
   HTML5 drag-and-drop, which touch input does not drive. There is no gesture on a phone that
   moves a card.

The second is the one that matters. A layout pass makes the app pleasant; it does not make it
usable, because the two screens the product is actually *for* are read-only on a phone no
matter how well they are laid out. Any plan that starts with breakpoints is doing the easy half
first.

There is also a third thing, which is not a defect at all: **the most valuable phone feature is
one the desktop app does not have either.** Getting an idea into the backlog before it is lost
is the thing a phone is genuinely better at than a laptop, and today the only way to create an
item is a 1378-line editor or a title-only quick-add buried inside an epic. That is D9 and D10
below, and it is first in the sequencing precisely because it is additive: it fixes nothing and
breaks nothing, it just makes the phone worth having.

## What is actually wrong

Measured against the current tree rather than estimated.

### Drag and drop is desktop-only

Six files implement dragging, all of them with the HTML5 drag API (`draggable`,
`onDragStart`, `onDragOver`, `onDrop`):

| File | What it drags |
| --- | --- |
| [`components/planning/BucketShell.tsx`](../AgilePlanner.WebReact/src/components/planning/BucketShell.tsx) | The shared bucket: reorder within, drop between |
| [`pages/BoardPage.tsx`](../AgilePlanner.WebReact/src/pages/BoardPage.tsx) | Cards between board columns and lanes |
| [`pages/ProjectDetailPage.tsx`](../AgilePlanner.WebReact/src/pages/ProjectDetailPage.tsx) | Cards between planning panels |
| [`components/planning/BacklogBucket.tsx`](../AgilePlanner.WebReact/src/components/planning/BacklogBucket.tsx) | Backlog drop target |
| [`components/planning/RemoveFromEpicStrip.tsx`](../AgilePlanner.WebReact/src/components/planning/RemoveFromEpicStrip.tsx) | The drag-revealed unparent strip |
| [`components/DropSlot.tsx`](../AgilePlanner.WebReact/src/components/DropSlot.tsx) | The insertion gap between rows |

A grep for `onTouchStart`, `onPointerDown`, `touch-action`, or any pointer handling across all
114 source files returns **exactly one file**, and it is not any of these: it is
[`components/timeline/TimelineChart.tsx`](../AgilePlanner.WebReact/src/components/timeline/TimelineChart.tsx),
which drives its bar drag and its two resize handles from `onPointerDown` plus window-level
`pointermove`.

So the timeline is the one draggable surface in the product that already works under a finger,
and the pattern to migrate the others toward is already in the repository. That is convenient,
and it is also the evidence for the claim: nothing else has a touch path, because nothing else
has any pointer code at all.

> **Confirm this on the device before building on it.** The claim that HTML5 drag never starts
> from touch is a platform behaviour, and I could not exercise a real touch drag from here. It
> is a ten-second check on the installed PWA: open a board and try to move a card. If a card
> does move, phase 2 below is wrong and should be rewritten before anyone starts it. Phase 1
> does not depend on the answer.

### Layout adaptation barely exists

**15 of 114** source files reference a breakpoint or a media query at all, and several of those
are only a dialog `maxWidth`. The concrete consequences on a 375px viewport:

| Symptom | Where | Detail |
| --- | --- | --- |
| Board shows 1.3 columns | `BoardPage.tsx` | `COL_WIDTH = 280` fixed, plus 16px gaps |
| Eight tables force horizontal scroll | Requirements, TestPlans, TestRuns, TestPlanRuns, StepsGrid, StepSetsLibrary, TestPlanEditor, Search | `minWidth` of 620 to 760px, set explicitly |
| The top bar overflows | `AppLayout.tsx` + `QuickSearch.tsx` | menu 48 + brand ~32 + search 180 + search icon 48 + admin 48 + avatar 40 is about 396px of content in a 375px bar |
| Every dialog is a windowed modal | 22 files render `<Dialog>` | `fullScreen` appears **zero** times in the codebase |
| The card editor is the worst of those | `CardEditorDialog.tsx`, 1378 lines | `maxWidth="md"` with tabs, plugin fields, references and comments inside |
| Page padding eats 13% of the width | `AppLayout.tsx` | `<Box component="main" sx={{ p: 3 }}>` is 24px each side, unconditionally |

### What already works, and should be built on rather than replaced

Worth stating because it changes the size of the job:

- **The shell is already responsive.** `AppLayout` swaps a permanent drawer for a temporary one
  below `md`, has the hamburger, and hides the brand wordmark below `sm`. Navigation on a phone
  is largely done.
- **Four pages already have a card view.** Sprints, Epics, Requirements and Test plans each
  define `type ViewMode = "cards" | "table"` with a persisted toggle. The answer to "what
  replaces a table on a phone" is already designed, shipped, and familiar. The mobile work is to
  *choose* it by default on small screens, not to invent it.
- **Preferences are centralized** in [`prefs.ts`](../AgilePlanner.WebReact/src/prefs.ts), so a
  per-device layout preference has an obvious home.
- **The theme is centralized** in [`theme.ts`](../AgilePlanner.WebReact/src/theme.ts) with a
  `components` block already in use, so touch target sizing is one edit rather than a hundred.
- **The PWA manifest is sound**: `display: standalone`, correct icons including maskable, and a
  prompt-based update flow. The only mobile-specific gap is `orientation: "any"` combined with
  a board that has no portrait layout, which is a design decision below rather than a bug.

## Decisions

The parts that are judgement rather than mechanics. Each has a recommendation, because a spec
that lists options without choosing is a meeting, not a plan.

### D1. What "phone" means

MUI's defaults are `xs: 0, sm: 600, md: 900, lg: 1200`. The shell currently switches its drawer
at `md`, which puts a portrait iPad (768px) on the hamburger and a landscape iPad (1024px) on
the permanent rail.

**Recommendation: keep the drawer switch at `md`, and treat `< sm` (600px) as "phone".** Two
breakpoints doing two different jobs is correct here, not sloppy: the drawer question is "is
there room for a 240px rail beside the content", and the phone question is "does this layout
need to be a different layout". A portrait tablet answers no to the first and yes to the
second... but the user reports tablets are already usable, so tablets stay on the desktop layout
with the drawer collapsed and get no further work.

Expose it once as a hook rather than as 100 inline `useMediaQuery` calls:

```ts
/** True on phone-width viewports, where layouts switch rather than merely reflow. */
export const useIsPhone = () => useMediaQuery((t: Theme) => t.breakpoints.down("sm"));
```

### D2. The board on a phone

Three candidates:

| Option | How it reads | Cost |
| --- | --- | --- |
| Horizontal scroll-snap, one column per screen | Column fills the viewport, swipe left/right between columns, header sticky with a position indicator | Low: `scroll-snap-type` plus a width change |
| Column picker, one column at a time | A select at the top chooses the visible column | Medium, and loses the sense of a board |
| Accordion of columns stacked vertically | Every column is a collapsible section | Medium, and scrolling through "Done" to reach "In Progress" is bad |

**Recommendation: scroll-snap.** It keeps the board a board, it is the cheapest, and swiping
between columns is the gesture people already expect. Set `COL_WIDTH` to `100vw` minus padding
below `sm`, add `scroll-snap-type: x mandatory` to the existing scroll container (which already
exists, at `BoardPage.tsx` line 567) and `scroll-snap-align: start` to each column. Add a small
"3 of 5" indicator beside the column name so the position is legible.

Lane grouping (the assignee/configured swimlane split) stays, stacked vertically as it already
is.

### D3. Tables

**Recommendation: below `sm`, force the existing card view and hide the toggle.** Not "default
to it" - force it. A table with a 720px `minWidth` on a 375px screen is never the right answer,
and leaving the toggle available invites someone to pick it once and then be stuck in a
sideways-scrolling table forever, because the preference persists.

The four pages that already have the toggle get this nearly free. The pages with a table and
**no** card view need one built:

- `SearchPage` (results)
- `TestRunPage` and `TestPlanRunsPage` (run steps and run history)
- `StepsGrid`, `StepSetsLibrary`, `TestPlanEditor` (step editing)
- `ProgramReportsPage`, `ReportsPage`, `ProjectSettingsPage`, `SystemSettingsPage`

Not all of those deserve one - see D8.

### D4. Dialogs

**Recommendation: a shared `ResponsiveDialog` that sets `fullScreen` below `sm`,** and replace
all 22 `<Dialog>` call sites with it. MUI supports this directly; the work is mechanical.

`CardEditorDialog` is the exception worth thinking about rather than converting. It already has
a page form (`CardDetailPage` renders it with `variant` set for the full layout). On a phone,
**navigate to the card page instead of opening the dialog** - the URL is already stable and
linkable, back already works, and it avoids a 1378-line component trying to be a bottom sheet.
That is a routing change at the call sites, not a layout change inside the editor.

### D5. Navigation

**Recommendation: no bottom navigation bar.** It is the obvious mobile idiom and it is wrong
here: the nav is project-scoped and runs to a dozen entries (Board, Planning, Sprints, Epics,
Timeline, Requirements, Reports, Test plans, Archive, Team, Settings, plus plugin items), which
does not reduce to four or five fixed tabs without picking favourites the product does not have.

Instead: keep the drawer, and fix the top bar, which currently overflows. Below `sm`, collapse
`QuickSearch` from a 180px inline field to an icon that expands over the full bar width when
tapped. That recovers about 130px and removes the overflow.

### D6. What replaces dragging

Two changes, in this order, because they carry very different risk:

**First, an explicit move action.** Every card gets "Move to..." in its existing context menu
(`useCardFlagMenu.tsx` already provides one), opening a list of columns, sprints or epics
depending on the surface. This works on every input device, is reachable by keyboard and screen
reader, and the decision of "what can this card move to from here" is a pure function that can
be unit tested in the existing style. It unblocks phones without touching the drag machinery at
all.

**Then, pointer-based dragging**, migrating `BucketShell`, `BoardPage` and `DropSlot` from the
HTML5 API to Pointer Events, following what `TimelineChart` already does. Long-press to lift,
drag to move, with `touch-action: none` on the card while lifted so the page does not scroll
underneath. This is the bigger and riskier change: it is the one path through the two most-used
screens in the product, and doing it badly regresses desktop.

A third option is a library (`dnd-kit` and similar have touch sensors and solve autoscroll,
which hand-rolled pointer code will have to solve too). Worth pricing honestly: the repo
currently has zero drag dependencies and hand-rolls all of it, so this trades a chunk of custom
code for a dependency. My recommendation is to attempt the hand-rolled pointer migration first,
because `TimelineChart` proves the pattern works here, and to fall back to the library if
autoscroll and nested scroll containers turn out to be the mess they often are.

### D7. Touch targets, safe areas, density

- **44px minimum** on anything tappable. `NavRow` already sets `minHeight: 44`; the many
  `<IconButton size="small">` instances render at about 30px. Fix once in `theme.ts` by giving
  `MuiIconButton` a min size under `sm` rather than editing call sites.
- **Safe areas.** Add `viewport-fit=cover` to the `index.html` viewport meta and pad the AppBar
  and any bottom-anchored element with `env(safe-area-inset-*)`. Without it the app draws under
  the notch and the home indicator in standalone mode.
- **Page padding** becomes `p: { xs: 1.5, md: 3 }` in `AppLayout`.
- **Do not globally reduce density.** Desktop is fine; changing shared components for phone
  reasons is how a mobile pass makes the desktop app worse.

### D8. What phones deliberately do not get

Saying this explicitly, because an unmade decision here becomes an endless backlog:

| Surface | On a phone |
| --- | --- |
| Timeline / gantt | Read and pan. No editing. Drag already works via pointer events, but the handles are far too small to hit, and shrinking a gantt to 375px is not a solved problem worth solving here. |
| Test plan step editing (`StepsGrid`, `StepSetsLibrary`, `TestPlanEditor`) | Horizontally scrollable table, unchanged. Authoring a test procedure is a desk activity. |
| Reports and program reports | Charts reflow (MUI X charts are width-responsive already); the comparison tables stay scrollable. |
| System settings, plugin install/browse | Scrollable, unchanged. Administering an instance from a phone is not a use case worth designing for. |
| Planning (`ProjectDetailPage`) | Reduced to one panel plus capture. See D9. |
| **Running** a test (`TestRunPage`) | **This one does get a phone layout.** Executing a test while away from a desk is the single most plausible phone task in the product. |

That last row is the interesting one, and it is worth noticing that it inverts the usual
assumption: the test *authoring* screens are desktop work and the test *execution* screen is the
strongest mobile case in the app.

### D9. Planning on a phone is capture, not planning

Planning is a multi-panel, drag-driven, whole-backlog activity. It is a desk activity, and no
phone layout makes it otherwise. But the thing people actually want to do from a phone is not
planning at all: it is **getting an idea into the system before it is lost**. A bug noticed in a
standup, a request from a hallway conversation, a thought on a commute. That is capture, and it
has almost nothing in common with the planning page except that both produce cards.

So phones get two things, and neither is the planning page as it stands.

**A capture screen.** Project, type, title, description. Nothing else.

- **Title** is the only required field, matching the API, where `CreateCardDto.Title` is
  `required` and every other field is optional.
- **Description** is the field that makes this worth building rather than reusing the existing
  title-only quick add. `EpicBucket` already has an `onAddTask(title)` text field, which proves
  the pattern works, and also proves its limit: a title alone is often not enough to reconstruct
  what you meant three days later.
- **Project** defaults to the sidebar's current project (`prefKeys.sidebarProject` already
  persists it) and is changeable.
- **Type** defaults to the project's `DefaultCardType`, which the entity already carries.
- Everything else is deliberately absent: no estimate, no assignee, no sprint, no epic, no
  dates, no priority. Those are triage decisions, and asking for them at capture time is what
  makes people not bother capturing.

A card created this way lands in the backlog with state `New`, which is already what
`CardService.AddAsync` does when no `ColumnId` is supplied. No backend change is needed for the
placement.

**A reduced planning page.** The three panels (backlog, sprints, epics) already stack vertically
below `md`, because the grid is `{ xs: "1fr", md: repeat(n, 1fr) }`. Stacked is not the same as
usable: you get two or three full-height buckets in one very long scroll. Below `sm`, show
**one** panel with the existing `ToggleButtonGroup` collapsed to a select, defaulting to backlog.
Cards move via the "Move to..." action from D6, not by dragging.

Entry point for capture: a floating action button on the dashboard, the planning page, and the
board. It is the one thing a phone user is most likely to have opened the app to do, so it
should never be more than one tap away.

Photo attachment is the obvious next request (screenshot a bug, photograph a whiteboard) and is
deliberately **not** in scope here. Descriptions are markdown and the codebase already has
`images.ts` doing data-URL resizing for profile images, so it is achievable, but it is a
separate feature with its own storage question and it should not hold up capture.

### D10. Marking what was captured

The ask was to tag cards created on a phone so they can be found from a desk later. The
mechanism for that is already wired end to end, which makes this cheap:

| Layer | State |
| --- | --- |
| `Card.Tags` | `List<string>` on the entity |
| Normalization | `CardTags.Normalize` runs on create and update, dedupes case-insensitively |
| API filter | `GET /api/v1/cards/query?tag=` already exists, scoped to accessible projects |
| Desktop UI | `SearchPage` already renders a **Tag** filter field |
| Display | Tags already render as chips on planning bucket rows and search results |

So the whole feature is: have the capture screen send one tag. There is no backend work, no
migration, and no new desktop screen.

**But name it for the state, not the device.** This is the one place I would push back on the
brief. "Created on mobile" is provenance: it is true forever and never needs clearing, so a
filter on it grows without bound and six months in it answers "which cards were once typed on a
phone", which nobody is asking. What "easily found later" actually means is a *queue*, and a
queue has to shrink. Recommendation:

```ts
/** Applied by the phone capture screen; cleared when someone completes the card's details. */
export const TRIAGE_TAG = "needs-triage";
```

Initially the two sets are identical, because capture is the only thing that applies the tag.
They diverge exactly where you want them to: as people triage, the queue empties, and the filter
keeps meaning something.

That only works if there is a way to clear it, so the tag needs a matching action: when a card
carrying `needs-triage` is opened on desktop, `CardEditorDialog` shows a **Triaged** button that
drops the tag. One tap, explicit. Do not clear it automatically on save, because fixing a typo is
not triage.

Three things to be honest about with a tag-based approach:

1. **It shares a namespace with user tags.** Someone can type `needs-triage` by hand, or delete
   it from a card. That is acceptable: it is a workflow hint, not an access control, and the
   alternative (a reserved-tag convention, or a separate column) costs a migration to protect
   something nobody is attacking.
2. **`CardTags.MaxTags` is 20 and `Normalize` stops at the cap.** A card that somehow already
   carries 20 tags would silently lose this one. Irrelevant for a capture screen sending exactly
   one tag, and a real hazard if the tag ever starts being applied server-side to existing cards.
3. **It records nothing durable about origin.** If you do want device provenance as a permanent
   fact for its own sake, that is a genuinely different feature: a column on `Card`, a migration,
   a DTO field, mapping, and query support, in service of a question nobody has asked yet. My
   recommendation is to defer it and write down that it was deferred, which this paragraph is.

## Approach: centralize, do not sprinkle

The failure mode for this kind of work is 400 inline `{ xs: ..., md: ... }` edits that nobody
can review and that drift the moment a new page is added. Five shared pieces carry most of it:

| Piece | Replaces |
| --- | --- |
| `useIsPhone()` | Ad-hoc `useMediaQuery` calls |
| `<ResponsiveDialog>` | 22 `<Dialog>` call sites |
| `<DataView>` (table above `sm`, cards below, one column definition) | The four hand-rolled `ViewMode` toggles, and the pages that need one |
| Theme defaults for touch target size | Per-call-site `size` props |
| `AppLayout` padding and top bar changes | Per-page padding fixes |
| `<CaptureCard>` plus a FAB slot | Per-page "new item" affordances |

`<DataView>` is the one worth designing carefully, because it either absorbs the four existing
toggles cleanly or it does not earn its place. Do it after the four existing pages are working,
not before, so the abstraction is drawn from real cases.

## Sequencing

Ordered so that each phase is shippable and the phase that changes usability most comes first.

**Phase 1 - Capture (D9, D10).** The capture screen, the FAB, the `needs-triage` tag, and the
Triaged button that clears it. First because it is the highest value for the least risk: it
touches no existing layout, needs no backend change, and it is the thing a phone is actually
good for. It is also the only phase here that delivers something desktop users notice, since the
triage queue is their inbox.

**Phase 2 - Make the board and planning movable at all.** The "Move to..." action (D6, first
half). No layout work. This is the phase that turns a read-only app into a working one.

**Phase 3 - The shell and the frame.** Top bar overflow, page padding, safe areas, touch target
minimums, `useIsPhone`. Small, low-risk, and improves every screen at once.

**Phase 4 - Dialogs.** `ResponsiveDialog` plus the routing change that sends phones to
`CardDetailPage` instead of the editor modal.

**Phase 5 - Tables to cards.** The four pages that already have a toggle, then `SearchPage` and
`TestRunPage`. Extract `<DataView>` here if the shapes agree.

**Phase 6 - The board and planning layouts.** Scroll-snap board columns with a position
indicator, and the single-panel planning page from D9.

**Phase 7 - Pointer dragging.** The `BucketShell` / `BoardPage` / `DropSlot` migration. Last
because it is the riskiest and because phase 2 already removed the urgency.

Phases 1 through 6 are each a day or two. Phase 7 is the one that could take a week and regress
desktop, which is the argument for it being last rather than first.

Phases 1 and 2 together are the minimum that makes a phone worth installing: you can get work
in, and you can move it. Everything after that is comfort.

## Testing

Every frontend test in the repo today (145 of them, across 18 files) is **pure logic**. There
is no jsdom, no `@testing-library`, and no component ever gets rendered in a test. That is a
deliberate-looking style and it should shape how this work is verified.

**Do not add a rendering stack just for this.** Instead, extract the decisions into pure
functions next to their test, matching the existing `*Browse.ts` + `*.test.ts` pattern:

- What a capture screen sends for a given project, type and title (phase 1): the defaults, the
  tag, and the fields deliberately left unset. Pure, and it pins D9's "nothing else" rule
  against the drift that adds an estimate field six months from now.
- Whether a card still needs triage (phase 1). One predicate over its tags, and it is what the
  Triaged button and any queue count both read.
- Which columns a card may move to from a given board and lane (phase 2) is a pure function of
  the board, the card and the caller's rights. That is the part with real logic in it, and it is
  testable exactly like `cardSort.ts` is today.
- Which view a page shows for a given width and stored preference (phase 5) is a pure function.
  It is also where the D3 "force, do not default" rule actually lives, so it is worth pinning.

Backend-side, phase 1 needs no new C# at all, which is worth stating because it means the
existing `CardTagsTests` already covers the normalization the tag depends on. The one case worth
adding there is that a tag survives a round trip through create when it is the only tag, since
that is the whole feature.

What that leaves untested is whether things *look* right, which was never going to be a unit
test. Verify those on a real device.

One warning, from section 1.4 of [CodeStandards.md](CodeStandards.md): if anyone adds a
guard that scans files for hardcoded widths or missing breakpoints, **break it on purpose and
watch it fail first.** A scanner that matches nothing passes.

## Open questions

1. **Does HTML5 drag really not fire on the target devices?** Phase 2 assumes yes. Ten seconds
   on the installed PWA settles it, and it should be settled before phase 2 is scheduled rather
   than after.
2. **Is the tablet experience actually fine?** The report is "usable for the most part". If
   "most part" means the board, then tablets have the same drag problem as phones and the
   priority order does not change - but the D1 decision to leave tablets on the desktop layout
   would need revisiting.
3. **Should the capture screen be phone-only?** It is described here as a mobile affordance, but
   "project, type, title, description, into the backlog" is a fast path a lot of desktop users
   would want too, and the desktop alternative today is a 1378-line editor. If it ships for
   every width, the `needs-triage` tag stops meaning "captured on a phone" entirely and starts
   meaning "captured quickly", which is arguably the better concept anyway. Worth deciding
   before phase 1 rather than retrofitting.
4. **Is `needs-triage` the right name, and should it be configurable?** A constant is the right
   call for v1. A project setting is the obvious follow-up if teams want their own word for the
   inbox, and the tag is free-form already, so nothing blocks it later.
5. **Should `orientation` stay `"any"`?** A phone in landscape gets a board that works better
   and a form layout that works worse. Leaving it free is the right default; worth confirming
   nobody wants it locked.
6. **Plugin surfaces.** Plugins render their own pages through the SDK and this spec does not
   reach them. If mobile support is meant to be a property of the whole product rather than of
   core, the SDK needs to export `useIsPhone` and `ResponsiveDialog` so plugins can follow the
   same rules, and [PluginSdk.md](PluginSdk.md) needs a section saying so.

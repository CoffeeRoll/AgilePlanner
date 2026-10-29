# Accessibility

> **Status:** Design - Not built. Six phases, none started. Measured against `dev` at `017a210`
> (2026-10-25).

What it takes for people with a color vision deficiency, low vision, or no mouse to use the
product, and for screen readers to make sense of it.

It started from one observation: with the browser's color-blindness emulation on (DevTools,
Rendering, "Emulate vision deficiencies"), some card types are hard to tell apart. Measuring that
turned up a larger result. **No set of eight colors can keep every card type apart for every kind
of color vision**, so the fix cannot be a better palette alone. And the same inventory found that
the two screens the product is for, the board and the planning page, cannot be used from a
keyboard at all.

## Scope and target

**Target: WCAG 2.2 level AA**, the level most accessibility policies and procurement checklists
ask for. Where a criterion is AAA and still worth doing (reduced motion is one), the spec says so.

In scope:

- **Color vision deficiency (CVD).** About 1 in 12 men and 1 in 200 women of Northern European
  ancestry have one. Red-green (protan and deutan) types are nearly all of it. Blue-yellow (tritan)
  types are rare, well under 1 in 1,000.
- **Low vision:** contrast, text size, zoom, high-contrast modes.
- **Keyboard-only and switch users**, and anyone who cannot drag.
- **Screen reader users.**
- **Motion sensitivity.**

Out of scope here: captions and audio (the product has no media), and the mobile layout, which
[MobileLayout](MobileLayout.md) covers. The two meet at drag and drop. See D8.

## What is actually wrong

Measured against the current tree rather than estimated. The method is at the end of this
document. In short: colors are compared as **Delta E** (distance in OKLab, x100), under normal
vision and under simulated protan, deutan and tritan vision. Two colors closer than **8** under a
simulation, or **15** under normal vision, are treated as confusable.

### 1. Card types cannot be told apart by color

The built-in type colors (from `BuiltInCardTypes` in
[`CardTypeInfo.cs`](../AgilePlanner.DataAccess.PlannerContext/Entities/Planner/CardTypeInfo.cs)):
Task `#5C6BC0`, Bug `#C62828`, Story `#2E7D32`, Feature `#0288D1`, Epic `#7E57C2`, Program Epic
`#5E35B1`, Milestone `#00897B`, Subtask `#78909C`.

Of the 28 pairs, **13 are confusable** for at least one kind of vision:

| Pair | Normal | Protan | Deutan | Tritan | Grayscale |
| --- | ---: | ---: | ---: | ---: | ---: |
| Task / Epic | **6.8** | **3.9** | **0.9** | **7.8** | 0.7 |
| Bug / Story | 28.3 | 11.7 | **4.2** | 31.0 | 1.5 |
| Task / Feature | **8.8** | **7.2** | **4.5** | 8.2 | 4.6 |
| Task / Milestone | 16.9 | 14.3 | 12.8 | **5.1** | 0.9 |
| Task / Story | 24.4 | 22.1 | 20.8 | **5.2** | 3.3 |
| Feature / Epic | 15.1 | 10.7 | **5.2** | 13.7 | 5.3 |
| Feature / Milestone | **13.7** | 13.3 | 13.3 | **5.4** | 3.7 |
| Story / Milestone | **9.4** | 9.8 | 9.1 | **5.7** | 4.2 |
| Milestone / Subtask | **11.0** | **5.8** | **7.5** | 8.4 | 7.3 |
| Feature / Subtask | **12.1** | 9.8 | 12.5 | **6.6** | 3.6 |
| Epic / Program Epic | **10.0** | 8.1 | 9.3 | 10.2 | 9.6 |
| Task / Subtask | **13.8** | 13.6 | 14.5 | 9.6 | 8.2 |
| Task / Program Epic | **12.7** | 11.6 | 10.1 | 12.0 | 10.3 |

Bold marks a value under its threshold. Three findings matter most:

- **Task and Epic are the same color to a deuteranope** (0.9, where the target is 8), and close
  even with normal vision (6.8, where the target is 15). That is the confusion the emulation shows.
- **Bug and Story are the classic red-green pair** (4.2 deutan).
- **In grayscale, nearly every type is the same gray.** Bug, Task, Story, Epic and Milestone sit
  within about 4 of each other. Anyone who cannot see color, and every printout on a mono
  printer, sees one type.

### 2. No palette of eight colors can fix that on its own

The obvious fix is better colors. Three experiments say it cannot be the whole fix:

1. **A carefully validated eight-color chart palette fails.** A palette tuned for neighboring
   series in a chart scores a worst pair of **3.2** (protan) once every pair has to be told apart,
   as it does on a board where any two types can sit side by side.
2. **An exhaustive search over sRGB** for the eight best-separated colors that still carry white
   chip text and stay inside a usable lightness band does reach 10.5 under simulation. It only
   gets there by making every type a red, blue or purple: no green, no teal. It still misses the
   normal-vision floor of 15, at 10.7.
3. **A search that keeps each type in its expected hue family** (a bug is red, a story green, an
   epic purple) does pass: worst pair 9.1 under simulation and 16.9 under normal vision. That
   palette is in D2. It still fails tritan vision (Story and Milestone at 2.6), grayscale,
   forced-colors mode and mono print, because those remove hue altogether.

And custom card types make this open-ended. A project can add types with colors of its own
choosing, so any guarantee made about the built-in eight stops holding the moment a ninth exists.

**So color cannot be the thing that identifies a type.** It can help, and the default palette
should be fixed (D2), but every place a type is shown needs a cue that does not depend on color
(D1).

### 3. Where color is the only cue

| Surface | What color means | Other cue today | Color-only? |
| --- | --- | --- | --- |
| Type chip ([`CardTypeChip.tsx`](../AgilePlanner.WebReact/src/components/CardTypeChip.tsx)) | Type | The type name | No |
| Timeline bars ([`TimelineChart.tsx`](../AgilePlanner.WebReact/src/components/timeline/TimelineChart.tsx)) | Type | None on the bar | **Yes** |
| Timeline done state | Done (green `#66996b`, faded) | None | **Yes**. Within 7.0 to 9.1 of Milestone and Subtask |
| Timeline milestone marker | Milestone, done | Diamond shape for the type | Done is color-only |
| Program dashboard milestone flag | The milestone's color | Flag icon, title | No |
| Epic tags on cards | Which epic | The epic's title | No |
| Board card, flagged | Flagged (amber tint) | Flag icon | No, but the tint is invisible (1.02:1) |
| Board card, blocked | Blocked (red left stripe) | Block icon | No |
| Priority | Severity | Arrow shape | No |
| Status chips (requirements, tests, CI) | Status | The status name | No, but see section 4 |
| Progress bars (10 files) | Progress | The value beside each bar | No, but fill and track measure 2.98:1 |
| Burndown and burnup ([`ReportsPage.tsx`](../AgilePlanner.WebReact/src/pages/ReportsPage.tsx)) | Which line | Legend | Reference lines are `#bdbdbd`, 1.88:1 on white |
| Epic color swatches (card editor) | Which color | None | **Yes**: 18 swatches, unnamed |
| Jenkins stage graph (plugin) | Stage status | Glyph, label, stripe | No. This is the model to copy |

### 4. Text on colored backgrounds

Chip text is chosen by
[`readableText`](../AgilePlanner.WebReact/src/cardColors.ts): dark text when the background's
luma is over 150, white otherwise. That is not the WCAG test, and it picks wrong:

| Type | White text | Dark text | Today | Passes 4.5:1? |
| --- | ---: | ---: | --- | --- |
| Feature `#0288D1` | 3.86 | 4.27 | white | **No, with either** |
| Milestone `#00897B` | 4.32 | 3.82 | white | **No, with either** |
| Subtask `#78909C` | 3.35 | 4.92 | white | Only with dark text, which it does not get |

The others pass with white text.

MUI's own semantic colors have the same problem, so **status chips fail too**. With white text,
MUI's default `warning` (`#ed6c02`) measures 3.11 and `info` (`#0288d1`) 3.86. MUI picks white
text whenever it reaches 3:1 (`contrastThreshold` defaults to 3), which is below AA for text.

### 5. Dark mode

- **The theme ignores the system setting.** [`ThemeModeProvider`](../AgilePlanner.WebReact/src/components/ThemeModeProvider.tsx)
  defaults to light and stores the choice per browser. `prefers-color-scheme` is never read.
- **Type colors are one set for both modes.** On the dark surface (`#121212`), Program Epic
  measures 2.34:1, under the 3:1 a timeline bar or marker needs. The candidate palette in D2 is
  worse on dark (four colors under 3:1), so dark mode needs colors of its own (D4).

### 6. Keyboard

This is the most serious finding, and it has nothing to do with color.

- **A board card and a planning row cannot be opened from the keyboard.** Both are a draggable
  `Paper` or `Box` with an `onClick` and no `tabIndex` or role. Tab moves past them, so a keyboard
  user cannot reach a card from the board or the planning page.
- **35 click targets in all are mouse-only.** They are an element with `onClick` and no role,
  `tabIndex` or keyboard handler:

  | Kind | Count | Examples |
  | --- | ---: | --- |
  | Text filter toggles (`Typography`) | 12 | Epics, Sprints, Requirements, Test plans |
  | Table rows | 9 | Epics, Sprints, Requirements, Search, Test runs |
  | Card tiles (`Paper`) | 8 | The board, the Epics and Sprints grids, project types |
  | Boxes | 4 | Planning rows, the editor's color swatches, timeline rows |
  | Stacks | 2 | |

- **Moving work is drag-only.** The board, the planning page, banner order and partner-app order
  use HTML5 drag; the timeline uses pointer drag. None of them has a keyboard handler. WCAG 2.2
  adds **2.5.7 Dragging Movements (AA)**: anything done by dragging needs a single-pointer
  alternative too. The card editor can change a card's state and sprint, but nothing can reorder
  a card or move it between lanes.
- **Flag and block are right-click only.** The card menu opens on `contextmenu`, and the rows are
  not focusable, so the menu key cannot reach it.
- **Icon buttons are in good shape.** One has no accessible name (the card editor's close
  button). Nine are named only through a wrapping `Tooltip`, which MUI turns into an
  `aria-label`, so that is acceptable.

### 7. Screen readers and page structure

- **Every page has the same title.** Nothing sets `document.title`, so the tab strip, history and
  a screen reader's page announcement cannot tell pages apart (2.4.2 Page Titled).
- **No skip link** past the navigation (2.4.1 Bypass Blocks). There is one `main` and one `nav`
  landmark, which is good.
- **No live regions.** Saves, moves and imports report through Snackbars and Alerts. MUI gives
  those `role="alert"`, which covers errors, but there is no polite channel for "moved to Done"
  (4.1.3 Status Messages).
- **Progress bars have no name.** MUI's determinate `LinearProgress` exposes `role="progressbar"`
  and a value, but none of the ten says what is progressing.
- **The page language is set** (`lang`, from the i18n listener), so that part is done.

### 8. Motion, zoom and forced colors

- **`prefers-reduced-motion` is never read.** MUI transitions, ripples and collapses always
  animate. Respecting it is AAA (2.3.3), cheap, and expected.
- **`forced-colors` (Windows contrast themes) is never considered.** In that mode backgrounds are
  replaced by system colors, so every type chip becomes the same chip. Its name survives;
  anything that relies on its background, such as timeline bars, does not.
- **Some sizes are in px rather than rem.** The timeline sets `fontSize: 12`, so it does not
  follow the user's font-size setting (1.4.4 Resize Text). Zoom still works.

### 9. Nothing checks any of this

No `eslint-plugin-jsx-a11y`, no axe, no contrast or color-vision test. The repository's own guard
tests (`cardColors.test.ts`, `uiLanguage.test.ts`) show the pattern that would hold the line. They
just do not cover accessibility yet.

## Principles

- **P1. Color is never the only cue (WCAG 1.4.1).** Every meaning carried by color has a second
  carrier: an icon or shape, text, or a pattern.
- **P2. Contrast is measured, not chosen.** Text needs 4.5:1 (1.4.3). A bar, marker, focus ring or
  progress fill needs 3:1 against what is next to it (1.4.11). The text color on a colored
  background is whichever passes, never a luma guess.
- **P3. The server stays the one source of a type's colors** ([CardTypes](CardTypes.md),
  "Colors"). A theme or palette is a set of variants the server sends, never a table in the
  client.
- **P4. Good defaults beat settings.** Most people with a color vision deficiency never open a
  settings page. The default palette, icons, contrast and keyboard access must work for them
  without a setting. Preferences exist only where needs genuinely conflict: patterns everywhere,
  a high-contrast theme, motion.
- **P5. Follow the operating system first.** `prefers-color-scheme`, `prefers-reduced-motion`,
  `prefers-contrast` and `forced-colors` decide each preference's "Automatic" value. A setting
  overrides them; it never ignores them.
- **P6. Guarded by tests.** Every rule here that can be computed gets a test, in the style of the
  existing guards, so the next change cannot quietly undo it.

## Design

### D1. Every type gets an icon

This is the primary fix, because it is the one cue that survives every kind of color vision,
grayscale, forced colors and print.

- **Built-in icons**, from the MUI icon set the app already ships:

  | Type | Icon |
  | --- | --- |
  | Task | `TaskAlt` |
  | Bug | `BugReport` |
  | Story | `Bookmark` |
  | Feature | `Star` |
  | Epic | `Bolt` |
  | Program Epic | `Layers` |
  | Milestone | `Flag` |
  | Subtask | `SubdirectoryArrowRight` |

- **Custom types pick from a fixed set** of about 24 icons, keyed by name. A new type defaults to
  its base kind's icon: work item, container or marker.
- **Where they show:**
  - in the type chip, beside the name;
  - on board cards and planning rows, before the ref;
  - at the start of every timeline bar;
  - in search results, archive rows and the quick-add type chips.
- **Server.** `CardTypeInfo` gains `Icon`, and `CardTypeDefinition` gains an `Icon` column for
  custom types (a migration with defaults). `CardDto` and `ProgramTimelineItemDto` gain
  `TypeIcon`. These are additive DTO members, so the contract minor version moves in both version
  files.
- **Client.** One registry maps an icon key to its component. That is the only table the client
  keeps, and it maps a name to a picture, not a type to a meaning. An unknown key falls back to
  the base kind's icon, so a plugin or an older server never renders nothing.

### D2. Re-step the default type palette

The current default fails normal vision for Task and Epic, and fails AA text contrast for Feature
and Milestone, so it needs to change whatever else happens. A candidate, from the
hue-family search in section 2:

| Type | Today | Candidate | Chip text | Text contrast | vs white | vs `#121212` |
| --- | --- | --- | --- | ---: | ---: | ---: |
| Task | `#5C6BC0` | `#7788FF` | dark | 5.30 | 3.11 | 6.02 |
| Bug | `#C62828` | `#990022` | white | 8.83 | 8.83 | 2.12 |
| Story | `#2E7D32` | `#00AA00` | dark | 5.30 | 3.11 | 6.02 |
| Feature | `#0288D1` | `#115588` | white | 7.84 | 7.84 | 2.39 |
| Epic | `#7E57C2` | `#9922BB` | white | 6.36 | 6.36 | 2.94 |
| Program Epic | `#5E35B1` | `#4433FF` | white | 6.64 | 6.64 | 2.82 |
| Milestone | `#00897B` | `#009999` | dark | 4.72 | 3.49 | 5.37 |
| Subtask | `#78909C` | `#886655` | white | 5.15 | 5.15 | 3.64 |

In light mode, across all 28 pairs:

- **Simulated vision:** worst pair 9.1 under protan and deutan (Feature and Epic), against a
  target of 8.
- **Normal vision:** worst pair 16.9 (Bug and Subtask), against a target of 15.
- **Contrast:** every color reaches 3:1 against white, and every chip's text reaches 4.5:1.
- **Still failing:** tritan vision (Story and Milestone at 2.6) and grayscale. D1's icons cover
  both.

Notes on the candidate:

- **It is a starting point, not the final palette.** It comes from a coarse 16-step grid. The
  implementation tunes each value and reruns the same validator, keeping the hue families, so
  the product still reads as itself.
- **It is light mode only.** Four of its colors fall under 3:1 on the dark surface, so dark mode
  gets its own steps from the same hues (D4).
- **Subtask is deliberately low in chroma**, a neutral, and is exempt from the chroma floor.
- **The seeded `CardTypeDefinitions` rows** follow by migration, as the last color change did.
  Epics and milestones with a color of their own keep it.

### D3. Text color by contrast, not luma

- `readableText(hex)` returns whichever of white or near-black gives the higher WCAG contrast.
  A built-in color that reaches 4.5:1 with neither fails the palette test (see Testing). A custom color that
  reaches neither gets a warning in the picker (D4).
- **The MUI theme sets `palette.contrastThreshold: 4.5`**, the AA value MUI's own documentation
  recommends. MUI then gives `warning` dark text (5.30:1). `info` still fails with either text,
  so the theme also darkens it, for example to `#01579B` (7.4:1 with white). That one change
  fixes every status chip in core and in plugins, since they all use the theme's semantic
  colors.

### D4. Themes are color variants the server sends

- **What a user can choose:** Standard (light or dark) and High contrast (light or dark). High
  contrast is for low vision. It uses:
  - surfaces at the extremes;
  - type colors stepped to 4.5:1 against the surface rather than 3:1;
  - 2px outlines on chips, bars and cards;
  - a thicker focus ring;
  - patterns on by default (D5).
- **What the server sends.** `CardTypeInfo` carries one color per variant: standard light,
  standard dark, high-contrast light, high-contrast dark. `CardDto` gains `TypeColors` with those
  four. `TypeColor` stays, holding the standard light value. Changing an existing DTO member's
  type would break plugins built against it, so the variants arrive as a sibling member and the
  contract minor version moves. The client picks the variant for the active theme. It does not
  compute colors.
- **Colors people choose themselves** (an epic's own color, a custom type's color) are entered
  once. The server derives the other variants by keeping the hue and moving lightness and chroma
  into each variant's band until the contrast targets hold. `CardDto` gains `ColorVariants` for
  the card's own color, alongside `Color`.
- **The pickers warn rather than refuse.** Choosing a custom type color within the confusion
  thresholds of a type already in the project names the clash ("looks like Epic to many
  color-blind users") and offers the nearest color that passes. The swatches get names (D8),
  so picking one no longer depends on telling hues apart.
- **A tritan-tuned variant is possible** (the same search, optimized for tritan). It is left out
  unless asked for, because tritan deficiencies are rare and D1 already covers them.

### D5. Patterns, for state rather than type

Textures answer a narrower question than they first appear to.

- **Patterns mark state, not type.** Eight types would need eight patterns that are learnable at
  a glance; nobody learns eight hatchings. A handful of states is a learnable set:

  | State | Pattern | Where |
  | --- | --- | --- |
  | Done | 45-degree hatch, tone on tone | Timeline bars and markers, progress fill at 100% |
  | Over budget or overdue | 135-degree hatch | Progress fill past 100%, overdue timeline bars |
  | Blocked | Crosshatch | Board cards and timeline bars of blocked work |
  | Remaining (charts) | Dashed line | Burndown ideal, burnup scope |

- **Tone on tone.** Each pattern is a darker step of the mark's own color, drawn with a CSS
  `repeating-linear-gradient` (bars and cards) or an SVG `<pattern>` (charts). It works with any
  type or custom color, and needs no image assets.
- **On by setting, not by default** ("Patterns: Automatic / Always / Never"). Automatic turns
  them on when `prefers-contrast: more` or `forced-colors: active` is set, in the high-contrast
  theme, and for print. Always-on texture is visual noise for most readers. The default instead
  relies on D1's icons, the labels already present, and D6's contrast fixes, which together meet
  1.4.1 without patterns.
- **Forced colors needs its own check.** Whether a gradient survives a Windows contrast theme is
  verified in implementation. The icon and the text stay the fallback either way.

### D6. Progress bars and charts

- **Progress bars:**
  - **Contrast.** The track gets a 1px border in `text.secondary`, or the fill a darker step, so
    fill against track measures at least 3:1. It is 2.98:1 today.
  - **Names.** Each bar gets an `aria-label` naming what is measured ("Sprint 14 progress"). The
    value text beside it stays. That text is the real accessible value, and it is already there
    in all ten files.
- **Charts:**
  - **Reference lines** (the ideal line, scope) become dashed and darker, for example `#757575`
    (4.61:1), so they differ from data by dash, not by a faint gray.
  - **Every series has markers**, with a different shape per series.
  - **Each chart gets a "Show as table" toggle.** That is the accessible version of the chart for
    a screen reader (1.1.1), and useful for everyone.

### D7. The timeline

- **Bars:**
  - every bar starts with its type's icon;
  - done bars get a check icon and the done pattern, rather than only turning green;
  - overdue bars keep their red outline and add a warning icon. The caption text already says
    "Overdue".
- **Keyboard:**
  - each bar is focusable, and Enter opens the card;
  - arrow keys move both dates by a day, Shift+arrow moves only the end date, and Home and End
    jump to today;
  - every change is announced through the live region (D9).
- The same key handling serves the planned touch and pointer work in [MobileLayout](MobileLayout.md).

### D8. Keyboard access everywhere

- **Cards and rows are controls.** Board cards, planning rows and grid tiles become focusable
  (`CardActionArea`, or `role="button"` with `tabIndex={0}`):
  - Enter opens the card;
  - the context-menu key and Shift+F10 open the flag and block menu;
  - a visible menu button appears on focus and hover, so the menu is not right-click only.
- **Moving without dragging:**
  - **A "Move to" item** in the card menu: column, lane, sprint, and top or bottom of the list.
  - **Keyboard reordering:** focus a card, Space to pick it up, arrow keys to move, Space to drop,
    Escape to cancel, each step announced. This is the established pattern for accessible
    boards.
  - **One move model for every input.** Keyboard, pointer and touch all drive the same move, so
    it is built once with the drag migration in [MobileLayout](MobileLayout.md), not twice.
- **Lists ordered by drag** (banners, partner apps) gain move up and move down buttons, as the
  Jenkins pipeline editor already has.
- **The other mouse-only targets:**
  - table rows get a real link in their first cell (the row stays clickable for the mouse);
  - text filter toggles become buttons (`ToggleButton`);
  - color swatches become radio buttons named for their hue, through the i18n catalogs.
- **Focus.** A visible ring of at least 3:1, everywhere. `scroll-padding-top` keeps the fixed app
  bar from hiding whatever has focus (2.4.11 Focus Not Obscured).
- **The editor's close button** gets its name.

### D9. Screen readers and structure

- **Page titles.** A `usePageTitle` hook sets `document.title` on every route ("Board - Apollo -
  AgilePlanner"), through the i18n catalogs.
- **A skip link** to `main`, visible on focus.
- **An announcer.** One polite live region the whole app shares, used for moves, saves, imports
  and the keyboard reordering in D8. Plugins reach it through the SDK.
- **Icons and decoration.** Icons that only repeat adjacent text get `aria-hidden`. Icons that
  stand alone, such as the type icon on a timeline bar, get the type name as their label.

### D10. Motion, text size and forced colors

- **Reduced motion.** With `prefers-reduced-motion: reduce`, or the Motion setting set to
  Reduce, the theme sets transition durations to zero and turns off ripples. The timeline stops
  smooth-scrolling.
- **Text size.** Sizes in px move to rem (the timeline's 12px labels are the main case), so the
  user's font-size setting applies. Every page is checked at 200% zoom (1.4.4). Reflow at 320px
  is [MobileLayout](MobileLayout.md)'s.
- **Forced colors.** A `@media (forced-colors: active)` pass:
  - chips, bars and cards get system-color borders, so they keep their outline;
  - icons use `currentColor`, so they stay visible;
  - `forced-color-adjust` is used sparingly, for instance to keep a swatch showing its own color.

## Preferences

| Setting | Values | Automatic means |
| --- | --- | --- |
| Theme | Light, Dark, Automatic | `prefers-color-scheme` |
| Contrast | Standard, High, Automatic | `prefers-contrast: more` or `forced-colors: active` |
| Patterns | Always, Never, Automatic | On in high contrast, forced colors and print |
| Motion | Full, Reduce, Automatic | `prefers-reduced-motion` |

**Per account, not per browser.** An accessibility need belongs to the person, not the device,
so these are `UserSettings` keys beside `locale`. They are set on the profile page next to the
language and follow the user everywhere they sign in. Theme moves the same way, and its default
becomes Automatic rather than light. "Automatic" is a real stored value, so a person who never
touches anything gets what their operating system asks for.

## Plugins

Plugins draw their own UI, so the SDK has to make the accessible path the easy one:

- **Exported from the SDK:** `cardColor`, `readableText` (by contrast), a `TypeIcon` component,
  the pattern helpers, the announcer, and a `useA11yPreferences` hook (theme variant, patterns,
  motion).
- **The theme fixes reach plugins for free:** `contrastThreshold`, the darker `info`, and
  reduced motion. Plugins render inside the host's MUI theme.
- **The Jenkins stage graph is the reference:** glyph, label and stripe, with keyboard-focusable
  nodes. [PluginSdk](PluginSdk.md) gains a short accessibility section pointing at it.
- **The contract moves by a minor version** when the new DTO members and SDK exports land, as any
  additive change does.

## Testing

- **A palette test (server).** It ports the color-vision simulation and OKLab distance to a test
  helper of about 40 lines. Every built-in type, in every variant, must meet these targets:
  - 8 under protan and deutan, and 15 under normal vision, across all pairs;
  - 3:1 against its surface;
  - 4.5:1 for chip text.

  A future color change that brings two types together fails the build.
- **Lint.** `eslint-plugin-jsx-a11y`'s recommended rules, starting as warnings, then errors once
  D8 lands.
  - The plugin only knows DOM elements, so its `components` setting maps MUI's to theirs: `Box`,
    `Paper` and `Stack` to `div`, `Typography` to `p`, `TableRow` to `tr`.
  - With that mapping, `click-events-have-key-events` and the two `*-element-interactions` rules
    flag the kind of target the 35 are.
- **Component checks.** axe, via `vitest-axe`, over the type chip, a board card, the timeline row
  and the editor's header.
- **A guard in the house style.** Every `CardTypeChip`, board card and timeline bar renders a
  type icon: a source scan like `cardColors.test.ts`, or a render test.
- **A manual checklist per release:**
  - the four vision-deficiency emulations in DevTools;
  - a Windows contrast theme;
  - 200% zoom;
  - NVDA, or VoiceOver, on the board, the editor and the timeline;
  - a keyboard-only pass that creates, moves and closes a card.

## Sequencing

Ordered so each phase can be reviewed, deployed and judged on its own, cheapest and widest
first:

1. **Quick wins, no new data.**
   - `readableText` by contrast, the theme's `contrastThreshold` and `info`;
   - progress-bar contrast and names, dashed reference lines;
   - page titles, a skip link, the editor's close label;
   - reduced motion from the media query.

   Small, and it fixes every status chip at once.
2. **Type icons, end to end** (D1). Server field, DTOs, chip, board, planning, timeline, and the
   contract bump.
3. **The palette** (D2, D4).
   - The re-stepped default and its dark steps, sent by the server;
   - the seed migration;
   - the palette test;
   - the custom-color warnings and derived variants.
4. **Keyboard** (D8, D7).
   - Focusable cards and rows, the Move to menu, keyboard reordering, move buttons on ordered
     lists, the timeline's keys;
   - lint moves from warnings to errors.

   Built alongside the MobileLayout drag work.
5. **Preferences and the high-contrast theme** (Preferences, D4, D5).
   - The settings, patterns, and the forced-colors pass.
6. **Screen readers** (D9, D6).
   - The announcer, chart tables, and an audit with a real screen reader.

## Decisions needed

1. **Change the default palette for everyone (recommended), or offer the safe one as a setting?**
   The current default fails normal vision for Task and Epic and fails text contrast for two
   types, so keeping it means keeping those failures for everyone. Changing it is visible to
   every user, which is why it needs a yes.
2. **Patterns by setting (recommended), or always on?** Always on is simplest, but busy. Setting
   driven, with Automatic, follows the operating system.
3. **Preferences per account (recommended), or per browser?** Per account follows the person.
   Theme is per browser today and would move.
4. **WCAG 2.2 AA as the target (recommended)**, with the high-contrast theme aiming at AAA
   contrast (7:1)?
5. **The icon set in D1.** Any icon can change. What matters is that every type has one and no
   two share one.

## Considered and rejected

- **A page-wide color filter ("color-blind mode").** CSS `filter` or an SVG color-matrix
  "daltonizing" the whole page shifts every color for everyone who turns it on, avatars and
  images included. It does nothing for grayscale or forced colors. And it fixes the palette after
  the fact rather than at the source.
- **A palette table in the client.** It would break the rule that the server is the one source
  of a type's colors, which the `cardColors.test.ts` guard enforces. Variants come from the
  server instead (D4).
- **A pattern per type.** Eight or more patterns are not learnable at a glance, and custom types
  make the set open-ended. Patterns mark a few states (D5); icons mark type (D1).
- **Letter badges instead of icons** (T, B, S, F). The letters collide (Feature, and any custom
  type starting with F), and they mean nothing once the type names are translated.
- **One "accessibility mode" switch.** Bundling everything behind one toggle makes people choose
  between needs they do not all share. Most of this spec is defaults; the rest is a few
  independent preferences.

## How the numbers were measured

- **Simulation.** Machado, Oliveira and Fernandes (2009), severity 1.0, applied in linear RGB, for
  protan, deutan and tritan vision. Grayscale is the difference in OKLab lightness alone.
- **Distance.** Euclidean distance in OKLab, x100 (written Delta E above). The adopted
  thresholds:
  - **8** under protan and deutan is the target;
  - **6** is a floor, allowed only with a second cue;
  - **15** under normal vision is the minimum.
- **Pairs.** All 28 pairs, not just neighbors, because any two types can sit side by side on a
  board.
- **Contrast.** The WCAG 2 relative-luminance ratio. Dark chip text is MUI's `rgba(0,0,0,0.87)`
  over white, about `#1F1F1F`. The dark surface is MUI's default `#121212`.
- **The palette searches** in section 2:
  - a farthest-point search over a 16-step sRGB grid (4,096 colors);
  - constrained to OKLCH lightness 0.43 to 0.77 and chroma 0.10 or more;
  - constrained to 3:1 against white and 4.5:1 for chip text;
  - the hue-family variant limits each type to a hue window and scores normal vision against 15
    and simulated vision against 8.
- **The mouse-only and unnamed-button counts** come from a scan of every `.tsx` file outside
  tests:
  - an element with `onClick` and no role, `tabIndex` or keyboard handler;
  - an `IconButton` with no `aria-label` or `title`, and no wrapping `Tooltip`.

  The scan's regular expression missed the two draggable elements (the board card and the
  planning row), found by reading those files, which is why the total is 35, not 33. The
  `jsx-a11y` rules in Testing replace the scan.

# DataView

> **Status:** Design - Not built. A plan, with two questions for the reader (section 7).

One component for the four browse pages, replacing the toggle, the table and the card grid each of
them writes separately.

## Why this has its own spec

`Specs/CodeQualityReview.md` C3 lists the duplication and recommends absorbing it into a
`<DataView>`. `Specs/MobileLayout.md` reaches the same component from the other direction: a phone
needs cards where a desktop shows a table, and a component that owns both is how that stops being a
per-page decision.

The state half is already done - `useListView` owns the mode and its persistence, and the four
local `ViewMode` declarations are gone. What is left is the part MobileLayout warned about:

> `<DataView>` is the one worth designing carefully, because it either absorbs the four existing
> toggles cleanly or it does not earn its place.

That is the question this spec exists to answer, and it cannot be answered by looking at the
toggles. It has to be answered by looking at what surrounds them, because that is where the four
pages disagree.

## What the four pages actually share

`SprintsPage` (435 lines), `EpicsPage` (542), `RequirementsPage` (619), `TestPlansPage` (672).

Identical in all four:

- A filter bar: a search box, two or three `select`s, then a spacer and the view toggle.
- A `chooseSort` / `toggleSort` pair, where choosing a column resets to its natural direction and
  re-choosing the active one flips it.
- A `sortHeader(field, label, align)` helper building a `TableCell` with a `TableSortLabel`.
- Two renderings of the same rows: a `Table` and a grid of `Card`s.
- An empty state, and a distinct "nothing matches your filters" state with a clear-filters action.

That is a real abstraction, and it is about 150 lines per page.

## Where they diverge

This is the part that decides the design.

| | Sprints | Epics | Requirements | Test plans |
| --- | --- | --- | --- | --- |
| Health strip above the filters | Yes, 4 counts, each a filter | Yes, 4 counts | No | Two counts, not clickable |
| Progress bars in rows | Yes | Yes | No | No |
| A measure toggle (points/items) | Yes | Yes | No | No |
| Row click | Navigates | Navigates | Navigates | Navigates |
| Per-row overflow menu | No | No | Yes | Yes |
| Tabs above everything | No | No | No | Yes (Plans / Step sets) |

So the four pages share their middle and disagree about their top and their row actions. A
component that tried to own the health strip would need to express "four clickable counts that set
filters" for two pages and "two static counts" for a third, which is a prop that means something
different per caller - the shape of an abstraction that has been pushed one level too far.

## The proposal

`<DataView>` owns **the filter bar, the toggle, the two renderings and the empty states**. It does
not own the health strip, the tabs, or anything above the filter bar.

```tsx
<DataView
  page="sprints"                         // the useListView key
  rows={shown}
  total={sprints.length}                 // to tell "empty" from "filtered to nothing"
  columns={columns}                      // see below
  filters={<>…selects…</>}               // the page's own controls, rendered into the bar
  search={{ value: search, onChange: setSearch, placeholder: "Search sprints…" }}
  onClear={clearFilters}
  onRowClick={(s) => open(s.id)}
  renderCard={(s) => <SprintCard sprint={s} />}
  empty="No sprints yet - create one on the planning page."
/>
```

A column is one definition used by both renderings:

```ts
interface DataColumn<T> {
  key: string;
  label: string;
  align?: "left" | "right";
  sortable?: boolean;
  /** Table cell content. */
  cell: (row: T) => ReactNode;
}
```

### Why `renderCard` is a callback and `cell` is not

The card is each page's own composition - a sprint card shows a progress bar and a date range, a
test plan card shows a last-run chip - and trying to derive it from column definitions produces a
card that looks like a table row turned sideways. That is the failure mode of every "responsive
table" component: the small layout is generated rather than designed, and it shows.

The table, by contrast, genuinely is a column list. Keeping the two asymmetric is the honest
answer even though it looks inconsistent in the props.

### Sorting stays with the page

`DataView` reports which column was clicked; the page owns `sort`, `descending` and the actual
comparator, as it does today through the `browse` modules. Those modules are pure and individually
tested and should stay that way - pulling sorting into a rendering component would put logic behind
a component boundary where it cannot be unit tested, which is the pattern this codebase has
deliberately avoided (`Specs/CodeStandards.md` on logic-only tests).

`ascendingOn` / `descendingOn` from `browse.ts` already give the direction convention a home, so
`DataView` only needs to call back.

## What it removes

| | Now | After |
| --- | ---: | ---: |
| Filter bar markup | 4 copies | 1 |
| `sortHeader` helper | 4 copies | 1 |
| Table + card grid | 4 copies each | 1 each |
| Empty / filtered-empty states | 4 copies | 1 |

Roughly 150 lines per page, and - more usefully - one place to change when the filter bar needs to
wrap differently on a phone, which is what `Specs/MobileLayout.md` phase 5 needs.

## Sequencing

Both specs agree this comes after the pages work, not before. Concretely:

1. Extract `<DataView>` from `SprintsPage` alone, changing nothing visible.
2. Move `EpicsPage` onto it. This is the one that proves the abstraction, because epics have the
   progress bars and the measure toggle - if `DataView` survives epics without gaining a prop that
   only epics use, it is real.
3. Then `RequirementsPage` and `TestPlansPage`, which add the per-row overflow menu.
4. Only then the phone rendering from `Specs/MobileLayout.md`, in one place rather than four.

If step 2 needs a page-specific prop, stop: the component has found its limit at two callers, and
two callers do not justify it.

## 7. Questions for the reader

**1. Should the health strips be part of this?** They are the largest remaining duplication after
the filter bar - two pages implement clickable count chips that set filters, and the mechanism is
identical even though the counts are not. A `<HealthStrip counts={[…]} onSelect={…} />` is a
plausible second component. My inclination is to leave it out of `DataView` and decide separately
once the strip exists in two places that genuinely match; folding it in would make `DataView`'s
props conditional on which page is using it.

**2. Does `SearchPage` and `TestRunPage` count as in scope?** `Specs/MobileLayout.md` phase 5 lists
them alongside the four. They have tables but no view toggle, so they would be adopting a component
for its table and empty states only. That is fine, but it changes `DataView`'s shape: the toggle
becomes optional, and an optional toggle means `useListView` becomes optional too. Worth deciding
before the extraction rather than after two callers have shipped.

## Related

- `Specs/CodeQualityReview.md` C3 - the duplication, and the state half already done
- `Specs/MobileLayout.md` - phase 5, and why the phone rendering wants this component
- `Specs/CodeStandards.md` - why sorting stays in pure modules rather than components

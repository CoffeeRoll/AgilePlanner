# Installed plugins: a layout that survives growth

## Status

Design. Nothing here is implemented.

## The problem

The Plugins tab under System settings renders every installed plugin as a full-width card carrying
its enable switch, provider chips, capability approvals and settings. That is fine at six. It is the
wrong shape well before thirty, and thirty is not a lot for a system whose whole premise is that
features arrive as plugins.

What breaks, in the order it breaks:

- **Nothing is findable.** There is no search and no filter, so finding one plugin is scrolling.
- **Every plugin is equally loud.** A plugin that is healthy, enabled and untouched for a year takes
  the same vertical space as one that failed to load this morning.
- **The page has no summary.** The questions an administrator actually arrives with - is anything
  broken, is anything waiting on me, what did I approve - cannot be answered without reading
  everything.
- **Capabilities are expanded inline**, so the page is mostly permission detail for plugins nobody
  is currently thinking about.

The install browser already solved the same problem: it has search, filters and a summary line. This
tab did not get that treatment because it started as the only plugin surface and grew into one of
two.

## What this tab is for

Worth stating, because it decides everything below. **Browsing and installing is a different task
and already has its own page.** This tab answers three questions about what is already here:

1. Is anything wrong?
2. Is anything waiting for me?
3. What is this plugin allowed to do, and can I change it?

The first two are glanceable and belong at the top. The third is per-plugin detail and belongs
behind a click.

## Proposed layout

### 1. A status line, above everything

One row, always present, stating counts: how many plugins are loaded, how many are disabled, how
many are awaiting a restart, and how many failed to load. Each count is a filter when non-zero.

This is the part that scales best: at three plugins it is mildly useful, at fifty it is the only
part anyone reads first. Anything at zero says nothing rather than showing a zero, so a healthy
system reads as "12 plugins, all loaded" rather than four counters.

### 2. Search and filter

Matching the install browser so the two feel like one product: a search box over name and provider
key, plus filters for **All / Enabled / Disabled / Needs attention**.

"Needs attention" is the useful one and means: failed to load, awaiting restart, or has a required
setting with no value. It is the answer to "is anything waiting on me" and should be reachable in
one click from the status line.

### 3. One row per plugin, not one card

A dense row: name, provider chips, state, and a chevron. Capability approvals and settings move
into an expansion, closed by default.

The state must be a single unambiguous word - **Loaded**, **Disabled**, **Needs restart**,
**Failed** - not a combination the reader assembles from a switch position and the absence of a
chip. A plugin that is enabled but failed to load is currently indistinguishable at a glance from
one that is working, which is the most consequential thing this layout gets wrong today.

### 4. Sort so that the interesting things are first

Default order: **Failed**, then **Needs restart**, then everything else alphabetically. Sorting
purely alphabetically means a broken plugin hides at position 30 exactly when it matters.

This is a display choice with no state behind it, so it costs nothing and can change freely.

## Deliberately not doing

- **Grouping by publisher or category.** Both need a taxonomy nobody has asked for, and a flat list
  with good search beats a tree of one-item groups.
- **Bulk enable/disable.** Disabling is per-plugin and consequential, and "Update all" earned its
  place because updating is routine in a way that disabling is not.
- **Paging.** Search and filter solve this at any realistic count. A hundred rows is a scroll; a
  hundred rows behind pagination is a hunt.
- **Merging this tab with the browser.** They answer different questions and were split apart
  deliberately.

## Notes for implementation

- The states already exist server-side: `pendingRestart` distinguishes awaiting-restart from
  failed-to-load, and the loaded set comes from `PluginCatalog`. **A plugin that is on disk and not
  loaded is not necessarily broken** - it may simply be awaiting a restart - and the UI must keep
  those apart, because one needs an action and the other needs patience.
- "Has a required setting with no value" is not currently computed anywhere. It needs the settings
  schema and the resolved values, both of which exist; the join does not.
- Reuse the search and filter components from the install browser rather than writing a second set
  that drifts.

## Open questions

1. **Does the row need the version?** It is the first thing to want when something misbehaves, and
   the last thing anyone reads when nothing does. Suggest yes, quietly, at the end of the row.
2. **Should a failed plugin show its load error inline?** It is the single most useful thing on the
   page when it applies, and it is a stack trace. Suggest a short reason with the detail in the
   expansion.
3. **Where does uninstall live?** It is on the browser today. Having it in two places is a hazard;
   having it only where you do not happen to be is an annoyance.

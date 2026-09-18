# Installed plugins: a layout that survives growth

> **Status:** Design - Not built. A proposed layout for the installed-plugins screen.

> **Historical note.** Mattermost was removed from the product in August 2026. It is still named below;
> those mentions are history, not current state. The five bundled plugins are Gitea,
> Jenkins, Wiki.js, Planning poker and Triage.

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

"Needs attention" is the useful one and means: failed to load, awaiting restart, has a required
setting with no value, **or is asking for a capability that has not been granted**. It is the answer
to "is anything waiting on me" and should be reachable in one click from the status line.

That last case is why capabilities cannot be purely decorative here. The install screen shows what a
plugin ASKS for; this tab shows what it actually HAS, and the two diverge by design:

- Irreversible capabilities are withheld even after an install is approved, until an administrator
  grants them explicitly (`An_unreviewed_plugin_is_still_refused_the_irreversible_ones`).
- An update that asks for MORE has the new capability denied and the rest kept, until someone says
  yes (`Asking_for_more_denies_the_new_one_and_keeps_the_rest`).

So there is a real decision that exists only on this page. Moving capability detail into the
expansion is right, but the ROW has to say that a decision is pending, or a plugin quietly runs with
less than it needs and nothing visible says so.

### 3. One row per plugin, not one card

A dense row of FIXED height: name, provider chips, state, version, and a chevron. Capability
approvals and settings move into an expansion, closed by default.

Fixed height is the point rather than a detail. Rows that size themselves to their contents make a
list look cluttered however good each row is, and that is most of why this tab reads as busy at six
plugins. It also forces the useful decision: if the row cannot grow, the capability list cannot live
on it, which is what gets the permission detail out of the way of the scan. See "Fixed-height rows"
below for what truncates and what does not.

The state must be a single unambiguous word - **Loaded**, **Disabled**, **Needs restart**,
**Failed**, **Needs approval** - not a combination the reader assembles from a switch position and the absence of a
chip. A plugin that is enabled but failed to load is currently indistinguishable at a glance from
one that is working, which is the most consequential thing this layout gets wrong today.

### 4. Sort so that the interesting things are first

Default order: **Failed**, then **Needs restart**, then everything else alphabetically. Sorting
purely alphabetically means a broken plugin hides at position 30 exactly when it matters.

This is a display choice with no state behind it, so it costs nothing and can change freely.

---

## Fixed-height rows

**Every collapsed row is the same height, always.** A list where each item is a different size reads
as clutter no matter how good the individual item is, and it is the main reason the current tab
looks busy at six plugins.

That means the row cannot grow to fit its contents, so each part has a rule for what happens when
there is too much:

| Part | Rule when it does not fit |
|---|---|
| Name | Truncate with an ellipsis; full name in a tooltip and in the expansion |
| Provider chips | Show the first two, then `+3` as a chip; all of them in the expansion |
| State | Never truncates - it is one word from a fixed set, and it is the reason to scan the list |
| Version | Never truncates; it is short by construction |

Suggested height is one row of content plus padding - around 48px - the same rhythm as the install
browser's rows, so the two pages feel like one product.

**The expansion is exempt.** It grows to fit, because that is where someone has deliberately gone to
read detail. Only the collapsed state is fixed, and only one row expands at a time, so the page
never becomes a wall of open panels.

## Wireframes

### Collapsed list - the normal case

```
+---------------------------------------------------------------------------+
| Plugins                                                                    |
| Dynamically loaded integrations. Disabling one takes effect immediately.   |
|                                                                            |
| [ Browse plugins ]                                                         |
|                                                                            |
| 12 plugins - 10 loaded, 1 disabled, 1 needs restart                        |
|                                                                            |
| [ Search plugins............ ]   ( All )( Enabled )( Disabled )( Needs.. ) |
+---------------------------------------------------------------------------+
| Jenkins            [jenkins]            Needs restart   2.0.0        v     |
| Gitea              [gitea]              Loaded          2.0.0        v     |
| Mattermost         [mattermost]         Loaded          2.0.0        v     |
| Planning Poker     [poker]              Loaded          2.0.0        v     |
| Triage             -                    Loaded          2.0.0        v     |
| Wiki.js            [wikijs] [wiki]      Disabled        2.0.0        v     |
+---------------------------------------------------------------------------+
```

Every row is the same height. The state column is the one you scan, so it sits in a fixed position
rather than trailing the content.

### One row expanded

```
| Gitea              [gitea]              Loaded          2.0.0        ^     |
|   +---------------------------------------------------------------------+ |
|   | Enabled  [ ON ]                                     [ Uninstall ]   | |
|   |                                                                     | |
|   | Permissions                                                         | |
|   |   Write to the resource graph                       [ Approved ]    | |
|   |   Links the branch it created back to the task it came from.        | |
|   |                                                                     | |
|   | Settings                                                            | |
|   |   Base URL          https://gitea.example.com                       | |
|   |   API token         ........ (set)                                  | |
|   |   Default org       (not set)                                       | |
|   |                                                     [ Edit ]        | |
|   +---------------------------------------------------------------------+ |
```

Capabilities and settings live here rather than on the row, which is what makes a fixed height
possible at all.

### Something is wrong

```
| 12 plugins - 10 loaded, 1 failed, 1 needs restart                          |
|                                                     [ 1 needs attention ]  |
+---------------------------------------------------------------------------+
| Jenkins            [jenkins]            Failed          2.0.0        v     |
|   Could not load: a type it needs is missing from this host's contract.    |
| Gitea              [gitea]              Loaded          2.0.0        v     |
```

Failed sorts first. The reason is one plain sentence on the row; the exception and its stack live in
the expansion, because a stack trace on a list makes the list unreadable and helps nobody scanning
it.

Note this is the case the current layout cannot express at all: an enabled plugin that failed to
load looks exactly like a working one.

### Nothing installed

```
+---------------------------------------------------------------------------+
| No plugins are installed yet.                                              |
| Plugins add integrations and features - browse a catalog to install one.   |
|                                                                            |
| [ Browse plugins ]                                                         |
+---------------------------------------------------------------------------+
```

Distinct from "the list is filtered to nothing", which keeps the search box and says so.

### Filtered to nothing

```
| [ Search: mattermos....... ]   ( All )( Enabled )( Disabled )( Needs.. )   |
+---------------------------------------------------------------------------+
| No installed plugins match. 12 installed in total.                         |
+---------------------------------------------------------------------------+
```

The fix is to change the search, not the configuration, so the message says which situation it is.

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

1. ~~Does the row need the version?~~ **Yes** - the wireframes include it. It is the first thing
   anyone wants when a plugin misbehaves, it is short enough to never truncate, and a fixed-height
   row has space for it precisely because the capabilities moved off.
2. **Should a failed plugin show its load error inline?** It is the single most useful thing on the
   page when it applies, and it is a stack trace. Suggest a short reason with the detail in the
   expansion.
3. **Where does uninstall live?** It is on the browser today. Having it in two places is a hazard;
   having it only where you do not happen to be is an annoyance.
4. **What is the fixed height on a narrow screen?** The row assumes name, chips, state and version
   fit side by side. Below some width they cannot, and the choice is between wrapping - which gives
   up the fixed height - and dropping the chips, which are the least load-bearing part. Suggest
   dropping chips first and keeping the height, since the state column is the reason to scan.

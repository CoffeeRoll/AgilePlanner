import { useState } from "react";
import { prefKeys } from "../prefs";
import { readPref, writePref } from "../storage";

/** Cards or a table, the two ways every browse page can show its list. */
export type ViewMode = "cards" | "table";

/**
 * The list/grid toggle, remembered per page.
 *
 * `SprintsPage`, `EpicsPage`, `RequirementsPage` and `TestPlansPage` each declared their own
 * `ViewMode`, their own state, and their own unguarded `localStorage` pair, character for
 * character (Specs/CodeQualityReview.md C3, D1). Four copies of six lines is not expensive to
 * maintain, but it was four separate places for the storage bug to live, and the copy that got
 * fixed would not have been the copy that broke.
 *
 * This is deliberately only the state. The visual toggle is still each page's own, because the
 * pages do not yet agree on what sits beside it; `<DataView>` in Specs/QuickAdd.md is where that
 * gets settled.
 */
export function useListView(page: Parameters<typeof prefKeys.listView>[0]) {
  const key = prefKeys.listView(page);

  // Anything other than "table" reads as "cards", so an absent key, a blocked store and a value
  // left over from an older build all land on the default rather than on undefined.
  const [view, setView] = useState<ViewMode>(() => (readPref(key) === "table" ? "table" : "cards"));

  const setViewMode = (next: ViewMode) => {
    setView(next);
    writePref(key, next);
  };

  return { view, setViewMode };
}

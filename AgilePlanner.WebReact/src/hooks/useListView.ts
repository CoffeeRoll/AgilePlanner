import { useState } from "react";
import { prefKeys } from "../prefs";
import { readPref, writePref } from "../storage";
import { useIsPhone } from "./useIsPhone";

/** Cards or a table, the two ways every browse page can show its list. */
export type ViewMode = "cards" | "table";

/**
 * The view a browse page shows. A phone always gets cards, whatever is stored
 * (Specs/MobileLayout.md D3): a table several hundred pixels wide never fits a phone, and a
 * stored choice is only a desktop's. Anything else shows what was chosen.
 */
export const shownView = (isPhone: boolean, chosen: ViewMode): ViewMode => (isPhone ? "cards" : chosen);

/**
 * The view a stored preference asks for. A browse page opens as a table unless someone chose
 * cards (Specs/SprintAndContainerPages.md S1): a table shows more rows to the screen, and it is
 * the view a desktop is most often asked to scan. So an absent key, a blocked store and a value
 * left over from an older build all land on the table rather than on undefined.
 */
export const storedView = (stored: string | null): ViewMode => (stored === "cards" ? "cards" : "table");

/**
 * The list/grid toggle, remembered per page.
 *
 * Shared by `SprintsPage`, `ContainersPage`, `RequirementsPage` and `TestPlansPage`
 * (Specs/CodeQualityReview.md C3, D1). Four copies of six lines is not expensive to maintain, but
 * it is four separate places for a storage bug to live, and the copy that gets fixed need not be
 * the copy that broke.
 *
 * On a phone `view` is always "cards" and `choosable` is false, so the page hides its toggle
 * (Specs/MobileLayout.md D3: forced, not defaulted). The stored choice is left alone, so a desktop
 * still opens the way it was left.
 *
 * This is deliberately only the state. The visual toggle is still each page's own, because the
 * pages do not yet agree on what sits beside it; `<DataView>` in Specs/DataView.md is where that
 * gets settled.
 *
 * `phoneChoosable` is for a page whose "table" a phone can show: the Containers page's outline,
 * drawn on a phone as an indented list (Specs/SprintAndContainerPages.md S6). A phone then gets
 * the toggle too. It starts on cards, as D3 has it, and its choice is kept apart from the
 * desktop's, so neither moves the other.
 */
export function useListView(page: Parameters<typeof prefKeys.listView>[0], { phoneChoosable = false } = {}) {
  const key = prefKeys.listView(page);
  const phoneKey = prefKeys.listViewPhone(page);
  const isPhone = useIsPhone();

  const [chosen, setChosen] = useState<ViewMode>(() => storedView(readPref(key)));
  const [phoneChosen, setPhoneChosen] = useState<ViewMode>(() => (readPref(phoneKey) === "table" ? "table" : "cards"));

  const setViewMode = (next: ViewMode) => {
    if (isPhone) {
      setPhoneChosen(next);
      writePref(phoneKey, next);
    } else {
      setChosen(next);
      writePref(key, next);
    }
  };

  const view = isPhone && phoneChoosable ? phoneChosen : shownView(isPhone, chosen);
  return { view, setViewMode, choosable: !isPhone || phoneChoosable };
}

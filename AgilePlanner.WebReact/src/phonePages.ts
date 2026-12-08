/**
 * The pages phones do not get (Specs/MobileLayout.md D12): the timelines, the dependency page,
 * settings and the archive, and any page a plugin marks the same way. Each is planning or admin
 * work that needs a desk's screen, and offering a cramped version of it costs more in testing than
 * it gives. Below `sm` such a page leaves the menus, and its address shows a note instead of the
 * page. A browser's "desktop site" makes the viewport wide enough to bring them back.
 */

/**
 * Whether phones get the dependency graph, the one switch for all of it. Off, as D12 decided: on a
 * phone the menu entry, the planning page's shortcuts and problem counts, the "Show dependencies"
 * buttons on a sprint's and a container's page and the card's "Show in graph" are all left out
 * (`DependencyGraphGate`), and the page's address shows the note. On, every one of them comes back,
 * with the desktop page as it is.
 */
export const DEPENDENCY_GRAPH_ON_PHONES = false;

/** A menu entry or a route that may be left off a phone. */
export interface PhoneHideable {
  /** Left off a phone. Absent means shown on every screen. */
  hideOnPhone?: boolean;
}

/** The entries a screen shows: every one on a desktop, and those not hidden from it on a phone. */
export function shownOn<T extends PhoneHideable>(items: readonly T[], isPhone: boolean): T[] {
  return isPhone ? items.filter((item) => !item.hideOnPhone) : [...items];
}

/**
 * Where opening a program lands. A program has no planning page, so its timeline is its home on a
 * desktop; a phone, which does not get the timeline, lands on the program's dashboard.
 */
export function programHome(programId: number, isPhone: boolean): string {
  return `/projects/${programId}/${isPhone ? "dashboard" : "timeline"}`;
}

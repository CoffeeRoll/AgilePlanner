/**
 * The pages phones do not get (Specs/MobileLayout.md D12): the timelines, the dependency page,
 * settings and the archive, and any page a plugin marks the same way. Each is planning or admin
 * work that needs a desk's screen, and offering a cramped version of it costs more in testing than
 * it gives. Below `sm` such a page leaves the menus, and its address shows a note instead of the
 * page. A browser's "desktop site" makes the viewport wide enough to bring them back.
 */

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

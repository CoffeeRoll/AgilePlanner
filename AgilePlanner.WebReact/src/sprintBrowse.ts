import { SprintStatus, type SprintDto } from "./types";
import { ascendingOn } from "./browse";
import { daysBetween, parseDay } from "./components/timeline/dates";
import { i18n } from "./i18n";

/** Filter and sort for the sprints browse hub. Pure, so it can be tested without a component. */

export type SprintStatusFilter = "live" | "any" | "active" | "planned" | "completed";
export type SprintSortKey = "start" | "end" | "name" | "progress" | "items";

/** Text ascends; dates and amounts descend - most recent and biggest first. */
export const defaultDescending = ascendingOn<SprintSortKey>(["name"]);

export interface SprintBrowseOptions {
  search: string;
  status: SprintStatusFilter;
  sort: SprintSortKey;
  descending: boolean;
  /** Restrict to sprints ending in the current month - the "what's about to land" quick filter. */
  endingThisMonth?: boolean;
}

export const isCompleted = (s: SprintDto) => s.status === SprintStatus.Completed;

/**
 * The default view. Completed sprints are history: a project running fortnightly sprints has 26 a
 * year and they only ever accumulate, so showing them by default buries the two or three that are
 * live. They stay one click (or one direct link) away.
 */
export const matchesStatus = (s: SprintDto, filter: SprintStatusFilter): boolean => {
  switch (filter) {
    case "any":
      return true;
    case "active":
      return s.isActive;
    case "planned":
      return !s.isActive && !isCompleted(s);
    case "completed":
      return isCompleted(s);
    default:
      return !isCompleted(s);
  }
};

/**
 * Progress as a fraction 0-1.
 *
 * `committedPoints || totalPoints` is the same rule `reports.ts` applies - a completed sprint
 * reports the scope it captured, and `||` rather than `??` so a sprint that captured 0 falls back to
 * the live sum instead of reading as an empty sprint. Deliberately ONE implementation: the server
 * sends raw sums and the policy lives here.
 */
export const sprintProgress = (s: SprintDto, measure: "points" | "tasks"): number => {
  const total = measure === "tasks" ? s.itemCount : s.committedPoints || s.totalPoints;
  if (total <= 0) return 0;
  const done = measure === "tasks" ? s.doneItemCount : s.donePoints;
  return Math.min(1, done / total);
};

/** The two numbers behind the bar, as shown ("22/34 pts"). */
export const sprintAmounts = (s: SprintDto, measure: "points" | "tasks") => ({
  done: measure === "tasks" ? s.doneItemCount : s.donePoints,
  total: measure === "tasks" ? s.itemCount : s.committedPoints || s.totalPoints,
  unit: measure === "tasks" ? "tasks" : "pts",
});

export const endsInMonth = (s: SprintDto, today = new Date()): boolean => {
  if (!s.endDate) return false;
  const end = parseDay(s.endDate);
  return end.getFullYear() === today.getFullYear() && end.getMonth() === today.getMonth();
};

/** "3 days left", "ends today" or "2 days overdue", counted in calendar days so it turns over at local midnight. */
export function daysLeftLabel(endDate?: string | null, today = new Date()): string | null {
  if (!endDate) return null;
  const days = daysBetween(today, parseDay(endDate));
  if (days > 0) return i18n.t("sprints.daysLeft", { count: days });
  if (days === 0) return i18n.t("sprints.endsToday");
  return i18n.t("sprints.overdue", { count: -days });
}

/**
 * Sort is one ascending comparator per column, flipped by the flag, with a stable tiebreak on id.
 *
 * **Sprints missing the sort's date always sort last**, in both directions. The page this replaces
 * ranked only the three status buckets and let the API's order decide the rest, so dateless sprints
 * landed wherever the database felt like - order that looks deliberate and isn't.
 */
export function filterSortSprints(sprints: SprintDto[], o: SprintBrowseOptions): SprintDto[] {
  const q = o.search.trim().toLowerCase();

  const matches = (s: SprintDto) => {
    if (q && !`${s.name} ${s.goal ?? ""}`.toLowerCase().includes(q)) return false;
    if (!matchesStatus(s, o.status)) return false;
    if (o.endingThisMonth && !endsInMonth(s)) return false;
    return true;
  };

  const time = (iso?: string | null) => (iso ? Date.parse(iso) : null);

  const asc = (a: SprintDto, b: SprintDto): number => {
    switch (o.sort) {
      case "name":
        return a.name.localeCompare(b.name);
      case "items":
        return a.itemCount - b.itemCount;
      case "progress":
        return sprintProgress(a, "points") - sprintProgress(b, "points");
      case "end":
        return compareDates(time(a.endDate), time(b.endDate), o.descending);
      default:
        return compareDates(time(a.startDate), time(b.startDate), o.descending);
    }
  };

  return sprints.filter(matches).sort((a, b) => (o.descending ? -asc(a, b) : asc(a, b)) || a.id - b.id);
}

/**
 * Compares two possibly-missing dates so that MISSING always ends up last once the caller's
 * descending flag has been applied. The flag has to come in because the comparator's result is
 * negated afterwards - pushing nulls "high" would put them first as soon as the sort flips.
 */
function compareDates(a: number | null, b: number | null, willBeNegated: boolean): number {
  if (a === null && b === null) return 0;
  const lastward = willBeNegated ? -1 : 1;
  if (a === null) return lastward;
  if (b === null) return -lastward;
  return a - b;
}

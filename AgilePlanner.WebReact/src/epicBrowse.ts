import type { CardDto } from "./types";
import { cardRef } from "./labels";
import { isOverdueOn } from "./overdue";
import { ascendingOn } from "./browse";

/** Filter and sort for the epics browse hub. Pure, so it can be tested without a component. */

export type EpicStatusFilter = "open" | "any" | string;
export type EpicContentsFilter = "any" | "work" | "empty";
export type EpicSortKey = "due" | "ref" | "title" | "progress" | "items" | "updated";

/** Text ascends; dates and amounts descend. */
// "due" ascends: the soonest deadline is the interesting end of that column.
export const defaultDescending = ascendingOn<EpicSortKey>(["ref", "title", "due"]);

export interface EpicBrowseOptions {
  search: string;
  /** "open" (default) - "any" - a specific workflow state name. */
  status: EpicStatusFilter;
  contents: EpicContentsFilter;
  sort: EpicSortKey;
  descending: boolean;
  /** The "overdue" quick filter from the health strip. */
  overdueOnly?: boolean;
  /** One level of the hierarchy, by rank, or every level. */
  level?: number | "any";
}

/** An epic is closed when it has a completion timestamp - the same signal the board and timeline
 * use, rather than string-matching a state name that a project may have renamed. */
export const isClosed = (e: CardDto) => e.completedAt != null;

export const epicProgress = (e: CardDto, measure: "points" | "tasks"): number => {
  const total = measure === "tasks" ? e.itemCount : e.totalPoints;
  if (total <= 0) return 0;
  const done = measure === "tasks" ? e.doneItemCount : e.donePoints;
  return Math.min(1, done / total);
};

export const epicAmounts = (e: CardDto, measure: "points" | "tasks") => ({
  done: measure === "tasks" ? e.doneItemCount : e.donePoints,
  total: measure === "tasks" ? e.itemCount : e.totalPoints,
});

/** Behind schedule, using the app's single definition of "late" (see overdue.ts) with the epic's
 * own roll-up as its progress - an epic whose work is all done is not late, whatever its state. */
export const isEpicOverdue = (e: CardDto, today?: Date): boolean =>
  isOverdueOn(e.dueDate, isClosed(e), { done: e.donePoints, total: e.totalPoints }, today);

const matchesStatus = (e: CardDto, filter: EpicStatusFilter): boolean => {
  if (filter === "any") return true;
  if (filter === "open") return !isClosed(e);
  return e.state === filter;
};

const matchesContents = (e: CardDto, filter: EpicContentsFilter): boolean => {
  switch (filter) {
    case "empty":
      return e.itemCount === 0;
    case "work":
      // Has work still to do - the useful reading of "has open work", not merely "is non-empty".
      return e.itemCount > 0 && e.doneItemCount < e.itemCount;
    default:
      return true;
  }
};

export function filterSortEpics(epics: CardDto[], o: EpicBrowseOptions): CardDto[] {
  const q = o.search.trim().toLowerCase();

  const matches = (e: CardDto) => {
    if (q && !`${cardRef(e)} ${e.title} ${e.description ?? ""}`.toLowerCase().includes(q)) return false;
    if (!matchesStatus(e, o.status)) return false;
    if (!matchesContents(e, o.contents)) return false;
    if (o.overdueOnly && !isEpicOverdue(e)) return false;
    if (o.level != null && o.level !== "any" && e.levelRank !== o.level) return false;
    return true;
  };

  const time = (iso?: string | null) => (iso ? Date.parse(iso) : null);

  const asc = (a: CardDto, b: CardDto): number => {
    switch (o.sort) {
      case "ref":
        return a.number - b.number;
      case "title":
        return a.title.localeCompare(b.title);
      case "progress":
        return epicProgress(a, "points") - epicProgress(b, "points");
      case "items":
        return a.itemCount - b.itemCount;
      case "updated":
        return Date.parse(a.updatedAt) - Date.parse(b.updatedAt);
      default:
        // Undated epics sort LAST in both directions - "no due date" is not "due first".
        return compareDates(time(a.dueDate), time(b.dueDate), o.descending);
    }
  };

  return epics.filter(matches).sort((a, b) => (o.descending ? -asc(a, b) : asc(a, b)) || a.number - b.number);
}

/** See sprintBrowse: the caller's descending flag has to come in, because pushing missing values
 * "high" would put them FIRST as soon as the comparator's result is negated. */
function compareDates(a: number | null, b: number | null, willBeNegated: boolean): number {
  if (a === null && b === null) return 0;
  const lastward = willBeNegated ? -1 : 1;
  if (a === null) return lastward;
  if (b === null) return -lastward;
  return a - b;
}

/**
 * The levels the containers sit on, lowest first: what a level filter offers. One level, or
 * none, needs no filter.
 */
export function containerLevels(epics: CardDto[]): number[] {
  return [...new Set(epics.map((e) => e.levelRank).filter((r): r is number => r != null))].sort((a, b) => a - b);
}

/** The containers directly inside one, in the order the browse page lists them by default. */
export function childContainers(epics: CardDto[], parentId: number): CardDto[] {
  return epics.filter((e) => e.parentId === parentId).sort((a, b) => a.number - b.number);
}

/** Counts for the health strip. Computed from the full set, not the filtered one - the strip is how
 * you get TO a filter, so it has to keep telling the truth once one is applied. */
export function epicHealth(epics: CardDto[]) {
  return {
    total: epics.length,
    open: epics.filter((e) => !isClosed(e)).length,
    overdue: epics.filter((e) => isEpicOverdue(e)).length,
    empty: epics.filter((e) => e.itemCount === 0).length,
  };
}

import type { CardDto } from "./types";
import { cardRef } from "./labels";
import { descendingOn } from "./browse";

/** Filter and sort for the Archive's closed-work and deleted tabs. Pure, so it can be tested. */

export type ArchiveWhen = "any" | "month" | "quarter" | "year";
export type ArchiveSortKey = "when" | "ref" | "title" | "points" | "assignee";

/** Dates and amounts descend - most recent and biggest first; text ascends. */
export const defaultDescending = descendingOn<ArchiveSortKey>(["when", "points"]);

export interface ArchiveBrowseOptions {
  search: string;
  /** Card type id as a string, or "" for any. */
  type: string;
  /** Assignee display name, or "" for anyone. */
  assignee: string;
  when: ArchiveWhen;
  /** Closed tab only: work that never belonged to a sprint - where ad-hoc fixes accumulate. */
  neverInSprint?: boolean;
  sort: ArchiveSortKey;
  descending: boolean;
}

export const emptyArchiveOptions: ArchiveBrowseOptions = {
  search: "",
  type: "",
  assignee: "",
  when: "any",
  sort: "when",
  descending: true,
};

export const isFiltering = (o: ArchiveBrowseOptions) =>
  o.search.trim() !== "" || o.type !== "" || o.assignee !== "" || o.when !== "any" || !!o.neverInSprint;

/** The date this item left the board - deletion if it was deleted, completion otherwise. Both tabs
 * sort and filter on "when did this happen", and which field carries it depends on the tab. */
export const archivedAt = (c: CardDto): string | null => c.deletedAt ?? c.completedAt ?? null;

/** Cutoff for the "when" buckets. Months back from today, at the start of that day. */
function cutoff(when: ArchiveWhen, today = new Date()): number | null {
  const months = when === "month" ? 1 : when === "quarter" ? 3 : when === "year" ? 12 : null;
  if (months === null) return null;
  const d = new Date(today.getFullYear(), today.getMonth() - months, today.getDate());
  return d.getTime();
}

export function filterSortArchive(cards: CardDto[], o: ArchiveBrowseOptions): CardDto[] {
  const q = o.search.trim().toLowerCase();
  const since = cutoff(o.when);

  const matches = (c: CardDto) => {
    if (q && !`${cardRef(c)} ${c.title}`.toLowerCase().includes(q)) return false;
    if (o.type && String(c.type) !== o.type) return false;
    if (o.assignee && c.assignedUserName !== o.assignee) return false;
    if (o.neverInSprint && c.sprintId != null) return false;
    if (since !== null) {
      const at = archivedAt(c);
      // No date means it cannot be shown to fall inside a window. Excluding it is the honest
      // answer - including it would claim a date the row does not have.
      if (at === null || Date.parse(at) < since) return false;
    }
    return true;
  };

  const asc = (a: CardDto, b: CardDto): number => {
    switch (o.sort) {
      case "ref":
        return a.number - b.number;
      case "title":
        return a.title.localeCompare(b.title);
      case "points":
        return (a.storyPoints ?? -1) - (b.storyPoints ?? -1);
      case "assignee":
        // Unassigned last ascending: the absence of an answer, not the first one.
        return (a.assignedUserName ?? "\uffff").localeCompare(b.assignedUserName ?? "\uffff");
      default:
        return compareDates(parse(archivedAt(a)), parse(archivedAt(b)), o.descending);
    }
  };

  return cards.filter(matches).sort((a, b) => (o.descending ? -asc(a, b) : asc(a, b)) || a.number - b.number);
}

const parse = (iso: string | null) => (iso ? Date.parse(iso) : null);

/** Undated rows sort LAST in both directions - the flag has to come in because the comparator's
 * result is negated afterwards, so pushing them "high" would put them first as soon as it flips.
 * Same rule as sprintBrowse and epicBrowse. */
function compareDates(a: number | null, b: number | null, willBeNegated: boolean): number {
  if (a === null && b === null) return 0;
  const lastward = willBeNegated ? -1 : 1;
  if (a === null) return lastward;
  if (b === null) return -lastward;
  return a - b;
}

/** Counts for the health strip, from the FULL set - the strip is how you reach a filter, so it has
 * to keep telling the truth once one is applied. */
export function archiveHealth(cards: CardDto[], today = new Date()) {
  const monthAgo = cutoff("month", today)!;
  return {
    total: cards.length,
    recent: cards.filter((c) => {
      const at = archivedAt(c);
      return at !== null && Date.parse(at) >= monthAgo;
    }).length,
    neverInSprint: cards.filter((c) => c.sprintId == null).length,
  };
}

/** The distinct values present, so a dropdown only offers what can actually return something. */
export function archiveFacets(cards: CardDto[]) {
  const assignees = [...new Set(cards.map((c) => c.assignedUserName).filter((n): n is string => !!n))].sort(
    (a, b) => a.localeCompare(b),
  );
  const types = [...new Map(cards.map((c) => [c.type, c.typeName])).entries()]
    .map(([id, name]) => ({ id, name }))
    .sort((a, b) => a.name.localeCompare(b.name));
  return { assignees, types };
}

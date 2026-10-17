import type { CardDto } from "./types";
import { cardRef } from "./labels";
import { descendingOn } from "./browse";
import { i18n } from "./i18n";

/**
 * Filtering, sorting and grouping for a list of work items.
 *
 * Shared by the sprint detail and the epic detail on purpose: a sprint's contents and an epic's
 * children are the same list of cards asking the same questions ("what's left, and who has it?").
 * Writing it twice is how the two pages drift into different answers.
 */

export type WorkItemSortKey = "order" | "ref" | "title" | "state" | "points" | "assignee";
export type WorkItemGroupKey = "none" | "state" | "assignee" | "sprint" | "epic";

/** Text columns read best ascending; numbers and "most work first" read best descending. */
export const defaultDescending = descendingOn<WorkItemSortKey>(["points"]);

/** The sentinel for "filter to items with nobody assigned" - a real filter value, not "any". */
export const UNASSIGNED = "\u0000unassigned";

export interface WorkItemFilter {
  search: string;
  /** Workflow state name, or "" for any. */
  state: string;
  /** Assignee display name, `UNASSIGNED`, or "" for any. */
  assignee: string;
  /** Card type id as a string, or "" for any. */
  type: string;
  sort: WorkItemSortKey;
  descending: boolean;
}

export const emptyWorkItemFilter: WorkItemFilter = {
  search: "",
  state: "",
  assignee: "",
  type: "",
  sort: "order",
  descending: false,
};

/** True when nothing is being narrowed - lets a caller tell "no items" from "no MATCHES". */
export const isFiltering = (f: WorkItemFilter) =>
  f.search.trim() !== "" || f.state !== "" || f.assignee !== "" || f.type !== "";

export function filterSortWorkItems(cards: CardDto[], f: WorkItemFilter): CardDto[] {
  const q = f.search.trim().toLowerCase();

  const matches = (c: CardDto) => {
    if (q && !`${cardRef(c)} ${c.title}`.toLowerCase().includes(q)) return false;
    if (f.state && c.state !== f.state) return false;
    if (f.type && String(c.type) !== f.type) return false;
    if (f.assignee === UNASSIGNED && c.assignedUserName) return false;
    if (f.assignee && f.assignee !== UNASSIGNED && c.assignedUserName !== f.assignee) return false;
    return true;
  };

  // One ascending comparator per column, flipped by the flag, with a stable tiebreak on the card
  // number so equal rows never shuffle between renders.
  const asc = (a: CardDto, b: CardDto): number => {
    switch (f.sort) {
      case "ref":
        return a.number - b.number;
      case "title":
        return a.title.localeCompare(b.title);
      case "state":
        return a.state.localeCompare(b.state);
      case "points":
        return (a.storyPoints ?? -1) - (b.storyPoints ?? -1);
      case "assignee":
        // Unassigned sorts last ascending - it is the absence of an answer, not the first one.
        return (a.assignedUserName ?? "\uffff").localeCompare(b.assignedUserName ?? "\uffff");
      default:
        return (a.sortOrder ?? Number.MAX_SAFE_INTEGER) - (b.sortOrder ?? Number.MAX_SAFE_INTEGER);
    }
  };

  return cards
    .filter(matches)
    .sort((a, b) => (f.descending ? -asc(a, b) : asc(a, b)) || a.number - b.number);
}

export interface WorkItemGroup {
  key: string;
  label: string;
  items: CardDto[];
}

/**
 * Splits an already-filtered list into labelled groups. Groups keep the list's order, and the
 * "none of these" group is always last - an absent value is not a category that should lead.
 */
export function groupWorkItems(
  cards: CardDto[],
  by: WorkItemGroupKey,
  labels: { sprintName?: (id: number) => string; epicName?: (id: number) => string } = {},
): WorkItemGroup[] {
  if (by === "none") {
    return [{ key: "all", label: "", items: cards }];
  }

  const keyOf = (c: CardDto): { key: string; label: string; missing: boolean } => {
    switch (by) {
      case "state":
        return { key: c.state, label: c.state, missing: false };
      case "assignee":
        return c.assignedUserName
          ? { key: c.assignedUserName, label: c.assignedUserName, missing: false }
          : { key: UNASSIGNED, label: i18n.t("cards.browser.groups.unassigned"), missing: true };
      case "sprint":
        return c.sprintId != null
          ? {
              key: `s${c.sprintId}`,
              label: labels.sprintName?.(c.sprintId) ?? i18n.t("cards.browser.groups.sprintFallback", { id: c.sprintId }),
              missing: false,
            }
          : { key: "backlog", label: i18n.t("cards.browser.groups.backlog"), missing: true };
      default:
        return c.epicId != null
          ? {
              key: `e${c.epicId}`,
              label: labels.epicName?.(c.epicId) ?? i18n.t("cards.browser.groups.epicFallback", { id: c.epicId }),
              missing: false,
            }
          : { key: "noepic", label: i18n.t("cards.browser.groups.noEpic"), missing: true };
    }
  };

  const groups = new Map<string, WorkItemGroup & { missing: boolean }>();
  for (const card of cards) {
    const { key, label, missing } = keyOf(card);
    const existing = groups.get(key);
    if (existing) existing.items.push(card);
    else groups.set(key, { key, label, items: [card], missing });
  }

  return [...groups.values()]
    .sort((a, b) => (a.missing === b.missing ? a.label.localeCompare(b.label) : a.missing ? 1 : -1))
    .map(({ key, label, items }) => ({ key, label, items }));
}

/** The distinct values present in a list, for building filter dropdowns that only offer what is
 * actually there - an option that can only ever return nothing is noise. */
export function workItemFacets(cards: CardDto[]) {
  const states = [...new Set(cards.map((c) => c.state))].sort((a, b) => a.localeCompare(b));
  const assignees = [...new Set(cards.map((c) => c.assignedUserName).filter((n): n is string => !!n))].sort(
    (a, b) => a.localeCompare(b),
  );
  const types = [...new Map(cards.map((c) => [c.type, c.typeName])).entries()]
    .map(([id, name]) => ({ id, name }))
    .sort((a, b) => a.name.localeCompare(b.name));
  return { states, assignees, types, hasUnassigned: cards.some((c) => !c.assignedUserName) };
}

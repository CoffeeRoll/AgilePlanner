/**
 * The columns the search results can show, and which ones this reader chose
 * (Specs/AdvancedSearch.md D8).
 *
 * The choice is kept per browser, like the other view preferences: it is a reading convenience,
 * and losing it costs one visit to the Columns menu.
 */

import type { ParseKeys } from "i18next";
import { prefKeys } from "./prefs";
import { readJsonPref, removePref, writeJsonPref } from "./storage";

export interface SearchColumn {
  key: string;
  labelKey: Extract<ParseKeys, `search.columns.${string}`>;
  /** Fixed widths keep the columns from jumping as results change; the table scrolls instead. */
  width: number;
  /** The field a click on the header sorts by. None for a column the search cannot sort. */
  sort?: string;
  /** Whether a first click sorts it descending: newest, largest or most urgent first. */
  firstClickDescending: boolean;
  /** Always shown: a result without its ref and title cannot be told apart from the others. */
  fixed?: boolean;
}

export const SEARCH_COLUMNS: readonly SearchColumn[] = [
  { key: "ref", labelKey: "search.columns.ref", width: 110, sort: "ref", firstClickDescending: false, fixed: true },
  { key: "type", labelKey: "search.columns.type", width: 120, sort: "type", firstClickDescending: false },
  { key: "title", labelKey: "search.columns.title", width: 340, sort: "title", firstClickDescending: false, fixed: true },
  { key: "state", labelKey: "search.columns.state", width: 120, sort: "state", firstClickDescending: false },
  { key: "priority", labelKey: "search.columns.priority", width: 130, sort: "priority", firstClickDescending: true },
  { key: "assignee", labelKey: "search.columns.assignee", width: 180, sort: "assignee", firstClickDescending: false },
  { key: "creator", labelKey: "search.columns.creator", width: 140, firstClickDescending: false },
  { key: "points", labelKey: "search.columns.points", width: 90, sort: "points", firstClickDescending: true },
  { key: "estimate", labelKey: "search.columns.estimate", width: 100, sort: "estimate", firstClickDescending: true },
  { key: "spent", labelKey: "search.columns.spent", width: 100, sort: "spent", firstClickDescending: true },
  { key: "epic", labelKey: "search.columns.epic", width: 180, firstClickDescending: false },
  { key: "start", labelKey: "search.columns.start", width: 120, sort: "start", firstClickDescending: false },
  { key: "due", labelKey: "search.columns.due", width: 120, sort: "due", firstClickDescending: false },
  { key: "created", labelKey: "search.columns.created", width: 120, sort: "created", firstClickDescending: true },
  { key: "updated", labelKey: "search.columns.updated", width: 120, sort: "updated", firstClickDescending: true },
  { key: "completed", labelKey: "search.columns.completed", width: 120, sort: "completed", firstClickDescending: true },
];

/** What the page showed before columns could be chosen. */
export const DEFAULT_COLUMNS = ["ref", "type", "title", "state", "priority", "assignee", "due", "created", "updated"];

/**
 * The columns to show for a stored choice, in the catalog's order. The fixed ones are always
 * there, a key no longer known is dropped, and anything unreadable means the defaults.
 */
export function columnsFor(stored: unknown): SearchColumn[] {
  const keys = Array.isArray(stored) && stored.every((k) => typeof k === "string") ? stored : DEFAULT_COLUMNS;
  return SEARCH_COLUMNS.filter((c) => c.fixed || keys.includes(c.key));
}

export const readSearchColumns = (): SearchColumn[] => columnsFor(readJsonPref<unknown>(prefKeys.searchColumns, null));

export function writeSearchColumns(keys: string[]): void {
  writeJsonPref(prefKeys.searchColumns, keys);
}

export function resetSearchColumns(): void {
  removePref(prefKeys.searchColumns);
}

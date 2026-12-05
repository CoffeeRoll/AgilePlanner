/**
 * The columns the search results can show, and which ones this reader chose
 * (Specs/AdvancedSearch.md D8).
 *
 * The choice is kept per browser, like the other view preferences: it is a reading convenience,
 * and losing it costs one visit to the Columns menu.
 */

import type { ParseKeys } from "i18next";
import { i18n } from "./i18n";
import { prefKeys } from "./prefs";
import { fieldLabel, pluginFieldKey } from "./searchLabels";
import { readJsonPref, removePref, writeJsonPref } from "./storage";
import type { CardDto, SearchFieldDto } from "./types";

interface ColumnBase {
  key: string;
  /** Fixed widths keep the columns from jumping as results change; the table scrolls instead. */
  width: number;
  /** The field a click on the header sorts by. None for a column the search cannot sort. */
  sort?: string;
  /** Whether a first click sorts it descending: newest, largest or most urgent first. */
  firstClickDescending: boolean;
  /** Always shown: a result without its ref and title cannot be told apart from the others. */
  fixed?: boolean;
}

/** A core column, labelled from the search catalog. */
export interface CoreColumn extends ColumnBase {
  labelKey: Extract<ParseKeys, `search.columns.${string}`>;
  field?: undefined;
}

/** A plugin field's column, labelled by its plugin. */
export interface PluginColumn extends ColumnBase {
  field: SearchFieldDto;
  labelKey?: undefined;
}

export type SearchColumn = CoreColumn | PluginColumn;

export const SEARCH_COLUMNS: readonly CoreColumn[] = [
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
 * A column for each plugin field the server lists. A select whose plugin calls it a scale compares,
 * and like priority its first click puts the most significant values first; one that is not a
 * scale sorts as the plugin lists its options.
 */
export const pluginColumns = (fields: readonly SearchFieldDto[]): PluginColumn[] =>
  fields
    .filter((f) => f.plugin)
    .map((f) => ({
      key: f.key,
      field: f,
      width: f.kind === "text" ? 220 : 140,
      sort: f.sortable ? f.key : undefined,
      firstClickDescending: f.kind === "select" && f.operators.includes("gte"),
    }));

/** Every column there is to choose: the core ones, then the plugins'. */
export const availableColumns = (fields: readonly SearchFieldDto[]): SearchColumn[] => [
  ...SEARCH_COLUMNS,
  ...pluginColumns(fields),
];

export const columnLabel = (column: SearchColumn): string =>
  column.field ? fieldLabel(column.key, [column.field]) : i18n.t(column.labelKey);

/**
 * A plugin field's value on a card, as stored, or null when it has none. A value a hook wrote as
 * JSON other than text shows as its JSON. In a project where the plugin is off the field counts as
 * empty, as it does in the search.
 */
export function pluginValue(field: SearchFieldDto, card: Pick<CardDto, "projectId" | "pluginState">): string | null {
  const plugin = field.plugin;
  if (!plugin || !plugin.projectIds.includes(card.projectId) || !card.pluginState) return null;
  try {
    const section: unknown = (JSON.parse(card.pluginState) as Record<string, unknown>)[plugin.provider];
    if (!section || typeof section !== "object" || Array.isArray(section)) return null;
    const value = (section as Record<string, unknown>)[pluginFieldKey(field.key)];
    if (value === null || value === undefined || value === "") return null;
    return typeof value === "string" ? value : JSON.stringify(value);
  } catch {
    return null;
  }
}

/** The stored choice of columns, or the defaults when nothing readable is stored. */
export function columnKeys(stored: unknown): string[] {
  return Array.isArray(stored) && stored.every((k) => typeof k === "string") ? stored : DEFAULT_COLUMNS;
}

/**
 * The columns to show for a choice, in the menu's order. The fixed ones are always there, and a
 * key nothing offers, such as a plugin field no longer enabled, is skipped.
 */
export function columnsFor(stored: unknown, fields: readonly SearchFieldDto[] = []): SearchColumn[] {
  const keys = columnKeys(stored);
  return availableColumns(fields).filter((c) => c.fixed || keys.includes(c.key));
}

/** The columns a result card on a phone shows in its first lines, rather than among its details. */
const CARD_HEAD = new Set(["ref", "type", "title"]);

/**
 * The shown columns a result card on a phone lists under its title (Specs/MobileLayout.md D3).
 * The card opens with the ref, the type and the title, so every other column the reader chose
 * follows, in the menu's order.
 */
export const cardDetailColumns = (shown: readonly SearchColumn[]): SearchColumn[] =>
  shown.filter((c) => !CARD_HEAD.has(c.key));

/**
 * What a phone's sort picker offers in place of the table's headers (Specs/MobileLayout.md D3):
 * the shown columns this search can sort by. The column the results are sorted by comes too when
 * it is not shown, so the picker always names the order on screen.
 */
export function sortChoices(
  shown: readonly SearchColumn[],
  available: readonly SearchColumn[],
  activeField: string,
  canSort: (column: SearchColumn) => boolean,
): SearchColumn[] {
  const choices = shown.filter(canSort);
  if (choices.some((c) => c.sort === activeField)) return choices;
  const active = available.find((c) => c.sort === activeField && canSort(c));
  return active ? [...choices, active] : choices;
}

export const readSearchColumnKeys = (): string[] => columnKeys(readJsonPref<unknown>(prefKeys.searchColumns, null));

export function writeSearchColumns(keys: string[]): void {
  writeJsonPref(prefKeys.searchColumns, keys);
}

export function resetSearchColumns(): void {
  removePref(prefKeys.searchColumns);
}

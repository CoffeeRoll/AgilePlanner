/**
 * How the search builder names things (Specs/AdvancedSearch.md D11): fields, operators, values and
 * whole clauses, in the reader's language.
 *
 * Keys, operators and keywords are English identifiers the server sends, never shown as they are.
 * Each has a sentence under search.fields, search.operators, search.keywords or search.values,
 * which the server's SearchFieldRegistryTests checks against what it lists. A name the catalog
 * does not have is shown as written, so a field this client has not heard of still reads.
 *
 * A plugin's field is named by the plugin, from its own catalog, as the card editor names it.
 */

import type { ParseKeys } from "i18next";
import { formatList } from "./format";
import { i18n } from "./i18n";
import { pluginOptionText, pluginText } from "./pluginText";
import { TEXT_FIELD } from "./searchQuery";
import type { SearchFieldDto, SearchFieldPluginDto, SearchNodeDto, SearchSortDto } from "./types";

type SearchKey = Extract<ParseKeys, `search.${string}`>;

/** A label looked up by a name the server sent, or null when the catalog has none. */
function named(key: string): string | null {
  return i18n.exists(key) ? String(i18n.t(key as SearchKey)) : null;
}

const DATE_KINDS = new Set(["calendarDate", "instant"]);

export const isDateKind = (kind: string | undefined) => kind !== undefined && DATE_KINDS.has(kind);

/** Relative days the builder offers beside a calendar, as the syntax writes them. */
export const DATE_PRESETS = [
  { value: "-7d", labelKey: "search.datePresets.weekAgo" },
  { value: "-30d", labelKey: "search.datePresets.monthAgo" },
  { value: "+7d", labelKey: "search.datePresets.inWeek" },
  { value: "+30d", labelKey: "search.datePresets.inMonth" },
] as const satisfies readonly { value: string; labelKey: SearchKey }[];

/** Dates read better as "after" and "before" than as "more" and "less". */
const DATE_OPERATORS: Partial<Record<string, SearchKey>> = {
  in: "search.dateOperators.in",
  gt: "search.dateOperators.gt",
  gte: "search.dateOperators.gte",
  lt: "search.dateOperators.lt",
  lte: "search.dateOperators.lte",
};

const SYMBOLS: Partial<Record<string, SearchKey>> = {
  gt: "search.symbols.gt",
  gte: "search.symbols.gte",
  lt: "search.symbols.lt",
  lte: "search.symbols.lte",
};

/** A plugin field's own key, after its contributor's: `severity` in `triage.severity`. */
export const pluginFieldKey = (key: string) => key.slice(key.indexOf(".") + 1);

/** A field's name. Pass the fields served, so that a plugin's field is named by its plugin. */
export function fieldLabel(key: string, fields: readonly SearchFieldDto[] = []): string {
  const plugin = fields.find((f) => f.key === key)?.plugin;
  if (plugin) return pluginText(plugin.package, `fields.${pluginFieldKey(key)}.label`, plugin.label);
  return named(`search.fields.${key}`) ?? key;
}

/** The heading over a plugin's fields: its name, from its own catalog. */
export const pluginHeading = (plugin: SearchFieldPluginDto) => pluginText(plugin.package, "fields.title", plugin.providerName);

/** An operator in words, for the field kind it applies to: "at least", or "on or after". */
export function operatorLabel(op: string, kind: string | undefined): string {
  const date = isDateKind(kind) ? DATE_OPERATORS[op] : undefined;
  return date ? i18n.t(date) : (named(`search.operators.${op}`) ?? op);
}

/** A value as the reader sees it: a fixed value, keyword or preset by its label, anything else as written. */
export function valueLabel(field: SearchFieldDto | undefined, value: string): string {
  if (!field) return value;
  const lowered = value.toLowerCase();
  const fixed = field.values.find((v) => v.toLowerCase() === lowered);
  if (fixed && field.plugin) return pluginOptionText(field.plugin.package, `fields.${pluginFieldKey(field.key)}.options`, fixed);
  if (fixed) return named(`search.values.${field.key}.${fixed}`) ?? value;
  if (field.keywords.includes(lowered)) return named(`search.keywords.${lowered}`) ?? value;
  const preset = isDateKind(field.kind) ? DATE_PRESETS.find((p) => p.value === lowered) : undefined;
  return preset ? i18n.t(preset.labelKey) : value;
}

/** A clause as the one line its chip shows: "Type: Bug or Story", "Story points >= 5". */
export function chipLabel(node: SearchNodeDto, fields: SearchFieldDto[]): string {
  const field = fields.find((f) => f.key === node.field);
  const name = fieldLabel(node.field ?? "", fields);
  const op = (node.op ?? (field?.kind === "text" ? "contains" : "in")).toLowerCase();
  const labels = node.values.map((v) => valueLabel(field, v));
  const values = labels.join(i18n.t("search.chip.valueSeparator"));
  const not = node.negate;

  if (op === "has") return i18n.t(not ? "search.chip.hasNot" : "search.chip.has", { field: name });
  if (node.field === TEXT_FIELD) return i18n.t(not ? "search.chip.textNot" : "search.chip.text", { values });
  if (op === "contains") {
    return i18n.t(not ? "search.chip.containsNot" : "search.chip.contains", { field: name, values });
  }
  const symbol = SYMBOLS[op];
  if (symbol) {
    return i18n.t(not ? "search.chip.compareNot" : "search.chip.compare", {
      field: name,
      op: i18n.t(symbol),
      value: labels[0] ?? "",
    });
  }
  if (op === "between") {
    return i18n.t(not ? "search.chip.betweenNot" : "search.chip.between", {
      field: name,
      from: labels[0] ?? "",
      to: labels[1] ?? "",
    });
  }
  return i18n.t(not ? "search.chip.valuesNot" : "search.chip.values", { field: name, values });
}

/** The sort keys as one line: "Sorted by Priority (descending), Due date". */
export function sortLabel(sort: SearchSortDto[], fields: readonly SearchFieldDto[] = []): string {
  const keys = formatList(
    sort.map((s) => {
      const name = fieldLabel(s.field, fields);
      return s.desc ? i18n.t("search.chips.descending", { field: name }) : name;
    }),
  );
  return i18n.t("search.chips.sortedBy", { keys });
}

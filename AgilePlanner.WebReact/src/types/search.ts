/**
 * Advanced search (Specs/AdvancedSearch.md): one search, written as text or as a filter.
 */

import type { CardDto } from "./cards";

/** A search to run: the text a person typed, or a filter, never both. */
export interface CardSearchRequestDto {
  query?: string;
  filter?: SearchFilterDto;
  /** One project the caller can read. Omitted searches every project they can. */
  projectId?: number;
  /** The IANA zone "today" and relative dates mean. Omitted means UTC. */
  timeZone?: string;
  offset?: number;
  limit?: number;
}

/** A search as data. Every node must hold; `sort` orders the results. */
export interface SearchFilterDto {
  all: SearchNodeDto[];
  sort: SearchSortDto[];
}

/**
 * A clause (a field, an operator and values) when `field` is set, an "any of" group when `any`
 * is. Free text is a clause on the field `text`.
 */
export interface SearchNodeDto {
  field?: string | null;
  op?: string | null;
  values: string[];
  negate: boolean;
  any?: SearchAlternativeDto[] | null;
}

/** One alternative of a group: clauses that must all hold. Groups do not nest. */
export interface SearchAlternativeDto {
  all: SearchNodeDto[];
}

export interface SearchSortDto {
  field: string;
  desc: boolean;
}

/** One page of results, with the search as the server understood it, as text and as a filter. */
export interface CardSearchResultDto {
  total: number;
  items: CardDto[];
  query: string;
  filter: SearchFilterDto;
}

/** One field a search can name (GET search/fields). */
export interface SearchFieldDto {
  key: string;
  /** Decides the value picker: "text", "user", "calendarDate", "is", "select" for a plugin's options... */
  kind: string;
  /** The operators it takes, by name: "in", "contains", "gt", "gte", "lt", "lte", "between", "has". */
  operators: string[];
  sortable: boolean;
  /** Every value a field with a fixed set can take ("is", "priority", a plugin's select); empty otherwise. */
  values: string[];
  /** Keywords it takes as values: "me", "none", "current", "today". */
  keywords: string[];
  /** Whether GET search/values suggests values for it. */
  suggested: boolean;
  /** The plugin that declares it, keyed `contributor.field`. Absent for a core field. */
  plugin?: SearchFieldPluginDto | null;
}

/** Where a plugin's search field comes from, and where it applies. */
export interface SearchFieldPluginDto {
  /** The contributor key: the part of the field's key before the dot, and the plugin state section it is stored in. */
  provider: string;
  /** The plugin's display name, which heads its fields. */
  providerName: string;
  /** The plugin's package, whose catalog labels the field under `fields`, as for the card editor. */
  package: string;
  /** The label the plugin declared, for when its catalog has none. */
  label: string;
  /** The projects where the plugin is enabled. Everywhere else the field counts as empty. */
  projectIds: number[];
}

/** A value suggested from the data (GET search/values). */
export interface SearchValueDto {
  /** As a search writes it: a project key, a username, a sprint name, a ref. */
  value: string;
  /** What it names, when that says more: a project's name, a person's name, a card's title. */
  detail?: string | null;
}

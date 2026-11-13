/**
 * The search syntax on the client (Specs/AdvancedSearch.md D2, D3): writing a filter as text, the
 * word the cursor is in, and the edits the filter chips make.
 *
 * The client never reads search text. The server does, and returns what it understood as a
 * filter, which is what the chips show. The client does WRITE text, so that a change made with
 * chips becomes the search's link straight away. `formatSearch` is the server's
 * SearchQueryFormatter rule for rule, and its tests are the server's cases.
 */

import type { SearchAlternativeDto, SearchFilterDto, SearchNodeDto } from "./types";

/** The field bare words and phrases are a clause on. */
export const TEXT_FIELD = "text";

export const emptyFilter = (): SearchFilterDto => ({ all: [], sort: [] });

const COMPARISON_PREFIX: Record<string, string> = { gt: ">", gte: ">=", lt: "<", lte: "<=" };

/**
 * A filter as search text, in the canonical form the server reads back into the same filter. A
 * filter whose only node is a group is written as a top-level OR, as it would have been typed.
 */
export function formatSearch(filter: SearchFilterDto): string {
  const parts: string[] = [];
  const only = filter.all.length === 1 ? filter.all[0].any : null;
  if (only) {
    parts.push(formatAlternatives(only));
  } else {
    parts.push(...filter.all.map(formatNode));
  }
  if (filter.sort.length > 0) {
    parts.push("sort:" + filter.sort.map((s) => (s.desc ? "-" : "") + s.field).join(","));
  }
  return parts.join(" ");
}

const formatAlternatives = (alternatives: SearchAlternativeDto[]) =>
  alternatives.map((a) => a.all.map(formatNode).join(" ")).join(" OR ");

function formatNode(node: SearchNodeDto): string {
  if (node.any) {
    return `(${formatAlternatives(node.any)})`;
  }
  const negate = node.negate ? "-" : "";
  const op = (node.op ?? "").toLowerCase();
  if (op === "has") {
    return `${negate}has:${node.field}`;
  }
  if (node.field === TEXT_FIELD && node.values.length === 1) {
    return negate + quoteValue(node.values[0], true);
  }
  const prefix = COMPARISON_PREFIX[op];
  if (prefix) {
    return `${negate}${node.field}:${prefix}${quoteValue(node.values[0])}`;
  }
  if (op === "between") {
    return `${negate}${node.field}:${quoteValue(node.values[0])}..${quoteValue(node.values[1])}`;
  }
  return `${negate}${node.field}:${node.values.map((v) => quoteValue(v)).join(",")}`;
}

/**
 * A value, quoted only when the server would otherwise read it as something else.
 *
 * @param freeText A bare word, where a leading "-" would negate it, a ":" would make it a
 * qualifier, and "OR" would be the operator.
 */
export function quoteValue(value: string, freeText = false): string {
  const quote =
    value.length === 0 ||
    /[\s"(),\\]/.test(value) ||
    value.includes("..") ||
    value.startsWith(">") ||
    value.startsWith("<") ||
    (freeText && (value.startsWith("-") || value.includes(":") || value === "OR"));
  return quote ? `"${value.replace(/\\/g, "\\\\").replace(/"/g, '\\"')}"` : value;
}

// ---- the word the cursor is in ----

/** The word the cursor is in, as far as suggestions need to know it. */
export interface SearchToken {
  /** Where the word's key starts, after any "-". */
  keyStart: number;
  /** Where the word ends: what a picked suggestion replaces runs up to here. */
  end: number;
  /** The key, once a colon has been typed. Null while the key itself is being typed. */
  key: string | null;
  /** Where the value being typed starts: after the colon, the last comma, a comparison or "..". */
  valueStart: number;
  /** What has been typed of the key or the value, up to the cursor, without an opening quote. */
  prefix: string;
}

/**
 * The word around the cursor, or null when the cursor is between words or inside a phrase, where
 * there is nothing to suggest. Words split where the server splits them: at spaces and
 * parentheses outside quotes.
 */
export function tokenAt(text: string, cursor: number): SearchToken | null {
  let start = 0;
  let inQuote = false;
  for (let i = 0; i <= text.length; i++) {
    const c = text[i];
    if (inQuote) {
      if (c === "\\") {
        i++;
      } else if (c === '"') {
        inQuote = false;
      }
      if (i < text.length) continue;
    }
    if (c === '"') {
      inQuote = true;
      continue;
    }
    if (i === text.length || /\s/.test(c) || c === "(" || c === ")") {
      if (start <= cursor && cursor <= i && start < i) {
        return wordToken(text, start, i, cursor);
      }
      start = i + 1;
    }
  }
  return null;
}

function wordToken(text: string, start: number, end: number, cursor: number): SearchToken | null {
  const keyStart = text[start] === "-" ? start + 1 : start;
  const typed = text.slice(keyStart, cursor);
  const colon = unquotedIndex(typed, (c) => c === ":");
  if (colon < 0) {
    // A phrase is free text, which has nothing to suggest.
    return typed.startsWith('"') ? null : { keyStart, end, key: null, valueStart: keyStart, prefix: typed };
  }

  let valueStart = keyStart + colon + 1;
  const comparison = /^(>=|<=|>|<)/.exec(text.slice(valueStart, cursor));
  if (comparison) valueStart += comparison[0].length;
  const rest = text.slice(valueStart, cursor);
  const comma = unquotedLastIndex(rest, ",");
  const range = unquotedLastIndex(rest, "..");
  const after = Math.max(comma >= 0 ? comma + 1 : 0, range >= 0 ? range + 2 : 0);
  valueStart += after;

  const prefix = text.slice(valueStart, cursor).replace(/^"/, "");
  return { keyStart, end, key: typed.slice(0, colon), valueStart, prefix };
}

function unquotedIndex(text: string, match: (c: string) => boolean): number {
  let inQuote = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (inQuote && c === "\\") {
      i++;
    } else if (c === '"') {
      inQuote = !inQuote;
    } else if (!inQuote && match(c)) {
      return i;
    }
  }
  return -1;
}

function unquotedLastIndex(text: string, needle: string): number {
  let inQuote = false;
  let found = -1;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (inQuote && c === "\\") {
      i++;
    } else if (c === '"') {
      inQuote = !inQuote;
    } else if (!inQuote && text.startsWith(needle, i)) {
      found = i;
    }
  }
  return found;
}

/** The text after a picked key: `key:`, with the cursor ready for its value. */
export function completeKey(text: string, token: SearchToken, key: string): { text: string; cursor: number } {
  const inserted = `${key}:`;
  return {
    text: text.slice(0, token.keyStart) + inserted + text.slice(token.end),
    cursor: token.keyStart + inserted.length,
  };
}

/**
 * The text after a picked value, quoted if it needs to be. At the end of the search a space
 * follows, so the next word can be typed straight away.
 */
export function completeValue(text: string, token: SearchToken, value: string): { text: string; cursor: number } {
  const rest = text.slice(token.end);
  const inserted = quoteValue(value) + (rest === "" ? " " : "");
  return {
    text: text.slice(0, token.valueStart) + inserted + rest,
    cursor: token.valueStart + inserted.length,
  };
}

// ---- the edits the chips make ----

/** Where a clause sits: at the top level, or inside one alternative of a group. */
export interface ClausePath {
  index: number;
  alternative?: number;
  inner?: number;
}

const clone = (filter: SearchFilterDto): SearchFilterDto => structuredClone(filter);

export function clauseAt(filter: SearchFilterDto, path: ClausePath): SearchNodeDto | undefined {
  const top = filter.all[path.index];
  if (path.alternative === undefined || path.inner === undefined) return top;
  return top?.any?.[path.alternative]?.all[path.inner];
}

export function replaceClause(filter: SearchFilterDto, path: ClausePath, clause: SearchNodeDto): SearchFilterDto {
  const next = clone(filter);
  if (path.alternative === undefined || path.inner === undefined) {
    next.all[path.index] = clause;
  } else {
    next.all[path.index].any![path.alternative].all[path.inner] = clause;
  }
  return next;
}

/**
 * Removes a clause. An alternative left empty goes with it, and so does a group left with no
 * alternatives, since the server refuses both.
 */
export function removeClause(filter: SearchFilterDto, path: ClausePath): SearchFilterDto {
  const next = clone(filter);
  if (path.alternative === undefined || path.inner === undefined) {
    next.all.splice(path.index, 1);
    return next;
  }
  const group = next.all[path.index].any!;
  group[path.alternative].all.splice(path.inner, 1);
  if (group[path.alternative].all.length === 0) group.splice(path.alternative, 1);
  if (group.length === 0) next.all.splice(path.index, 1);
  return next;
}

export function addClause(filter: SearchFilterDto, clause: SearchNodeDto): SearchFilterDto {
  return { ...clone(filter), all: [...filter.all, clause] };
}

/**
 * Starts an "any of" group from its first clause. A group of one alternative already means what it
 * will once others are added, so it never needs to exist empty.
 */
export function addGroup(filter: SearchFilterDto, clause: SearchNodeDto): SearchFilterDto {
  return addClause(filter, { values: [], negate: false, any: [{ all: [clause] }] });
}

export function addAlternative(filter: SearchFilterDto, group: number, clause: SearchNodeDto): SearchFilterDto {
  const next = clone(filter);
  next.all[group].any!.push({ all: [clause] });
  return next;
}

export function addToAlternative(
  filter: SearchFilterDto,
  group: number,
  alternative: number,
  clause: SearchNodeDto,
): SearchFilterDto {
  const next = clone(filter);
  next.all[group].any![alternative].all.push(clause);
  return next;
}

export function removeNode(filter: SearchFilterDto, index: number): SearchFilterDto {
  const next = clone(filter);
  next.all.splice(index, 1);
  return next;
}

/** Sorts by one field, as a column header does. */
export function sortBy(filter: SearchFilterDto, field: string, desc: boolean): SearchFilterDto {
  return { ...clone(filter), sort: [{ field, desc }] };
}

/**
 * Where a refused search went wrong, from the arguments of the error the server sent: the span of
 * the search text to underline. Null when it cannot point anywhere, such as a time zone it does
 * not know.
 */
export function problemSpan(args: Record<string, unknown>): { at: number; length: number } | null {
  const at = args.at;
  const length = args.length;
  return typeof at === "number" && at >= 0 ? { at, length: typeof length === "number" ? length : 0 } : null;
}

/**
 * The one project a search is confined to, as its key: a top-level `project:KEY` clause that is
 * not negated and names one project. An export file belongs to one project, so that is what the
 * export needs; anything else in the search can only narrow it further.
 */
export function singleProject(filter: SearchFilterDto | null | undefined): string | null {
  const clauses = (filter?.all ?? []).filter((n) => !n.any && n.field === "project");
  if (clauses.length !== 1) return null;
  const [clause] = clauses;
  return !clause.negate && (clause.op ?? "in") === "in" && clause.values.length === 1 ? clause.values[0] : null;
}

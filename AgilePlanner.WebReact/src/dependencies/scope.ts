/**
 * What the dependency graph shows, and how that is written in its URL, so every view can be linked
 * and bookmarked: `?sprint=14`, `?container=55`, `?card=123&depth=2`, `?backlog`, and `?all` for
 * the backlog with every sprint that is not completed.
 */
import type { DependencyScopeKind } from "../types";

export const DEFAULT_DEPTH = 2;
export const MAX_DEPTH = 3;

export type DependencyScope =
  | { kind: "card"; id: number; depth: number }
  | { kind: "sprint"; id: number }
  | { kind: "container"; id: number }
  | { kind: "backlog" }
  | { kind: "all" };

const positiveId = (value: string | null): number | null => {
  const n = Number(value);
  return value !== null && Number.isInteger(n) && n > 0 ? n : null;
};

/** The scope a URL names, or null when it names none (the page then picks a default). */
export function scopeFromSearch(params: URLSearchParams): DependencyScope | null {
  const sprint = positiveId(params.get("sprint"));
  if (sprint) return { kind: "sprint", id: sprint };
  const container = positiveId(params.get("container"));
  if (container) return { kind: "container", id: container };
  const card = positiveId(params.get("card"));
  if (card) {
    const depth = Number(params.get("depth"));
    return {
      kind: "card",
      id: card,
      depth: Number.isInteger(depth) && depth >= 1 ? Math.min(depth, MAX_DEPTH) : DEFAULT_DEPTH,
    };
  }
  if (params.has("backlog")) return { kind: "backlog" };
  if (params.has("all")) return { kind: "all" };
  return null;
}

/** The query string for a scope, with its leading "?". */
export function scopeSearch(scope: DependencyScope): string {
  switch (scope.kind) {
    case "sprint":
      return `?sprint=${scope.id}`;
    case "container":
      return `?container=${scope.id}`;
    case "card":
      return `?card=${scope.id}&depth=${scope.depth}`;
    case "backlog":
      return "?backlog";
    case "all":
      return "?all";
  }
}

/**
 * The page's path, for a scope or for the page's own default. `onlyProblems` opens it with "Only
 * problems" on, as a sprint header's problem badge does.
 */
export function dependenciesPath(projectId: number, scope?: DependencyScope, onlyProblems = false): string {
  const search = scope ? scopeSearch(scope) : "";
  const problems = onlyProblems ? `${search ? "&" : "?"}problems` : "";
  return `/projects/${projectId}/dependencies${search}${problems}`;
}

/** The API's arguments for a scope. */
export function scopeArgs(scope: DependencyScope): { scope: DependencyScopeKind; id: number | null; depth: number | null } {
  return {
    scope: scope.kind,
    id: scope.kind === "backlog" || scope.kind === "all" ? null : scope.id,
    depth: scope.kind === "card" ? scope.depth : null,
  };
}

export function sameScope(a: DependencyScope | null, b: DependencyScope | null): boolean {
  return (a && b ? scopeSearch(a) === scopeSearch(b) : a === b);
}

import { i18n } from "./i18n";

/**
 * Turns whatever a failed API call threw into something worth showing a person.
 *
 * RTK Query rejects with `{ status, data }` - NOT an `Error` - so the common
 * `e instanceof Error ? e.message : "Something went wrong."` silently discards everything the
 * server said. That is how a precise 403 ("Plugin 'Planning poker' was denied 'workitems:read' ...
 * the capability has not been granted") reached the user as "Something went wrong."
 *
 * Handles the three shapes the API actually returns:
 *  - a plain string body (rule violations: board minimums, WIP limits, program rules);
 *  - RFC 7807 ProblemDetails (`detail`, falling back to `title`) - plugin refusals, quota breaches;
 *  - a real `Error` (network failure, thrown client-side).
 */
export function apiErrorMessage(e: unknown, fallback = i18n.t("common.error")): string {
  const data = (e as { data?: unknown } | null)?.data;

  if (typeof data === "string" && data.trim()) {
    return data;
  }

  if (data && typeof data === "object") {
    const problem = data as { detail?: unknown; title?: unknown };
    // `detail` says what happened to THIS request; `title` is the generic category.
    if (typeof problem.detail === "string" && problem.detail.trim()) {
      return problem.detail;
    }
    if (typeof problem.title === "string" && problem.title.trim()) {
      return problem.title;
    }
  }

  if (e instanceof Error && e.message) {
    return e.message;
  }

  return fallback;
}

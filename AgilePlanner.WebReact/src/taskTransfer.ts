/**
 * Exporting a set of work items as a file (Specs/ImportExport.md).
 *
 * Exporting never requires selecting tasks by hand: every place that already means "this set of
 * work" - a planning bucket, a search, a project - is a scope here. The search case is the one to
 * get right, because the results page is PAGED: exporting what is on screen would produce a file
 * that silently depended on where somebody had scrolled to, so the query travels instead and the
 * server re-runs it.
 */

import { getAccessToken } from "./auth";
import { config } from "./config";
import { i18n } from "./i18n";
import type { ImportResultDto, TaskExportOptions } from "./types";
import { apiErrorMessage, apiMessageText } from "./apiError";
import { fetchPastRateLimit } from "./rateLimit";

export type ExportScope =
  | { kind: "project" }
  | { kind: "backlog" }
  | { kind: "sprint"; sprintId: number }
  | { kind: "epic"; epicId: number }
  /** The search itself, not its current page. Values are the same filters the search page sends. */
  | { kind: "search"; query: Record<string, string | number | undefined | null> }
  /** An advanced search, not its current page: its text, which the server runs again, and the
   * reader's time zone, which is where "today" in it is. */
  | { kind: "advancedSearch"; query: string; timeZone?: string };

/** The scope as query parameters, shared by the count call and the download. */
export function exportScopeParams(scope: ExportScope): Record<string, string> {
  switch (scope.kind) {
    case "sprint":
      return { scope: "sprint", sprintId: String(scope.sprintId) };
    case "epic":
      return { scope: "epic", epicId: String(scope.epicId) };
    case "backlog":
      return { scope: "backlog" };
    case "search": {
      const params: Record<string, string> = { scope: "search" };
      for (const [key, value] of Object.entries(scope.query)) {
        if (value != null && value !== "") params[key] = String(value);
      }
      return params;
    }
    case "advancedSearch":
      return scope.timeZone
        ? { scope: "search", q: scope.query, timeZone: scope.timeZone }
        : { scope: "search", q: scope.query };
    default:
      return { scope: "project" };
  }
}

/** The export options as query parameters. */
export function exportOptionParams(options: TaskExportOptions): Record<string, string> {
  return {
    mode: options.mode,
    comments: String(options.comments),
    links: String(options.links),
    pluginData: String(options.pluginData),
    resources: String(options.resources),
  };
}

/**
 * Downloads the export.
 *
 * A plain link would not carry the bearer token, so this fetches the file and hands the browser a
 * blob - the same shape as the CSV report downloads. The filename comes from the server, which is
 * the only place that knows the project key and the date the file describes.
 */
export async function downloadTaskExport(
  projectId: number,
  scope: ExportScope,
  options: TaskExportOptions,
): Promise<void> {
  const params = new URLSearchParams({ ...exportScopeParams(scope), ...exportOptionParams(options) });
  const token = await getAccessToken();
  const response = await fetchPastRateLimit(
    `${config.apiUrl}/api/v1/projects/${projectId}/tasks/export?${params}`,
    { headers: token ? { Authorization: `Bearer ${token}` } : {} },
  );
  if (!response.ok) {
    throw new Error(exportFailureMessage(await response.text()));
  }

  const blob = await response.blob();
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = filenameFrom(response.headers.get("content-disposition")) ?? "agileplanner-tasks.json";
  link.click();
  URL.revokeObjectURL(url);
}

/**
 * What a failed export's response says. The body is ProblemDetails JSON, or now and then plain
 * text, and it is read the way every other API error is (apiErrorMessage) rather than shown
 * raw, which would put the JSON itself in front of the user.
 */
export function exportFailureMessage(body: string): string {
  let data: unknown = body;
  try {
    data = JSON.parse(body);
  } catch {
    // Not JSON: a plain-text body is its own message.
  }
  return apiErrorMessage({ data }, i18n.t("transfer.export.failed"));
}

/**
 * What an import did, as sentences: each part carries its own full stop and they are joined with a
 * space. The server's notices are sentences already, so joining every part with ". " printed a
 * second stop after each notice.
 */
export function importResultText(result: ImportResultDto): string {
  return [
    result.firstRef && result.lastRef && result.created > 0
      ? i18n.t("transfer.import.importedTasksRange", { count: result.created, first: result.firstRef, last: result.lastRef })
      : i18n.t("transfer.import.importedTasks", { count: result.created }),
    result.replaced > 0 ? i18n.t("transfer.import.replaced", { count: result.replaced }) : null,
    result.joined > 0 ? i18n.t("transfer.import.joined", { count: result.joined }) : null,
    ...result.notices.map((n) => apiMessageText(n.messageCoded)),
  ]
    .filter(Boolean)
    .join(" ");
}

/** The server's filename out of the Content-Disposition header, when it sent one. */
export function filenameFrom(header: string | null): string | null {
  if (!header) return null;
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(header);
  return match ? decodeURIComponent(match[1]) : null;
}

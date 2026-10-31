import type { ParseKeys } from "i18next";
import { i18n } from "./i18n";
import type { MessageDto } from "./types/messages";

/**
 * Turns whatever a failed API call threw into something worth showing a person.
 *
 * RTK Query rejects with `{ status, data }` - NOT an `Error` - so the common
 * `e instanceof Error ? e.message : "Something went wrong."` silently discards everything the
 * server said: a precise 403 ("Plugin 'Planning poker' was denied 'workitems:read' ... the
 * capability has not been granted") reaches the user as "Something went wrong."
 *
 * Handles the shapes the API actually returns:
 *  - RFC 7807 ProblemDetails, nearly every rejection. One with a `code` this catalog knows is
 *    written from `errors.<code>`, in the reader's language; otherwise `detail`, falling back to
 *    `title`;
 *  - a plain string body, from the few endpoints that still send one (a 409 from the test runner);
 *  - a real `Error` (network failure, thrown client-side).
 */
export function apiErrorMessage(e: unknown, fallback = i18n.t("common.error")): string {
  const data = (e as { data?: unknown } | null)?.data;

  if (typeof data === "string" && data.trim()) {
    return data;
  }

  if (data && typeof data === "object") {
    const problem = data as { code?: unknown; args?: unknown; detail?: unknown; title?: unknown };
    const coded = codedMessage(problem.code, problem.args);
    if (coded) {
      return coded;
    }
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

/**
 * The arguments a coded error carries beside its sentence, such as where in a search it went
 * wrong. Empty for an error that has none.
 */
export function apiErrorArgs(e: unknown): Record<string, unknown> {
  const data = (e as { data?: unknown } | null)?.data;
  const args = data && typeof data === "object" ? (data as { args?: unknown }).args : undefined;
  return args && typeof args === "object" ? (args as Record<string, unknown>) : {};
}

/**
 * A coded sentence from a successful response, in the reader's language when the catalog knows
 * its code and in the server's English when it does not: why a partner app has nowhere to go, or
 * why system health has nothing to show.
 */
export function apiMessageText(message: MessageDto): string {
  return codedMessage(message.code, message.args) ?? message.detail;
}

/** Every errors.* key, which a coded error's key is cast to once i18n.exists has found it. */
type ErrorKey = Extract<ParseKeys, `errors.${string}`>;

/**
 * The catalog's sentence for a coded error, or null when the catalog has no entry for the code: a
 * server newer than this client, or a plugin's own code. The server's English is shown then, so a
 * missing entry reads as it did before codes, never as a blank or a raw code
 * (Specs/Internationalization.md 8.3).
 *
 * The values go in as `replace` rather than as options, so a value is never read as one: an
 * argument named `ns` or `lng` would otherwise change where the sentence is looked up. `count` is
 * passed again as the option it also is, so i18next can choose a plural form.
 */
function codedMessage(code: unknown, args: unknown): string | null {
  if (typeof code !== "string" || !code) return null;
  const given = args && typeof args === "object" ? (args as Record<string, unknown>) : {};
  // i18next never hands a formatter a null, so `{{due, day}}` would print nothing for a range's
  // open end. As an empty string it reaches the formatter, which writes it as "open".
  const values = Object.fromEntries(Object.entries(given).map(([name, value]) => [name, value ?? ""]));
  const options = { replace: values, count: typeof values.count === "number" ? values.count : undefined };
  // A plugin's code names its namespace, the plugin's package id, before a colon
  // (AgilePlanner.Plugins.Triage:queueFull), and is looked up in that plugin's catalog. Core's
  // codes have no colon.
  const colon = code.indexOf(":");
  const key = `errors.${colon > 0 ? code.slice(colon + 1) : code}`;
  const lookup = colon > 0 ? { ...options, ns: code.slice(0, colon) } : options;
  // Cast, because i18next's types know core's namespace only: a plugin's exists at run time.
  return i18n.exists(key, lookup as never) ? String(i18n.t(key as ErrorKey, lookup as never)) : null;
}

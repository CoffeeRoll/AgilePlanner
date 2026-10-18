/**
 * A sentence the API sends inside a successful response, as a code and its values beside the
 * English (Specs/Internationalization.md 8.3). Write it with `apiMessageText`, which uses the
 * catalog's `errors.<code>` and falls back to `detail`.
 */
export interface MessageDto {
  /** Dotted and named by area, like the catalog's keys: `partnerApps.noAddress`. */
  code: string;
  /** The values the sentence needs: counts as numbers, calendar days as ISO dates, names as given. */
  args: Record<string, unknown>;
  /** The server's English, shown when this client does not know the code. */
  detail: string;
}

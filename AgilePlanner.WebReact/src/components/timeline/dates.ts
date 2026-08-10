/**
 * Calendar-day helpers for the planning surfaces. Start/due dates are calendar days stored
 * at UTC midnight - ALWAYS parse the date part only (`parseDay`), never `new Date(iso)`
 * straight into a local formatter, or negative-offset timezones render the previous day.
 */

const MS_DAY = 86_400_000;

/** Local midnight of an ISO date's calendar day (ignores the time/zone part). */
export const parseDay = (iso: string): Date => new Date(`${iso.slice(0, 10)}T00:00:00`);

export const startOfDay = (d: Date): Date => new Date(d.getFullYear(), d.getMonth(), d.getDate());

export const addDays = (d: Date, n: number): Date => new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);

/** Whole days from a to b (negative when b is earlier). */
export const daysBetween = (a: Date, b: Date): number =>
  Math.round((startOfDay(b).getTime() - startOfDay(a).getTime()) / MS_DAY);

/** Serialize a calendar day as UTC midnight so it round-trips identically everywhere. */
export const toIso = (d: Date): string => new Date(Date.UTC(d.getFullYear(), d.getMonth(), d.getDate())).toISOString();

/** Short in-chart label, e.g. "Aug 1". */
export const fmtDay = (d: Date): string => d.toLocaleDateString(undefined, { month: "short", day: "numeric" });

/** Full label for report/dashboard rows, e.g. "Aug 1, 2026"; em dash for missing dates. */
export const fmtCalendarDay = (iso?: string | null): string =>
  iso ? parseDay(iso).toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" }) : "—";

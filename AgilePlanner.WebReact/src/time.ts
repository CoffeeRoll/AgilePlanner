/** Duration parsing/formatting for time tracking ("2h 30m" <-> 150 minutes). */

/**
 * Parses a human duration into whole minutes. Accepts hour/minute chunks in any order
 * ("2h 30m", "45m", "1.5h") and a bare number as hours ("2" = 120). Returns null for
 * blank input, and undefined when nothing in the input parses (invalid).
 */
export function parseDuration(input: string): number | null | undefined {
  const s = input.trim().toLowerCase();
  if (!s) return null;

  // A bare number means hours - the natural unit for allocations.
  if (/^\d+(\.\d+)?$/.test(s)) return Math.round(Number(s) * 60);

  let minutes = 0;
  let matched = false;
  for (const m of s.matchAll(/(\d+(?:\.\d+)?)\s*(h|m)/g)) {
    matched = true;
    minutes += Number(m[1]) * (m[2] === "h" ? 60 : 1);
  }
  return matched ? Math.round(minutes) : undefined;
}

/** Formats minutes as "2h 30m" / "45m" / "3h". Empty string for null/undefined. */
export function formatMinutes(minutes: number | null | undefined): string {
  if (minutes == null) return "";
  const h = Math.floor(minutes / 60);
  const m = Math.round(minutes % 60);
  if (h > 0 && m > 0) return `${h}h ${m}m`;
  if (h > 0) return `${h}h`;
  return `${m}m`;
}

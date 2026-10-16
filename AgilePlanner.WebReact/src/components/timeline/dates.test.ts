import { readFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { afterAll, describe, expect, it } from "vitest";
import { formatDate } from "../../format";
import { addDays, daysBetween, fmtCalendarDay, parseDay, startOfDay, toIso } from "./dates";

// West of UTC, the only place the calendar-day bug shows: a day stored at UTC midnight, read as an
// instant, is the evening before. Set before anything formats, because format.ts caches its
// formatters and a formatter keeps the zone it was built in.
const zone = process.env.TZ;
process.env.TZ = "America/New_York";
afterAll(() => {
  if (zone === undefined) delete process.env.TZ;
  else process.env.TZ = zone;
});

describe("timeline date helpers", () => {
  it("parseDay reads only the calendar day, ignoring the UTC time part", () => {
    // Stored as UTC midnight; in negative-offset timezones a naive new Date() would land
    // on the previous local day - parseDay must not.
    const d = parseDay("2026-08-01T00:00:00Z");
    expect([d.getFullYear(), d.getMonth(), d.getDate()]).toEqual([2026, 7, 1]);
  });

  it("toIso round-trips a calendar day through UTC midnight", () => {
    const iso = toIso(new Date(2026, 7, 1));
    expect(iso).toBe("2026-08-01T00:00:00.000Z");
    expect(parseDay(iso).getDate()).toBe(1);
  });

  it("daysBetween counts whole days and signs the direction", () => {
    const a = new Date(2026, 6, 1);
    expect(daysBetween(a, new Date(2026, 6, 11))).toBe(10);
    expect(daysBetween(a, new Date(2026, 6, 1))).toBe(0);
    expect(daysBetween(a, new Date(2026, 5, 30))).toBe(-1);
  });

  it("addDays crosses month boundaries", () => {
    const d = addDays(new Date(2026, 6, 31), 1);
    expect([d.getMonth(), d.getDate()]).toEqual([7, 1]);
  });

  it("startOfDay drops the time component", () => {
    const d = startOfDay(new Date(2026, 6, 17, 23, 59, 58));
    expect([d.getHours(), d.getMinutes(), d.getDate()]).toEqual([0, 0, 17]);
  });

  it("fmtCalendarDay renders an em dash for missing dates", () => {
    expect(fmtCalendarDay(null)).toBe("-");
    expect(fmtCalendarDay(undefined)).toBe("-");
    // Content is locale-dependent; the year must be present either way.
    expect(fmtCalendarDay("2026-08-01T00:00:00Z")).toContain("2026");
  });
});

describe("calendar days west of UTC", () => {
  const stored = "2026-10-16T00:00:00Z";

  it("formats the stored day, where new Date gives the day before", () => {
    // The bug itself, which also proves this file really is running west of UTC.
    expect(formatDate(new Date(stored))).toBe("10/15/2026");
    expect(formatDate(parseDay(stored))).toBe("10/16/2026");
    expect(fmtCalendarDay(stored)).toBe("Oct 16, 2026");
  });

  it("toIso keeps the reader's day in the evening, where toISOString has moved on", () => {
    const evening = new Date(2026, 9, 16, 21, 0);
    expect(evening.toISOString().slice(0, 10)).toBe("2026-10-17");
    expect(toIso(evening).slice(0, 10)).toBe("2026-10-16");
  });
});

/**
 * The rule at the top of dates.ts, held by a test. A calendar day and an instant are both ISO
 * strings, so nothing in review tells `formatDate(sprint.endDate)` from `formatDate(c.createdAt)`,
 * and the first shows the previous day in every US timezone.
 *
 * It sees direct calls only. A page's own helper, like SprintsPage's fmtDate, calls parseDay itself.
 */
const DAY_AS_INSTANT = /\b(?:formatDate|new Date)\(\s*[\w.?!]*\b(?:startDate|endDate|dueDate)\b/;

/** The reverse mistake: an instant cut down to its UTC date, which by evening in the US is tomorrow. */
const INSTANT_AS_DAY =
  /\b(?:parseDay|fmtCalendarDay)\(\s*[\w.?!]*\b(?:createdAt|updatedAt|completedAt|startedAt|occurredAt)\b/;

const SRC = join(import.meta.dirname, "../..");

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) return sourceFiles(full);
    return /\.tsx?$/.test(entry) && !/\.test\.tsx?$/.test(entry) ? [full] : [];
  });
}

/** Comments removed and line numbers kept, so dates.ts can still explain the rule in prose. */
const stripComments = (src: string) =>
  src.replace(/\/\*[\s\S]*?\*\//g, (block) => block.replace(/[^\n]/g, "")).replace(/\/\/[^\n]*/g, "");

describe("calendar days and instants are parsed apart", () => {
  it("finds neither mistake in the source", () => {
    const files = sourceFiles(SRC);
    // A guard that scans no files passes by finding nothing, so prove it is looking.
    expect(files.length).toBeGreaterThan(50);

    const offences: string[] = [];
    for (const file of files) {
      const relative = file.slice(SRC.length + 1).replace(/\\/g, "/");
      stripComments(readFileSync(file, "utf8"))
        .split(/\r?\n/)
        .forEach((line, i) => {
          if (DAY_AS_INSTANT.test(line) || INSTANT_AS_DAY.test(line)) {
            offences.push(`${relative}:${i + 1}  ${line.trim()}`);
          }
        });
    }

    expect(
      offences,
      "Calendar days (startDate, endDate, dueDate) go through parseDay first; instants (createdAt, " +
        "completedAt...) never do:\n" +
        offences.join("\n"),
    ).toEqual([]);
  });

  /** The patterns are the whole guard, so what they do and do not match is pinned. */
  it("catches both mistakes and nothing else", () => {
    expect(DAY_AS_INSTANT.test("formatDate(sprint.endDate)")).toBe(true);
    expect(DAY_AS_INSTANT.test('formatDate(e.startDate, "monthDayYear")')).toBe(true);
    expect(DAY_AS_INSTANT.test("new Date(endDate).getTime()")).toBe(true);
    expect(DAY_AS_INSTANT.test("new Date(c.dueDate!)")).toBe(true);
    expect(INSTANT_AS_DAY.test("fmtCalendarDay(c.createdAt)")).toBe(true);
    expect(INSTANT_AS_DAY.test("parseDay(card.completedAt)")).toBe(true);

    expect(DAY_AS_INSTANT.test("formatDate(parseDay(sprint.endDate))")).toBe(false);
    expect(DAY_AS_INSTANT.test("new Date(start).toISOString()")).toBe(false);
    expect(DAY_AS_INSTANT.test("Date.parse(a.dueDate)")).toBe(false);
    expect(DAY_AS_INSTANT.test('formatDate(c.createdAt, "dateTime")')).toBe(false);
    expect(INSTANT_AS_DAY.test("fmtCalendarDay(m.dueDate)")).toBe(false);
  });
});

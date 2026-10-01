import { describe, expect, it } from "vitest";
import { addDays, daysBetween, fmtCalendarDay, parseDay, startOfDay, toIso } from "./dates";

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

import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { formatDate, formatList, timeAgo } from "./format";
import { i18n } from "./i18n";
import { DEFAULT_LOCALE } from "./i18n/negotiate";

// Local time, so the expectations hold in any timezone the tests run in.
const OCT_16 = new Date(2026, 9, 16, 15, 4, 5);

describe("formatDate", () => {
  afterEach(async () => {
    await i18n.changeLanguage(DEFAULT_LOCALE);
  });

  /**
   * Moving 32 call sites onto these presets must not change a single date an en-US reader sees.
   * Each expectation is the call it replaced, run in en-US. Compared to the call rather than to a
   * literal because ICU versions disagree about the space before "PM".
   */
  it("prints exactly what the old toLocale calls printed in en-US", () => {
    const en = "en-US";
    expect(formatDate(OCT_16)).toBe(OCT_16.toLocaleDateString(en));
    expect(formatDate(OCT_16, "dateTime")).toBe(OCT_16.toLocaleString(en));
    expect(formatDate(OCT_16, "monthDay")).toBe(OCT_16.toLocaleDateString(en, { day: "numeric", month: "short" }));
    expect(formatDate(OCT_16, "monthDayYear")).toBe(
      OCT_16.toLocaleDateString(en, { day: "numeric", month: "short", year: "numeric" }),
    );
    expect(formatDate(OCT_16, "monthYear")).toBe(OCT_16.toLocaleDateString(en, { month: "short", year: "numeric" }));
    expect(formatDate(OCT_16, "weekdayMonthDay")).toBe(
      OCT_16.toLocaleDateString(en, { weekday: "long", month: "long", day: "numeric" }),
    );
    // And for a reader: the formats the comments in format.ts promise.
    expect(formatDate(OCT_16)).toBe("10/16/2026");
    expect(formatDate(OCT_16, "monthDayYear")).toBe("Oct 16, 2026");
  });

  /**
   * The point of the helper. Node formats in en-US by default, so only a locale that is NOT the
   * default proves the app's locale is passed through rather than the runtime's. Formatting in
   * en-US first also proves a cached formatter does not outlive a change of locale.
   */
  it("follows the app's locale, not the runtime's", async () => {
    expect(formatDate(OCT_16)).toBe("10/16/2026");

    await i18n.changeLanguage("de-DE");

    expect(formatDate(OCT_16)).toBe("16.10.2026");
    expect(formatDate(OCT_16, "monthDayYear")).toBe("16. Okt. 2026");
  });

  it("accepts what the call sites pass: a Date, an ISO string or a timestamp", () => {
    expect(formatDate("2026-10-16T15:04:05")).toBe("10/16/2026");
    expect(formatDate(OCT_16.getTime())).toBe("10/16/2026");
  });

  /** Intl throws on an invalid date. The calls this replaced did not, and a page should not. */
  it("does not throw on a value that is not a date", () => {
    expect(formatDate("not a date")).toBe("Invalid Date");
    expect(formatDate(Number.NaN, "dateTime")).toBe("Invalid Date");
  });
});

describe("formatList", () => {
  afterEach(async () => {
    await i18n.changeLanguage(DEFAULT_LOCALE);
  });

  /** It replaced `join(", ")`, so in en-US it has to print exactly that. */
  it("prints what join(\", \") printed, in en-US", () => {
    const boards = ["Project board", "Sprint 3", "Sprint 4"];
    expect(formatList(boards)).toBe(boards.join(", "));
    expect(formatList(["A", "B"])).toBe("A, B");
    expect(formatList(["A"])).toBe("A");
  });

  it("follows the app's locale", async () => {
    await i18n.changeLanguage("de-DE");
    expect(formatList(["A", "B", "C"])).toBe("A, B und C");
  });
});

describe("timeAgo", () => {
  const ago = (seconds: number) => new Date(OCT_16.getTime() - seconds * 1000).toISOString();

  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(OCT_16);
  });
  afterEach(async () => {
    vi.useRealTimers();
    await i18n.changeLanguage(DEFAULT_LOCALE);
  });

  /** It moved from hand-built English onto Intl, so in en-US it has to print what it printed. */
  it("prints what the hand-built English printed, in en-US", () => {
    expect(timeAgo(ago(30))).toBe("just now");
    expect(timeAgo(ago(5 * 60))).toBe("5m ago");
    expect(timeAgo(ago(3 * 3600))).toBe("3h ago");
    expect(timeAgo(ago(86400))).toBe("1d ago");
    expect(timeAgo(ago(45 * 86400))).toBe("1mo ago");
    expect(timeAgo(ago(800 * 86400))).toBe("2y ago");
  });

  it("follows the app's locale", async () => {
    await i18n.changeLanguage("de-DE");
    expect(timeAgo(ago(2 * 86400))).toBe("vor 2 Tagen");
  });
});

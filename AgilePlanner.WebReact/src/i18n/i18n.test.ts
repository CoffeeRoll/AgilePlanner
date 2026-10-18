import { afterAll, describe, expect, it } from "vitest";
import { i18n } from "./index";

// West of UTC, where a calendar day read as an instant is the evening before. Set before anything
// formats, because format.ts caches its formatters and a formatter keeps the zone it was built in.
const zone = process.env.TZ;
process.env.TZ = "America/New_York";
afterAll(() => {
  if (zone === undefined) delete process.env.TZ;
  else process.env.TZ = zone;
});

describe("the i18n instance", () => {
  /**
   * Casing is the catalog's decision: en-US lowercases the type name mid-sentence. Without the
   * formatter, i18next ignores the format and prints "This Epic groups...".
   */
  it("gives the catalog a lowercase formatter", () => {
    expect(i18n.t("cards.editor.typeLocked", { type: "Epic" })).toBe(
      "This epic groups other items, so its type can't be changed.",
    );
  });

  /** An error sends a calendar day as an ISO date, and it reads like every other date in the app. */
  it("gives the catalog a day formatter that keeps the stored day", () => {
    const day = (value: string) => i18n.services.formatter?.format(value, "day", "en-US", {});
    expect(day("2026-10-16")).toBe("Oct 16, 2026");
    expect(day("2026-10-16T00:00:00Z")).toBe("Oct 16, 2026");
    // A range's open end, which apiError.ts passes on as an empty string.
    expect(day("")).toBe("open");
  });
});

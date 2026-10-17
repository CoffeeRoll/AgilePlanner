import { readFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

/**
 * Dates are formatted in the app's locale, never the browser's (Specs/Internationalization.md 5.4).
 *
 * `toLocaleDateString()` with no locale means the BROWSER's locale. That is how every date in the
 * product came to ignore the en-US rule: 32 calls in 19 files, none of which looks wrong in review.
 * So, like the spelling rule in uiLanguage.test.ts, it is held by a test: only format.ts formats.
 */

/**
 * A call that formats in a locale the caller did not choose, or builds its own formatter that
 * could. Numbers too: `n.toLocaleString()` follows the browser exactly as a date does. Lists as
 * well, which have formatList().
 *
 * Not `localeCompare` or `Intl.DisplayNames`. Sorting is a separate question, and the language
 * picker names each language in that language on purpose.
 */
const LOCALE_FORMATTING =
  /\.toLocale(?:Date|Time)?String\(|\bIntl\.(?:DateTimeFormat|NumberFormat|RelativeTimeFormat|ListFormat)\b/;

const SRC = join(import.meta.dirname, ".");
const ALLOWED = new Set(["format.ts"]);

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) return sourceFiles(full);
    return /\.tsx?$/.test(entry) && !/\.test\.tsx?$/.test(entry) ? [full] : [];
  });
}

/**
 * Comments removed and line numbers kept. Files explain in prose why they do not call
 * toLocaleDateString, and a guard that flagged the explanation would teach people to delete it.
 */
const stripComments = (src: string) =>
  src.replace(/\/\*[\s\S]*?\*\//g, (block) => block.replace(/[^\n]/g, "")).replace(/\/\/[^\n]*/g, "");

describe("dates follow the app locale", () => {
  it("formats nothing outside format.ts", () => {
    const files = sourceFiles(SRC);
    // A guard that scans no files passes by finding nothing, so prove it is looking.
    expect(files.length).toBeGreaterThan(50);

    const offences: string[] = [];
    for (const file of files) {
      const relative = file.slice(SRC.length + 1).replace(/\\/g, "/");
      if (ALLOWED.has(relative)) continue;
      stripComments(readFileSync(file, "utf8"))
        .split(/\r?\n/)
        .forEach((line, i) => {
          if (LOCALE_FORMATTING.test(line)) offences.push(`${relative}:${i + 1}  ${line.trim()}`);
        });
    }

    expect(
      offences,
      "These format in the browser's locale instead of the app's. Use formatDate from format.ts:\n" +
        offences.join("\n"),
    ).toEqual([]);
  });

  /** The pattern is the whole guard, so what it does and does not match is pinned. */
  it("catches the browser-locale forms and nothing else", () => {
    expect(LOCALE_FORMATTING.test("new Date(card.createdAt).toLocaleDateString()")).toBe(true);
    expect(LOCALE_FORMATTING.test('d.toLocaleDateString(undefined, { month: "short" })')).toBe(true);
    expect(LOCALE_FORMATTING.test("new Date(c.createdAt).toLocaleString()")).toBe(true);
    expect(LOCALE_FORMATTING.test("at.toLocaleTimeString()")).toBe(true);
    expect(LOCALE_FORMATTING.test("total.toLocaleString()")).toBe(true);
    expect(LOCALE_FORMATTING.test('new Intl.DateTimeFormat("en-US")')).toBe(true);
    expect(LOCALE_FORMATTING.test("Intl.NumberFormat(undefined, opts)")).toBe(true);
    expect(LOCALE_FORMATTING.test('new Intl.ListFormat("en", { type: "unit" })')).toBe(true);

    expect(LOCALE_FORMATTING.test('formatDate(card.createdAt, "dateTime")')).toBe(false);
    expect(LOCALE_FORMATTING.test("a.name.localeCompare(b.name)")).toBe(false);
    expect(LOCALE_FORMATTING.test('new Intl.DisplayNames([tag], { type: "language" })')).toBe(false);
  });

  it("does not read comments", () => {
    expect(stripComments("// never toLocaleDateString() here\nconst a = 1;")).toBe("\nconst a = 1;");
    expect(stripComments("/* toLocaleString()\n */\nx")).toBe("\n\nx");
  });
});

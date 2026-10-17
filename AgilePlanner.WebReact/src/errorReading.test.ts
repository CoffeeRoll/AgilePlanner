import { readFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

/**
 * Every error is read through apiErrorMessage (Specs/Internationalization.md 8.3, step 1).
 *
 * An RTK Query rejection is `{ status, data }`, never an Error, and since the API moved to
 * ProblemDetails its `data` is an object. So `e instanceof Error ? e.message : ...` replaced the
 * server's message with a generic one, and reading `data` as a string handed React an object to
 * render, which crashes the page. apiError.ts is the one place that knows the shapes. Phase 5
 * teaches it error codes, which only reaches the screen if nothing reads an error around it.
 */
const READS_AROUND = /\binstanceof Error\s*\?|\bas \{\s*data\?:/;

const SRC = join(import.meta.dirname, ".");
const ALLOWED = new Set(["apiError.ts"]);

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) return sourceFiles(full);
    return /\.tsx?$/.test(entry) && !/\.test\.tsx?$/.test(entry) ? [full] : [];
  });
}

/** Comments removed and line numbers kept, so a file may explain the rule without breaking it. */
const stripComments = (src: string) =>
  src.replace(/\/\*[\s\S]*?\*\//g, (block) => block.replace(/[^\n]/g, "")).replace(/\/\/[^\n]*/g, "");

describe("errors are read one way", () => {
  it("reads no error by hand outside apiError.ts", () => {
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
          if (READS_AROUND.test(line)) offences.push(`${relative}:${i + 1}  ${line.trim()}`);
        });
    }

    expect(
      offences,
      "These read an error by hand. Use apiErrorMessage(e, fallback) from apiError.ts:\n" + offences.join("\n"),
    ).toEqual([]);
  });

  /** The pattern is the whole guard, so what it does and does not match is pinned. */
  it("catches the hand-rolled forms and nothing else", () => {
    expect(READS_AROUND.test('setError(e instanceof Error ? e.message : t("common.error"))')).toBe(true);
    expect(READS_AROUND.test("setError((e as { data?: string })?.data || fallback)")).toBe(true);
    expect(READS_AROUND.test("(error as { data?: { message?: string } })?.data?.message")).toBe(true);
    expect(READS_AROUND.test("const data = (e as { data?: unknown })?.data;")).toBe(true);

    expect(READS_AROUND.test("setError(apiErrorMessage(e, fallback))")).toBe(false);
    expect(READS_AROUND.test("if (value instanceof Error) throw value;")).toBe(false);
  });
});

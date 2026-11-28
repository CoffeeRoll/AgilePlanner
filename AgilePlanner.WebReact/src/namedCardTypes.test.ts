import { readFileSync, readdirSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";

/**
 * No page asks which built-in type a card is: it asks what the type does, which every card and type
 * carries from the server (Specs/CardHierarchy.md, "No types in code"). `CardType` stays as the
 * names of the seeded ids, for the plugin contract, and is compared nowhere.
 */

const SRC = import.meta.dirname;
const NAMED = /\bCardType\.(Task|Bug|Story|Epic|Feature|ProgramEpic|Milestone|Subtask)\b/;

function files(dir: string, tests: boolean): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) return files(full, tests);
    const isTest = /\.test\.tsx?$/.test(entry);
    return /\.tsx?$/.test(entry) && isTest === tests ? [full] : [];
  });
}

const matches = (list: string[]) =>
  list.flatMap((file) =>
    readFileSync(file, "utf8")
      .split(/\r?\n/)
      .flatMap((line, i) => (NAMED.test(line) ? [`${relative(SRC, file)}:${i + 1}: ${line.trim()}`] : [])),
  );

describe("built-in card types", () => {
  it("are named by no page", () => {
    const sources = files(SRC, false);
    expect(sources.length).toBeGreaterThan(100);
    expect(matches(sources), "Ask what the type does (cardKinds.ts, hierarchy.ts) instead:").toEqual([]);
  });

  /** A scan that matches nothing passes whatever it reads. Tests still build fixtures by name. */
  it("are found by the pattern where tests still name them", () => {
    expect(matches(files(SRC, true)).length).toBeGreaterThan(0);
  });
});

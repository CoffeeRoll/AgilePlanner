import { describe, expect, it } from "vitest";
import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

/**
 * A plugin may import from `@agileplanner/plugin-sdk` and from its own folder. Nothing else.
 *
 * This is the phase-1 acceptance criterion from Specs/FrontendPlugins.md, kept honest by a
 * test rather than a convention. Plugins are going to move into their own repository, where a
 * relative path into core simply will not resolve — and the failure would arrive at the worst
 * possible moment, in the middle of the move, attributed to the move. Better to fail here, on
 * the commit that adds the import, while core is still one directory away.
 *
 * There is no linter in this project to express it as a rule, and adding one for a single
 * constraint would be heavier than this.
 */
const PLUGINS_DIR = fileURLToPath(new URL("../plugins", import.meta.url));

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) {
      return sourceFiles(full);
    }
    return /\.tsx?$/.test(entry) ? [full] : [];
  });
}

/** Every module specifier in `from "…"` and `import("…")`. */
function importedModules(source: string): string[] {
  return [...source.matchAll(/(?:from|import)\s*\(?\s*"([^"]+)"/g)].map((m) => m[1]);
}

describe("frontend plugin boundary", () => {
  const files = sourceFiles(PLUGINS_DIR);

  it("finds the plugin sources it is meant to be guarding", () => {
    // Guards the guard: a rename that empties this list would make every assertion below
    // vacuously pass.
    expect(files.length).toBeGreaterThan(5);
  });

  it.each(files)("%s reaches no further than the SDK", (file) => {
    const escaping = importedModules(readFileSync(file, "utf-8")).filter((m) => m.startsWith(".."));

    expect(
      escaping,
      `${file} imports ${escaping.join(", ")} from outside its plugin. Import it from ` +
        `"@agileplanner/plugin-sdk" instead — and if the SDK does not export it yet, that is ` +
        `the decision to make: adding it to the SDK is adding it to the plugin contract.`,
    ).toEqual([]);
  });
});

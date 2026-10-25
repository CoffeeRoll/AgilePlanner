import { readFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

/**
 * Every page of a project lives under /projects/:projectId (AP-29).
 *
 * The board was the exception, at /boards/:boardId: the one project page whose URL named no
 * project, so it read differently from its neighbors and the shell had to fetch the board to know
 * which project's menu to show. These hold the rule for the next page too.
 */
const SRC = import.meta.dirname;
const app = readFileSync(join(SRC, "App.tsx"), "utf8");

/** Pages that belong to the app rather than to one project. */
const APP_PAGES = new Set(["/", "/projects", "/search", "/cards/:cardRef", "/profile", "/system", "/system/plugins", "*"]);

/** Comments removed and line numbers kept, so a file may name the old address in prose. */
const stripComments = (src: string) =>
  src.replace(/\/\*[\s\S]*?\*\//g, (block) => block.replace(/[^\n]/g, "")).replace(/\/\/[^\n]*/g, "");

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) return sourceFiles(full);
    return /\.tsx?$/.test(entry) && !/\.(test|d)\.tsx?$/.test(entry) ? [full] : [];
  });
}

describe("the app's routes", () => {
  it("put every page that is not the app's own under its project", () => {
    const paths = [...app.matchAll(/<Route\s+(?:key=\{[^}]*\}\s+)?path=(?:"([^"]*)"|\{`([^`]*)`\})/g)].map(
      (m) => m[1] ?? m[2],
    );
    // A scan that finds no routes passes; this says it found them.
    expect(paths.length).toBeGreaterThan(20);

    const stray = paths.filter((p) => !APP_PAGES.has(p) && !p.startsWith("/projects/:projectId"));
    expect(stray, `Project pages belong under /projects/:projectId:\n${stray.join("\n")}`).toEqual([]);
  });

  it("serve the board under its project", () => {
    expect(app).toContain('path="/projects/:projectId/board"');
  });

  /** A link built by hand to the old address would now land on the catch-all and go home. */
  it("link nowhere at the board's old address", () => {
    const old = sourceFiles(SRC).flatMap((file) =>
      stripComments(readFileSync(file, "utf8"))
        .split(/\r?\n/)
        .flatMap((line, i) => (/["'`]\/boards\//.test(line) ? [`${file.slice(SRC.length + 1)}:${i + 1}  ${line.trim()}`] : [])),
    );
    expect(old, `Links to /boards/; use projectBoardPath:\n${old.join("\n")}`).toEqual([]);
  });
});

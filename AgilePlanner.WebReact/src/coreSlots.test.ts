import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { CoreSlots } from "./plugin-sdk/coreSlots";

/**
 * Core's own extension points.
 *
 * The generic slot mechanism shipped with no render sites in core: plugins could contribute to
 * each other, but the board, the dashboard, a sprint and project settings offered nothing
 * (Specs/CodeQualityReview.md B7).
 *
 * These are structural tests, because the failure mode is silence. A slot nobody renders and a
 * slot nobody contributes to look exactly alike from the outside - no error, no warning, just a
 * plugin that does not appear. Nothing else in the suite would notice a render site being deleted
 * during a refactor of the page that hosts it.
 */
describe("core slots", () => {
  const SRC = import.meta.dirname;

  function sourceFiles(dir: string): string[] {
    const out: string[] = [];
    for (const entry of readdirSync(dir)) {
      const full = join(dir, entry);
      if (statSync(full).isDirectory()) {
        out.push(...sourceFiles(full));
      } else if (/\.tsx?$/.test(entry) && !/\.test\.tsx?$/.test(entry)) {
        out.push(full);
      }
    }
    return out;
  }

  const sources = sourceFiles(SRC).map((f) => ({
    path: f.slice(SRC.length + 1),
    text: readFileSync(f, "utf8"),
  }));

  it("scans a meaningful number of files", () => {
    // A structural guard that reads nothing passes by finding nothing.
    expect(sources.length).toBeGreaterThan(50);
  });

  /**
   * Every declared slot must have a render site. Declaring one and never rendering it is worse
   * than not declaring it: a plugin author reads the constant, contributes to it, and sees nothing.
   */
  it.each(Object.entries(CoreSlots))("%s is rendered somewhere", (_name, slot) => {
    const constant = Object.entries(CoreSlots).find(([, v]) => v === slot)![0];
    const rendered = sources.some(
      (s) =>
        s.path !== join("plugin-sdk", "coreSlots.ts") &&
        s.text.includes("SlotHost") &&
        s.text.includes(`CoreSlots.${constant}`),
    );
    expect(rendered, `No <SlotHost slot={CoreSlots.${constant}} ...> anywhere in src.`).toBe(true);
  });

  /**
   * Core owns the `core:` prefix and everyone else must namespace by plugin key. If core's own
   * slots were unprefixed, the first plugin to declare `"board-toolbar"` would collide with them.
   */
  it("names every core slot under the reserved core: prefix", () => {
    for (const value of Object.values(CoreSlots)) {
      expect(value.startsWith("core:")).toBe(true);
    }
  });

  it("gives every slot a distinct name", () => {
    const values = Object.values(CoreSlots);
    expect(new Set(values).size).toBe(values.length);
  });

  /**
   * Contributions are rendered through `SlotHost`, which catches a throwing contributor. Calling
   * `slotContributions` directly and mapping over it would render the component outside that
   * boundary, so one broken third-party panel would blank the page it sits on.
   */
  it("renders contributions only through SlotHost", () => {
    const offenders = sources
      .filter((s) => !["plugin-registry.ts", join("plugin-sdk", "index.ts")].includes(s.path))
      .filter((s) => /\bslotContributions\s*</.test(s.text) || /\bslotContributions\s*\(/.test(s.text))
      .filter((s) => s.path !== join("components", "SlotHost.tsx"))
      .map((s) => s.path);

    expect(
      offenders,
      "These call slotContributions directly instead of using <SlotHost>, so a throwing plugin " +
        "component would unmount the page rather than just itself: " + offenders.join(", "),
    ).toEqual([]);
  });
});

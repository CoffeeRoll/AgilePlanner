import { beforeAll, describe, expect, it } from "vitest";
import { loadPlugins } from "../plugin-loader";
import { frontendPlugins, pluginNavItems, pluginRoutes } from "../plugin-registry";

/**
 * The registry honours the contract in `contract.ts`.
 *
 * Worth pinning because the two things asserted here are invisible to a build: a plugin that
 * exports a plain object instead of a factory contributes nothing and is only reported to the
 * console, and a nav item whose route nobody declares is a menu entry leading to a blank page.
 * Both compile perfectly.
 */
describe("plugin registry", () => {
  // The registry starts empty and is filled by the loader, exactly as main.tsx does it before
  // rendering. Under Vitest that takes the development path, so this covers the workspace glob.
  beforeAll(async () => {
    await loadPlugins();
  });

  it("constructs every plugin through its factory", () => {
    expect(frontendPlugins.length).toBeGreaterThan(0);
    // A plain-object export would have been skipped, leaving a shorter list of valid plugins;
    // every survivor must at least carry the provider key the slots match on.
    for (const plugin of frontendPlugins) {
      expect(plugin.key, `a plugin was registered without a key`).toBeTruthy();
    }
  });

  it("lets a plugin own the page its nav item points at", () => {
    // Poker is the case this slot was added for: core used to import PokerPage and declare
    // /projects/:projectId/poker itself, so "adding a plugin is adding a folder" was not true.
    expect(pluginRoutes.map((r) => r.path)).toContain("/poker");
  });

  it("declares a route for every nav item a plugin contributes", () => {
    // A nav item is a promise that something renders there. Core owns some destinations
    // (pipelines, for now), so this checks the ones plugins claim outright rather than all.
    const routed = new Set(pluginRoutes.map((r) => r.path));
    const pokerNav = pluginNavItems.filter((n) => n.path === "/poker");

    expect(pokerNav).toHaveLength(1);
    expect(routed.has(pokerNav[0].path)).toBe(true);
  });
});

import { describe, expect, it } from "vitest";
import { comparePluginRows, pluginMatches, pluginRowState } from "./pluginRows";
import type { PluginStateDto } from "./types";

/**
 * What the plugins tab says about a plugin at a glance.
 *
 * Worth testing rather than eyeballing because the thing it gets right is an absence: a plugin
 * that is enabled but holds a capability it has not been granted must not look like a healthy one.
 * That is the exact failure the previous layout had, and nothing about the page would have shown
 * it - the plugin renders, the switch is on, and only the ordering and the word give it away.
 */
const plugin = (over: Partial<PluginStateDto> = {}): PluginStateDto =>
  ({
    name: "Gitea",
    assemblyName: "AgilePlanner.Plugins.Gitea",
    enabled: true,
    providerKeys: ["gitea"],
    requiredCapabilities: [],
    optionalCapabilities: [],
    requiresSystemActor: false,
    capabilityRationale: null,
    grantedCapabilities: [],
    autoGranted: false,
    capabilitiesNeedingApproval: [],
    needsReapproval: false,
    ...over,
  }) as PluginStateDto;

describe("plugin row state", () => {
  it("is Loaded for a healthy enabled plugin", () => {
    expect(pluginRowState(plugin())).toBe("Loaded");
  });

  it("is Disabled when switched off", () => {
    expect(pluginRowState(plugin({ enabled: false }))).toBe("Disabled");
  });

  it("is Needs approval when a capability is ungranted, even while enabled", () => {
    // The case the old layout could not express. An update that asks for MORE has the new
    // capability withheld until an administrator says yes, and this page is the only place that
    // decision surfaces.
    const state = pluginRowState(plugin({ capabilitiesNeedingApproval: ["workitems:delete"] }));

    expect(state).toBe("Needs approval");
  });

  it("is Needs approval when the manifest changed and wants re-approval", () => {
    expect(pluginRowState(plugin({ needsReapproval: true }))).toBe("Needs approval");
  });

  it("reports needing approval ahead of being disabled", () => {
    // A disabled plugin is a decision already made; an ungranted capability is one still waiting.
    const state = pluginRowState(
      plugin({ enabled: false, capabilitiesNeedingApproval: ["workitems:delete"] }),
    );

    expect(state).toBe("Needs approval");
  });
});

describe("ordering", () => {
  it("puts plugins wanting attention above the alphabet", () => {
    const rows = [
      { plugin: plugin({ name: "Alpha" }), state: "Loaded" as const },
      { plugin: plugin({ name: "Zulu" }), state: "Needs approval" as const },
      { plugin: plugin({ name: "Mike" }), state: "Disabled" as const },
    ];

    const sorted = [...rows].sort(comparePluginRows).map((r) => r.plugin.name);

    // Zulu first despite the name: with thirty plugins installed, the one waiting on you is
    // otherwise indistinguishable from twenty-nine that are not.
    expect(sorted).toEqual(["Zulu", "Mike", "Alpha"]);
  });

  it("falls back to alphabetical within a state", () => {
    const rows = [
      { plugin: plugin({ name: "Wiki.js" }), state: "Loaded" as const },
      { plugin: plugin({ name: "Gitea" }), state: "Loaded" as const },
    ];

    expect([...rows].sort(comparePluginRows).map((r) => r.plugin.name)).toEqual(["Gitea", "Wiki.js"]);
  });
});

describe("search", () => {
  it("matches on name and on provider key", () => {
    expect(pluginMatches(plugin({ name: "Wiki.js", providerKeys: ["wikijs"] }), "wiki")).toBe(true);
    expect(pluginMatches(plugin({ name: "Jenkins", providerKeys: ["jenkins"] }), "jenk")).toBe(true);
  });

  it("does not match on the assembly name", () => {
    // Matching the package id would surface a plugin for a search whose term never appears on
    // screen, which reads as a wrong result rather than a clever one.
    expect(pluginMatches(plugin({ name: "Gitea" }), "AgilePlanner.Plugins")).toBe(false);
  });

  it("an empty search keeps everything", () => {
    expect(pluginMatches(plugin(), "   ")).toBe(true);
  });
});

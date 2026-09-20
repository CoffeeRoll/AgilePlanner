import type { PluginStateDto } from "./types";

/** What a row says about a plugin, in one word. */
export type PluginRowState = "Needs approval" | "Disabled" | "Loaded";

/**
 * Which single word describes this plugin.
 *
 * Deliberately one value rather than a set of chips. The previous layout made the reader assemble
 * the state from a switch position and the absence of a chip, which is why an enabled plugin
 * holding a capability it had not been granted looked exactly like a healthy one.
 *
 * "Needs approval" outranks "Disabled" on purpose: a disabled plugin is a decision somebody already
 * made, an ungranted capability is one still waiting on them. That case is not hypothetical - a
 * plugin whose update asks for MORE has the new capability withheld until an administrator says
 * yes, and this page is the only place that shows it.
 *
 * Failed and Needs restart are deliberately absent: a plugin that failed to load never reaches this
 * endpoint at all, and pending-restart lives on the install API.
 */
export function pluginRowState(plugin: PluginStateDto): PluginRowState {
  if (plugin.capabilitiesNeedingApproval.length > 0 || plugin.needsReapproval) {
    return "Needs approval";
  }
  return plugin.enabled ? "Loaded" : "Disabled";
}

const ORDER: Record<PluginRowState, number> = { "Needs approval": 0, Disabled: 1, Loaded: 2 };

/**
 * Attention first, then alphabetical.
 *
 * Sorting purely by name buries a plugin that wants something at whatever position its name happens
 * to fall, which is the failure this ordering exists to prevent: with thirty plugins installed, the
 * one waiting on you is otherwise indistinguishable from twenty-nine that are not.
 */
export function comparePluginRows(
  a: { plugin: PluginStateDto; state: PluginRowState },
  b: { plugin: PluginStateDto; state: PluginRowState },
): number {
  return ORDER[a.state] - ORDER[b.state] || a.plugin.name.localeCompare(b.plugin.name);
}

/** Whether a row survives the search box: name or any provider key. */
export function pluginMatches(plugin: PluginStateDto, query: string): boolean {
  const needle = query.trim().toLowerCase();
  if (needle.length === 0) {
    return true;
  }
  return (
    plugin.name.toLowerCase().includes(needle) ||
    plugin.providerKeys.some((key) => key.toLowerCase().includes(needle))
  );
}

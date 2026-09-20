import type {
  FrontendPlugin,
  PluginRoute,
  ProjectNavItem,
  ProviderChipColor,
  RequirementTabExtension,
  SlotEntry,
} from "@agileplanner/plugin-sdk";

/**
 * The frontend plugin registry: what plugins have contributed, in the shape each slot consumes.
 *
 * Every collection here is FILLED IN by `registerPlugins`, not computed at import. Discovery is
 * asynchronous now - in production the app fetches a manifest and imports bundles over the
 * network (see plugin-loader.ts) - and an exported `const` computed at module scope cannot
 * represent something that is not known yet.
 *
 * They are filled in place rather than reassigned, which is the reason none of the consumers had
 * to change: `import { pluginNavItems }` binds to the array, and every consumer reads it during
 * render, which happens after loading. Reassigning the bindings would leave each consumer holding
 * the empty array it imported.
 */

/**
 * Plugins that loaded and constructed successfully, in a deterministic order.
 *
 * Nothing in the app reads this - every slot consumes one of the derived collections below. It is
 * exported because it is the natural handle for "what is actually loaded", which is what a
 * diagnostic or a future plugin-facing API would want, and because registerPlugins builds it
 * anyway. Not load-bearing: deleting it would break nothing today.
 */
export const frontendPlugins: FrontendPlugin[] = [];

/** Chip colors contributed by plugins, keyed by provider key. */
export const pluginChipColors: Record<string, ProviderChipColor> = {};

/** Requirement-editor body views contributed by plugins. */
export const requirementTabs: RequirementTabExtension[] = [];

/** Requirement-editor header actions contributed by plugins. */
export const requirementActions: { key: string; Action: NonNullable<FrontendPlugin["RequirementAction"]> }[] = [];

/** Card-editor actions contributed by plugins. */
export const cardActions: { key: string; Action: NonNullable<FrontendPlugin["CardAction"]> }[] = [];

/**
 * Contributions to named extension points, grouped by slot name.
 *
 * Core does not know what any of these names mean, which is the point: a plugin that owns a
 * surface reads its own slot and renders what it finds. The two entries that used to live here by
 * name (pipeline actions and step pickers) were core carrying one plugin's vocabulary so another
 * plugin could extend it.
 */
const slotContributionsByName = new Map<string, SlotEntry[]>();

/**
 * Everything contributed to one extension point, in render order.
 *
 * The generic is the caller's assertion about its own slot: the owner defined the context, so it
 * is the only party that can name the type. Core never inspects it.
 */
export function slotContributions<TContext = unknown>(slot: string): SlotEntry<TContext>[] {
  return (slotContributionsByName.get(slot) ?? []) as SlotEntry<TContext>[];
}

/** Per-stage "add step" pickers contributed by plugins. */

/** Project-nav menu items contributed by plugins, sorted by their declared order. */
export const pluginNavItems: ProjectNavItem[] = [];

/** Pages owned by plugins, rendered inside the project layout. */
export const pluginRoutes: PluginRoute[] = [];

/**
 * Publishes a set of constructed plugins into the slots above.
 *
 * Replaces rather than appends, so calling it twice is a reload and not a duplication - which
 * matters because a failed load followed by a retry must not leave two of everything.
 */
export function registerPlugins(plugins: FrontendPlugin[]): void {
  const fill = <T>(target: T[], items: T[]) => {
    target.length = 0;
    target.push(...items);
  };

  fill(frontendPlugins, plugins);

  for (const key of Object.keys(pluginChipColors)) delete pluginChipColors[key];
  for (const plugin of plugins) {
    if (plugin.chipColor) pluginChipColors[plugin.key] = plugin.chipColor;
  }

  fill(requirementTabs, plugins.flatMap((p) => (p.requirementTab ? [p.requirementTab] : [])));
  fill(
    requirementActions,
    plugins.flatMap((p) => (p.RequirementAction ? [{ key: p.key, Action: p.RequirementAction }] : [])),
  );
  fill(cardActions, plugins.flatMap((p) => (p.CardAction ? [{ key: p.key, Action: p.CardAction }] : [])));
  // Rebuilt wholesale, like every other slot above: a reload must not leave two of everything.
  slotContributionsByName.clear();
  const contributions = plugins.flatMap((p) =>
    (p.slots ?? []).map((c) => ({ pluginKey: p.key, ...c })),
  );
  for (const c of contributions) {
    const entries = slotContributionsByName.get(c.slot) ?? [];
    entries.push({ key: c.pluginKey, Component: c.Component });
    slotContributionsByName.set(c.slot, entries);
  }
  // Sorted after grouping so `order` is comparable within a slot rather than across all of them.
  for (const [slot, entries] of slotContributionsByName) {
    const orderOf = (key: string) =>
      contributions.find((c) => c.pluginKey === key && c.slot === slot)?.order ?? 100;
    entries.sort((a, b) => orderOf(a.key) - orderOf(b.key));
  }
  fill(pluginNavItems, plugins.flatMap((p) => p.navItems ?? []).sort((a, b) => a.order - b.order));
  fill(pluginRoutes, plugins.flatMap((p) => p.routes ?? []));
}

import { createElement, type ComponentType } from "react";
import type {
  FrontendPlugin,
  PluginRoute,
  ProjectNavItem,
  ProviderChipColor,
  RequirementTabExtension,
  SlotEntry,
} from "@agileplanner/plugin-sdk";
import { PluginNamespace } from "./plugin-sdk/text";
import { useIsPhone } from "./hooks/useIsPhone";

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
 * A constructed plugin, and the namespace its translations load into: its package id
 * (AgilePlanner.Plugins/Specs/Internationalization.md 2.1).
 */
export interface RegisteredPlugin {
  plugin: FrontendPlugin;
  namespace: string;
}

/**
 * A plugin's component inside its plugin's scope, which is where useTranslation and Trans find
 * the plugin's own catalog.
 */
function scoped<P extends object>(namespace: string, Contributed: ComponentType<P>): ComponentType<P> {
  const Scoped = (props: P) =>
    createElement(PluginNamespace.Provider, { value: namespace }, createElement(Contributed, props));
  Scoped.displayName = `PluginScope(${namespace})`;
  return Scoped;
}

/**
 * A component of a plugin that stays off phones (`hideOnPhone`, Specs/MobileLayout.md D12):
 * nothing on a phone, and the component everywhere else.
 */
function offPhones<P extends object>(Contributed: ComponentType<P>): ComponentType<P> {
  const OffPhones = (props: P) => (useIsPhone() ? null : createElement(Contributed, props));
  OffPhones.displayName = `OffPhones(${Contributed.displayName ?? "Component"})`;
  return OffPhones;
}

/**
 * A requirement view of a plugin that stays off phones: never shown on one. Both hooks run on
 * every render, so the editor's hook order does not change with the screen.
 */
function presenceOffPhones(usePresence: RequirementTabExtension["usePresence"]): RequirementTabExtension["usePresence"] {
  return function usePresenceOffPhones(ctx) {
    const isPhone = useIsPhone();
    const presence = usePresence(ctx);
    return isPhone ? { show: false, preferred: false } : presence;
  };
}

/**
 * A label a plugin gave as text or as a function, as text now. Called while rendering, so a
 * function's label follows a change of language.
 */
export const labelOf = (label: string | (() => string)): string => (typeof label === "function" ? label() : label);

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
 * surface reads its own slot and renders what it finds. A slot named here (pipeline actions, say)
 * would be core carrying one plugin's vocabulary so another plugin could extend it.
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
export function registerPlugins(loaded: readonly RegisteredPlugin[]): void {
  const fill = <T>(target: T[], items: T[]) => {
    target.length = 0;
    target.push(...items);
  };

  const plugins = loaded.map((l) => l.plugin);
  fill(frontendPlugins, plugins);

  for (const key of Object.keys(pluginChipColors)) delete pluginChipColors[key];
  for (const plugin of plugins) {
    if (plugin.chipColor) pluginChipColors[plugin.key] = plugin.chipColor;
  }

  // Every component a plugin contributes is wrapped in its plugin's scope here, once, so no render
  // site has to remember to, and a component rendered inside another plugin's page still reads
  // its own catalog. A plugin that stays off phones has each one wrapped once more, to render
  // nothing on a phone.
  const wrap = <P extends object>(p: FrontendPlugin, namespace: string, Contributed: ComponentType<P>) => {
    const inScope = scoped(namespace, Contributed);
    return p.hideOnPhone ? offPhones(inScope) : inScope;
  };
  fill(
    requirementTabs,
    loaded.flatMap(({ plugin: p, namespace }) =>
      p.requirementTab
        ? [
            {
              ...p.requirementTab,
              usePresence: p.hideOnPhone ? presenceOffPhones(p.requirementTab.usePresence) : p.requirementTab.usePresence,
              View: wrap(p, namespace, p.requirementTab.View),
            },
          ]
        : [],
    ),
  );
  fill(
    requirementActions,
    loaded.flatMap(({ plugin: p, namespace }) =>
      p.RequirementAction ? [{ key: p.key, Action: wrap(p, namespace, p.RequirementAction) }] : [],
    ),
  );
  fill(
    cardActions,
    loaded.flatMap(({ plugin: p, namespace }) => (p.CardAction ? [{ key: p.key, Action: wrap(p, namespace, p.CardAction) }] : [])),
  );

  // Rebuilt wholesale, like every other slot above: a reload must not leave two of everything.
  slotContributionsByName.clear();
  const contributions = loaded.flatMap(({ plugin: p, namespace }) =>
    (p.slots ?? []).map((c) => ({ pluginKey: p.key, ...c, Component: wrap(p, namespace, c.Component) })),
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

  // A plugin that stays off phones marks each of its menu items and pages, which the menu and the
  // routes treat as they treat one marked alone.
  fill(
    pluginNavItems,
    plugins
      .flatMap((p) => (p.navItems ?? []).map((item) => (p.hideOnPhone ? { ...item, hideOnPhone: true } : item)))
      .sort((a, b) => a.order - b.order),
  );
  fill(
    pluginRoutes,
    loaded.flatMap(({ plugin: p, namespace }) =>
      (p.routes ?? []).map((route) => ({
        ...route,
        hideOnPhone: route.hideOnPhone || p.hideOnPhone,
        Component: scoped(namespace, route.Component),
      })),
    ),
  );
}

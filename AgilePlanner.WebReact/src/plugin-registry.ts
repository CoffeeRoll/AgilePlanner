import type {
  FrontendPlugin,
  FrontendPluginFactory,
  PluginRoute,
  ProjectNavItem,
  ProviderChipColor,
  RequirementTabExtension,
} from "@agileplanner/plugin-sdk";

/**
 * The frontend plugin registry. Every plugin project's `web/src/index.tsx` default export is
 * discovered at startup via Vite's glob import — adding a plugin is adding a directory, no
 * core edits. The list is sorted by path so plugin (and therefore hook) order is deterministic.
 *
 * Discovery is still build-time. When it becomes a runtime fetch of remote bundles
 * (Specs/FrontendPlugins.md phase 4) only the two lines below change: everything downstream
 * consumes `frontendPlugins`, which is why the slots did not have to know.
 */
const modules = import.meta.glob<{ default: FrontendPluginFactory }>(
  // Every plugin lives beside its backend project. Relative to this file, ../.. is the
  // repository root.
  "../../AgilePlanner.Plugins.*/web/src/index.tsx",
  { eager: true },
);

/**
 * The plugin's id, from its project directory:
 *   ../../AgilePlanner.Plugins.PlanningPoker/web/src/index.tsx -> planningpoker
 *
 * Once discovery is a runtime fetch the id comes from the manifest instead and this goes away.
 */
function pluginIdFromPath(path: string): string {
  return /AgilePlanner\.Plugins\.([^/]+)\/web\//.exec(path)?.[1].toLowerCase() ?? path;
}

/**
 * Each plugin is CONSTRUCTED with a host handle scoped to it. The id comes from the folder
 * name, which is the same string the manifest will carry once plugins are packaged — so the
 * scoping survives the move to runtime loading rather than being a local convention.
 */
export const frontendPlugins: FrontendPlugin[] = Object.keys(modules)
  .sort()
  .map((path) => {
    const factory = modules[path].default;
    if (typeof factory !== "function") {
      // A plugin that still exports a plain object. Loud, because it will silently contribute
      // nothing otherwise, and skipped, because one bad plugin must not take the app down.
      console.error(`Plugin ${path} does not default-export a factory; skipping.`);
      return null;
    }
    return factory({ id: pluginIdFromPath(path) });
  })
  .filter((p): p is FrontendPlugin => Boolean(p));

/** Chip colors contributed by plugins, keyed by provider key. */
export const pluginChipColors: Record<string, ProviderChipColor> = Object.fromEntries(
  frontendPlugins.filter((p) => p.chipColor).map((p) => [p.key, p.chipColor as ProviderChipColor]),
);

/** Requirement-editor body views contributed by plugins (static order). */
export const requirementTabs: RequirementTabExtension[] = frontendPlugins
  .filter((p) => p.requirementTab)
  .map((p) => p.requirementTab as RequirementTabExtension);

/** Requirement-editor header actions contributed by plugins (static order). */
export const requirementActions = frontendPlugins
  .filter((p) => p.RequirementAction)
  .map((p) => ({ key: p.key, Action: p.RequirementAction as NonNullable<FrontendPlugin["RequirementAction"]> }));

/** Card-editor actions contributed by plugins (static order). */
export const cardActions = frontendPlugins
  .filter((p) => p.CardAction)
  .map((p) => ({ key: p.key, Action: p.CardAction as NonNullable<FrontendPlugin["CardAction"]> }));

/** Pipeline-editor header actions contributed by plugins (static order). */
export const pipelineActions = frontendPlugins
  .filter((p) => p.PipelineAction)
  .map((p) => ({ key: p.key, Action: p.PipelineAction as NonNullable<FrontendPlugin["PipelineAction"]> }));

/** Per-stage "add step" pickers contributed by plugins (static order). */
export const pipelineStepPickers = frontendPlugins
  .filter((p) => p.PipelineStepPicker)
  .map((p) => ({ key: p.key, Picker: p.PipelineStepPicker as NonNullable<FrontendPlugin["PipelineStepPicker"]> }));

/** Project-nav menu items contributed by plugins, sorted by their declared order. */
export const pluginNavItems: ProjectNavItem[] = frontendPlugins
  .flatMap((p) => p.navItems ?? [])
  .sort((a, b) => a.order - b.order);

/** Pages owned by plugins, rendered inside the project layout. */
export const pluginRoutes: PluginRoute[] = frontendPlugins.flatMap((p) => p.routes ?? []);

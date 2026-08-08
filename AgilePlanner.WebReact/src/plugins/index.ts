import type { FrontendPlugin, ProjectNavItem, ProviderChipColor, RequirementTabExtension } from "@agileplanner/plugin-sdk";

/**
 * The frontend plugin registry. Every `./<plugin>/index.tsx` default export is discovered at
 * startup via Vite's glob import — adding a plugin is adding a folder, no core edits. The
 * list is sorted by path so plugin (and therefore hook) order is deterministic.
 */
const modules = import.meta.glob<{ default: FrontendPlugin }>("./*/index.tsx", { eager: true });

export const frontendPlugins: FrontendPlugin[] = Object.keys(modules)
  .sort()
  .map((path) => modules[path].default)
  .filter(Boolean);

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

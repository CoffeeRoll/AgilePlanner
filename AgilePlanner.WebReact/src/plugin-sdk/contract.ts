import type { ComponentType, ReactElement } from "react";
import type { CardDto, PipelineDto, ProjectDto, RequirementDto } from "../types";
import type { PipelineStep } from "../pipelines/jenkinsfile";

export type ProviderChipColor = "primary" | "secondary" | "success" | "info" | "warning" | "error" | "default";

/** Context handed to requirement-editor extension slots. */
export interface RequirementSlotContext {
  requirement: RequirementDto;
  canEdit: boolean;
}

/** Context handed to card-editor extension slots (e.g. gitea's "Create branch"). */
export interface CardSlotContext {
  card: CardDto;
  canEdit: boolean;
}

/** Context handed to pipeline-editor extension slots (e.g. jenkins' "Run"). */
export interface PipelineSlotContext {
  pipeline: PipelineDto;
  canEdit: boolean;
}

/** Context handed to visual-pipeline-editor step pickers: call onInsert to append steps to
 * the current stage (e.g. gitea's "clone repository" step). */
export interface PipelineStepPickerContext {
  projectId: number;
  onInsert: (steps: PipelineStep[]) => void;
}

/**
 * A project-scoped navigation menu item contributed by a plugin. Core items carry orders
 * 10, 20, 30 … so a plugin can slot anywhere between them; items render sorted by order.
 */
export interface ProjectNavItem {
  label: string;
  /** Instantiated icon element (e.g. <RocketLaunchIcon fontSize="small" />). */
  icon: ReactElement;
  /** Path relative to the project base, e.g. "/pipelines" → /projects/{id}/pipelines. */
  path: string;
  /** Sort position among nav items (core items use 10, 20, … 120). */
  order: number;
  /** Optional visibility check (e.g. behind a project feature flag). Defaults to visible. */
  isVisible?: (project: ProjectDto) => boolean;
}

/** An extra body view for the requirements editor (rendered as a toggle next to
 * Write/Preview — e.g. the wikijs plugin's live "Wiki page" tab). */
export interface RequirementTabExtension {
  /** Stable view-mode id (must not collide with "write"/"preview"). */
  id: string;
  label: string;
  /**
   * Availability hook, called on every editor render. Plugin order is static (module-level
   * registry), so calling this in a loop keeps React's hook order stable.
   * `show` renders the toggle; `preferred` makes it the default view when it appears.
   */
  usePresence: (ctx: RequirementSlotContext) => { show: boolean; preferred: boolean };
  View: ComponentType<RequirementSlotContext>;
}

/**
 * A frontend plugin module: drop a folder with an `index.tsx` default-exporting one of these
 * under `src/plugins/` and it is auto-registered at startup — no core edits. Each plugin
 * decorates its backend provider (chip color) and may contribute UI slots.
 */
export interface FrontendPlugin {
  /** The backend provider key this plugin decorates (e.g. "gitea"). */
  key: string;

  /** Chip color for references from this provider. */
  chipColor?: ProviderChipColor;

  /** Header action in the requirements editor (e.g. "Edit on Wiki.js"). */
  RequirementAction?: ComponentType<RequirementSlotContext>;

  /** Extra body view in the requirements editor. */
  requirementTab?: RequirementTabExtension;

  /** Action in the card editor's footer (e.g. gitea's "Create branch"). The component
   * decides its own visibility (typically: its provider present for the card's project). */
  CardAction?: ComponentType<CardSlotContext>;

  /** Action in the pipeline editor's header (e.g. jenkins' "Run"). */
  PipelineAction?: ComponentType<PipelineSlotContext>;

  /** Extra "add step" control per stage in the visual pipeline editor. */
  PipelineStepPicker?: ComponentType<PipelineStepPickerContext>;

  /** Project-nav menu items owned by this plugin (e.g. the pipelines plugin's "Pipelines"). */
  navItems?: ProjectNavItem[];
}

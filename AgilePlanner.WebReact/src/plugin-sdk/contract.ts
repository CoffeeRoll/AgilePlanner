import type { ComponentType, ReactElement } from "react";
import type { CardDto, PipelineDto, ProjectDto, RequirementDto } from "../types";

/**
 * The major version of this contract, which the app compares against each plugin manifest's
 * `sdk` range before importing its bundle.
 *
 * A major is the promise that everything below keeps working. Once plugins ship separately they
 * are built against a version of this file rather than THIS file, so a plugin can outlive the
 * app it was built for - and the failure, without this check, is a TypeError from somewhere
 * inside the plugin's own render, which reads as the plugin being broken.
 *
 * Raise it when something here changes in a way an existing plugin would not survive.
 */
export const SDK_MAJOR = 1;

/**
 * One step in a pipeline stage.
 *
 * Contract rather than Jenkins-internal, because it is the payload of the step-picker slot
 * below and the gitea plugin contributes one ("clone from Gitea"). The Jenkinsfile grammar
 * built on top of this - stages, parsing, generation - belongs to the Jenkins plugin.
 */
export interface PipelineStep {
  type: "sh" | "echo" | "checkout" | "custom";
  /** Shell command, echo message, or the raw line for custom steps ("" for checkout). */
  text: string;
}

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
 * 10, 20, 30 ... so a plugin can slot anywhere between them; items render sorted by order.
 */
export interface ProjectNavItem {
  label: string;
  /** Instantiated icon element (e.g. <RocketLaunchIcon fontSize="small" />). */
  icon: ReactElement;
  /** Path relative to the project base, e.g. "/pipelines" -> /projects/{id}/pipelines. */
  path: string;
  /** Sort position among nav items (core items use 10, 20, ... 120). */
  order: number;
  /** Optional visibility check (e.g. behind a project feature flag). Defaults to visible. */
  isVisible?: (project: ProjectDto) => boolean;
}

/** An extra body view for the requirements editor (rendered as a toggle next to
 * Write/Preview - e.g. the wikijs plugin's live "Wiki page" tab). */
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
 * A page a plugin owns, rendered inside the project layout at `/projects/{id}{path}`.
 *
 * A plugin that contributes a `navItems` entry pointing at `/poker` also contributes the route
 * that renders it - before this existed the menu item was the plugin's and the route was
 * core's, which meant core imported the plugin's page and "adding a plugin is adding a folder"
 * was not quite true.
 */
export interface PluginRoute {
  /** Project-relative, matching ProjectNavItem.path - "/poker" -> /projects/{id}/poker. */
  path: string;
  /** Rendered inside the project layout. Lazy it yourself if it is heavy. */
  Component: ComponentType;
}

/**
 * What the host hands a plugin when it constructs it.
 *
 * Deliberately an object rather than a set of imports: it is what lets the host give each
 * plugin something SCOPED to that plugin - its settings, later its logger and its endpoint
 * namespace - without the plugin naming itself every time it asks. Adding to this is how the
 * host offers plugins more, without another change to how a plugin is declared.
 */
export interface PluginHost {
  /** The plugin's own id, as declared in its manifest. Scopes anything the host looks up. */
  id: string;
}

/**
 * A frontend plugin module: drop a folder with an `index.tsx` under `src/plugins/` whose
 * default export is a FACTORY taking the host and returning one of these. It is auto-registered
 * at startup - no core edits. Each plugin decorates its backend provider (chip color) and may
 * contribute UI slots.
 *
 * The factory shape matters more than it looks. A plain object could only reach host services
 * by importing them and re-stating its own identity at each call; a factory means the host
 * constructs the plugin already scoped to it. It is also the seam that survives plugins moving
 * out of this repo, where "import the host" stops being a thing a plugin can do.
 */
export type FrontendPluginFactory = (host: PluginHost) => FrontendPlugin;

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

  /** Pages owned by this plugin, typically the destinations of its navItems. */
  routes?: PluginRoute[];
}

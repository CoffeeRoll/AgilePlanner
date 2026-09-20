/**
 * The extension points core itself offers, and the context each one hands its contributors.
 *
 * The generic slot mechanism landed without any render sites in core: plugins could contribute to
 * each other (`jenkins:pipeline-action`), but core's own screens offered nothing
 * (Specs/CodeQualityReview.md B7). The places a plugin most obviously wants to appear - the board,
 * the dashboard, a sprint, project settings - had no way in, so "extensible" stopped at the pages
 * a plugin owned outright.
 *
 * Named without a plugin prefix precisely because core owns them. Everything else must namespace
 * itself (`"jenkins:pipeline-action"`); these four are the reserved set, and that is the whole
 * reason the naming convention exists.
 *
 * **These names are contract.** Renaming one silently stops rendering every plugin that used it,
 * with no error anywhere - a slot nobody contributes to and a slot nobody renders look identical.
 * Removing or repurposing one is a `SDK_MAJOR` bump (Specs/PluginSdk.md, "Compatibility and
 * deprecation").
 */
export const CoreSlots = {
  /** Beside the board's own controls. For actions that act on the board as a whole. */
  BoardToolbar: "core:board-toolbar",

  /**
   * A panel on the home dashboard. Cross-project, because that page is: it shows the signed-in
   * user's work wherever it lives, so a contribution here is "my pipelines", not "this project's".
   */
  DashboardPanel: "core:dashboard-panel",

  /** A panel on a sprint's page. For anything scoped to one sprint. */
  SprintPanel: "core:sprint-panel",

  /** A section on the project settings page. For a plugin's per-project configuration. */
  ProjectSettingsSection: "core:project-settings-section",
} as const;

/** Common to every core slot: which project the user is looking at, and what they may do in it. */
export interface CoreSlotContext {
  projectId: number;
  /**
   * Whether this user may change things here. Passed rather than left to the contributor to
   * determine, so a plugin cannot accidentally offer a write control to a reader - and so it does
   * not need its own copy of core's permission rules to find out.
   */
  canEdit: boolean;
}

/** {@link CoreSlots.BoardToolbar}. */
export interface BoardSlotContext extends CoreSlotContext {
  boardId: number;
}

/**
 * {@link CoreSlots.DashboardPanel}. Deliberately carries no project: the home dashboard spans all
 * of them, and inventing a "current" project here would be a lie a contributor would then filter
 * on.
 */
export type DashboardSlotContext = Record<string, never>;

/** {@link CoreSlots.SprintPanel}. */
export interface SprintSlotContext extends CoreSlotContext {
  sprintId: number;
}

/** {@link CoreSlots.ProjectSettingsSection}. */
export type ProjectSettingsSlotContext = CoreSlotContext;

/**
 * Projects: the container everything else hangs off, its roles and its settings.
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */

export enum ProjectType {
  Kanban = 0,
  Scrum = 1,
  Waterfall = 2,
  IssueTracker = 3,
  Generic = 4,
  /** A planning/visibility environment that parents other projects and programs. */
  Program = 5,
}

export enum ProjectRole {
  Member = 0,
  Admin = 1,
  /** Read-only access to assigned projects. */
  Observer = 2,
}

export interface ProjectDto {
  id: number;
  name: string;
  description?: string | null;
  key: string;
  archiveDeletedCards?: boolean | null;
  effectiveArchiveDeletedCards: boolean;
  /** Ask before closing a work item outside the board; null inherits. Default: ask. */
  confirmDirectClose?: boolean | null;
  effectiveConfirmDirectClose: boolean;
  type: ProjectType;
  parentProjectId?: number | null;
  /** Name of the parent program (enriched), for "this project is parented" notices. */
  parentProjectName?: string | null;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
  /** Null = not a member; the project is visible because it is public (read-only). */
  myRole?: ProjectRole | null;
  /** When true, any signed-in user can view the project read-only. */
  isPublic: boolean;
  /** You starred this project - it pins to the top of your dashboard. */
  isFavorite: boolean;
  // Feature flags - seeded from the type template at creation, toggled in settings.
  enableSprints: boolean;
  enableEpics: boolean;
  enableStoryPoints: boolean;
  enableReports: boolean;
  enforceWipLimits: boolean;
  /** Timeline (Gantt) planning of epics and tasks. */
  enableGantt: boolean;
  /** Test plan documents (test procedures). */
  enableTestPlans: boolean;
  enableDependencies: boolean;
  /** Names of plugins turned off for this project (system-disabled ones aren't listed). */
  disabledPlugins: string[];
}

// ---- request payloads ----
export interface CreateProjectDto {
  name: string;
  description?: string | null;
  key?: string | null;
  type: ProjectType;
  parentProjectId?: number | null;
}

export interface UpdateProjectDto {
  name: string;
  description?: string | null;
  /** Short project key; null or blank leaves it unchanged. Changing it changes how every task in
   * the project is referenced (AGP-42 becomes NEW-42), so old refs stop resolving. */
  key?: string | null;
  type: ProjectType;
  parentProjectId?: number | null;
  archiveDeletedCards?: boolean | null;
  /** Ask before closing a work item outside the board; null inherits. */
  confirmDirectClose?: boolean | null;
  /** true=everyone can view read-only, false=members only, null/omitted=unchanged. */
  isPublic?: boolean | null;
  // Feature toggles; null/omitted leaves the current value unchanged.
  enableSprints?: boolean | null;
  enableEpics?: boolean | null;
  enableStoryPoints?: boolean | null;
  enableReports?: boolean | null;
  enforceWipLimits?: boolean | null;
  enableGantt?: boolean | null;
  enableTestPlans?: boolean | null;
  enableDependencies?: boolean | null;
  /** Plugin names to turn off for this project; omitted = unchanged. */
  disabledPlugins?: string[] | null;
}

/** One system-enabled plugin's availability for a specific project. */
export interface ProjectPluginDto {
  name: string;
  enabled: boolean;
  /** Capabilities available here (system-approved, minus anything this project withheld). */
  effectiveCapabilities: string[];
  /** Capabilities this project has withheld from the plugin. */
  withheldCapabilities: string[];
  /** Whether the plugin asks to act without a user; when false there is nothing to decide. */
  requiresSystemActor: boolean;
  /** Whether THIS project lets it act without a user. Default false - an affirmative,
   * per-project decision. */
  systemActorAllowed: boolean;
}

/** What key a project would be created with, asked while the create dialog is open.
 * A collision has always been resolved by appending a number; this is that answer, early. */
export interface ProjectKeyCheckDto {
  /** The key as asked for (sanitized), or derived from the name when none was given. */
  key: string;
  /** The key that would actually be assigned - `key`, or `key` with a number appended. */
  suggested: string;
  available: boolean;
  /** Whether a key was supplied at all. A derived key was not asked for, so an unavailable
   * one is nothing to warn about. */
  requested: boolean;
}

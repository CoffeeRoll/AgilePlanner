// Mirrors the AgilePlanner.Dtos contracts (ASP.NET serializes as camelCase).

export enum ProjectType {
  Kanban = 0,
  Scrum = 1,
  Waterfall = 2,
  IssueTracker = 3,
  Generic = 4,
  /** A planning/visibility environment that parents other projects and programs. */
  Program = 5,
}

export enum CardType {
  Task = 0,
  Bug = 1,
  Story = 2,
  Epic = 3,
  Feature = 4,
  /** Program-level epic (Program projects only). */
  ProgramEpic = 5,
  /** Single-date marker on the program timeline (Program projects only). */
  Milestone = 6,
  /** A child item decomposing a Task (via CardDto.parentId); not schedulable on its own. */
  Subtask = 7,
}

/**
 * A card type and its capabilities (from GET projects/{id}/card-types). Built-ins today; custom
 * types arrive later. Behavior should be gated by these flags rather than by checking a specific
 * `CardType` - that's the whole point of the card-types refactor (see Specs/CardTypes.md).
 */
export interface CardTypeDefinitionDto {
  /** Matches CardDto.type. */
  type: CardType;
  name: string;
  /** Chip color (hex). */
  color: string;
  /** "WorkItem" | "Container" | "Marker". */
  kind: "WorkItem" | "Container" | "Marker";
  isBuiltIn: boolean;
  schedulable: boolean;
  timelineMarker: boolean;
  canContainChildren: boolean;
  rollUpCompletion: boolean;
  level: number | null;
}

/** Create/edit payload for a project's custom card type (project admins). On create the base
 * `kind` presets capabilities; on edit only name and color change. */
export interface UpsertCardTypeDto {
  name: string;
  /** Chip color as a hex string (e.g. "#5C6BC0"). */
  color?: string | null;
  /** "WorkItem" | "Container" | "Marker" - used on create to preset capabilities. */
  kind?: "WorkItem" | "Container" | "Marker" | null;
}

export enum ProjectRole {
  Member = 0,
  Admin = 1,
  /** Read-only access to assigned projects. */
  Observer = 2,
}

export enum SprintStatus {
  Planned = 0,
  Active = 1,
  Completed = 2,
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
  /** Names of plugins turned off for this project (system-disabled ones aren't listed). */
  disabledPlugins: string[];
}

export interface BoardDto {
  id: number;
  projectId: number;
  /** Set for a sprint's board; null for the project-level board. */
  sprintId?: number | null;
  name: string;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
}

export interface BoardColumnDto {
  id: number;
  boardId: number;
  name: string;
  position: number;
  wipLimit?: number | null;
  /** The workflow state this column displays; cards are placed on the board by state. */
  mappedState?: string | null;
}

export interface SwimlaneDto {
  id: number;
  boardId: number;
  name: string;
  position: number;
}

export interface CardDto {
  id: number;
  projectId: number;
  boardId?: number | null;
  columnId?: number | null;
  swimlaneId?: number | null;
  sprintId?: number | null;
  number: number;
  projectKey: string;
  epicId?: number | null;
  epicTitle?: string | null;
  epicColor?: string | null;
  /** Subtask parent (a Task in the same project), if this card is a subtask. */
  parentId?: number | null;
  parentTitle?: string | null;
  programEpicId?: number | null;
  programEpicTitle?: string | null;
  color?: string | null;
  /** Free-form labels (normalized server-side). */
  tags: string[];
  title: string;
  description?: string | null;
  /** The card's type id - a built-in `CardType` value or a custom type's row id. Render the chip
   * from `typeName`/`typeColor`; only compare to `CardType` members for built-in-specific UI. */
  type: CardType;
  /** The type's display name (enriched) - "Task", "Spike", ... */
  typeName: string;
  /** The type's chip color as a hex string (enriched). */
  typeColor: string;
  /** Type capabilities (enriched server-side). Gate behavior on these, not on `type`, so custom
   * types behave correctly. See Specs/CardTypes.md. */
  schedulable: boolean;
  timelineMarker: boolean;
  canContainChildren: boolean;
  /** Workflow state name. Cards start in "New"; "Closed" means complete. */
  state: string;
  priority?: number | null;
  sortOrder?: number | null;
  storyPoints?: number | null;
  /** Optional time tracking, in minutes. */
  allocatedMinutes?: number | null;
  spentMinutes?: number | null;
  completedAt?: string | null;
  /** Optional planned start/due dates (timeline planning). */
  startDate?: string | null;
  dueDate?: string | null;
  /** Attention flag and blocked status (set via the board's context menu). */
  isFlagged: boolean;
  isBlocked: boolean;
  blockedReason?: string | null;
  assignedUserId?: string | null;
  assignedUserName?: string | null;
  assignedUserImageUrl?: string | null;
  commentCount: number;
  /** For a CONTAINER card (epic or custom container): how much work sits inside it. Enriched by
   * the epics endpoint only - 0 everywhere else. Direct members only, so a subtask counts toward
   * its parent rather than its parent's epic. See Specs/EpicsPage.md. */
  itemCount: number;
  doneItemCount: number;
  totalPoints: number;
  donePoints: number;
  /** Who deleted this and when, from the audit trail. Enriched by the archive endpoint only;
   * null for rows deleted before the trail existed - show "deleted" without a name. */
  deletedByName?: string | null;
  deletedAt?: string | null;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
  /** Plugin state as raw JSON keyed by plugin key (contributed field values, hook data). */
  pluginState?: string | null;
}

export interface CardLinkDto {
  id: number;
  linkTypeId: number;
  sourceCardId: number;
  sourceRef: string;
  sourceTitle: string;
  targetCardId: number;
  targetRef: string;
  targetTitle: string;
}

export interface CreateCardLinkDto {
  sourceCardId: number;
  targetCardId: number;
  linkTypeId: number;
}

/** A node of the reference graph: any addressable resource, internal or external. */
export interface ResourceRefDto {
  id: number;
  projectId: number;
  /** Provider plugin key: "card" | "gitea" | "wikijs" | "link" | future plugins. */
  provider: string;
  /** Provider-defined kind: "card" | "pull-request" | "issue" | "commit" | "repository" | "page" | "link". */
  kind: string;
  uri: string;
  url?: string | null;
  externalId?: string | null;
  title: string;
  status?: string | null;
  metadataJson?: string | null;
  lastSyncedAt?: string | null;
}

/** A graph edge from the queried entity's perspective. */
export interface ResourceLinkDto {
  id: number;
  relation: string;
  direction: "outgoing" | "incoming";
  resource: ResourceRefDto;
}

export interface AttachResourceDto {
  input: string;
  relation?: string | null;
}

export interface ResourceProviderDto {
  key: string;
  displayName: string;
  kinds: string[];
  inputHint: string;
  /** Browser-facing base URL of the provider's backing service (e.g. the Wiki.js site),
   * for provider-specific UI actions like "Edit on Wiki.js". */
  publicBaseUrl?: string | null;
}

/** A reference-search hit: previewable resource + the exact input string that attaches it. */
export interface ResourceSearchResultDto {
  input: string;
  resource: ResourceRefDto;
}

/** A resource's renderable body, served live by its provider plugin. */
export interface ResourceContentDto {
  format: string;
  body: string;
  title?: string | null;
  updatedAt?: string | null;
}

/** View/edit links for an entity's wiki page. */
export interface WikiPageLinkDto {
  url: string;
  editUrl: string;
}

/** Entities that own a references panel (route segment of the resources API). */
export type ResourceSubjectType = "cards" | "requirements" | "pipelines" | "testplans";

/** A requirement document: WHAT must be built, linked via the reference graph to the wiki
 * pages that elaborate it and the work items / PRs that implement it. */
export interface RequirementDto {
  id: number;
  projectId: number;
  number: number;
  /** Display ref, e.g. "REQ-7". */
  refCode: string;
  title: string;
  body: string;
  status: string;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
  /** How many resources this requirement links to (both directions) - the "is anything
   * implementing/documenting this?" signal. 0 = never referenced anything. LIST responses only. */
  linkCount: number;
}

export interface TestPlanStepDto {
  id: number;
  position: number;
  description: string;
  expectedResult: string;
  notes?: string | null;
  imageDataUrl?: string | null;
  /** When set, this entry references a reusable set (content empty; resolve from the library). */
  testStepTemplateId?: number | null;
}

export interface TestPlanDto {
  id: number;
  projectId: number;
  number: number;
  /** Display ref, e.g. "TST-3". */
  refCode: string;
  title: string;
  /** Markdown preamble: purpose, preconditions, environment. */
  body: string;
  status: string;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
  // Browse-list enrichment (populated on list responses; default/null on single GETs).
  /** Effective step count (referenced sets expanded). */
  stepCount: number;
  /** How many times this plan has been run. */
  runCount: number;
  /** The latest run's status, or null if never run. */
  lastRunStatus?: string | null;
  /** The latest run's start time, or null if never run. */
  lastRunAt?: string | null;
  /** Ordered steps; null on list responses (populated on single-plan GETs). */
  steps?: TestPlanStepDto[] | null;
}

/** One step in a bulk steps save; id null = new step. Order = array order. */
export interface SaveTestPlanStepDto {
  id?: number | null;
  description: string;
  expectedResult: string;
  notes?: string | null;
  imageDataUrl?: string | null;
  /** Set to save a reference to a reusable set (content fields ignored). */
  testStepTemplateId?: number | null;
}

/** A reusable set of test steps from the project's library. */
export interface TestStepTemplateDto {
  id: number;
  projectId: number;
  number: number;
  /** Display ref, e.g. "SET-2". */
  refCode: string;
  name: string;
  /** Steps as JSON (the SaveTestPlanStepDto shape without ids). */
  stepsJson: string;
  /** How many plans live-reference this set (blast radius). Enriched on list responses. */
  usedByPlanCount: number;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
}

export interface CreateTestStepTemplateDto {
  projectId: number;
  name: string;
  stepsJson: string;
}

export interface UpdateTestStepTemplateDto {
  name: string;
  stepsJson: string;
}

export interface TestRunStepDto {
  id: number;
  position: number;
  description: string;
  expectedResult: string;
  imageDataUrl?: string | null;
  /** "pending" | "passed" | "failed" | "partial" | "skipped" (freeform). */
  status: string;
  notes?: string | null;
}

export interface TestRunDto {
  id: number;
  testPlanId: number;
  projectId: number;
  number: number;
  /** Display ref, e.g. "RUN-4". */
  refCode: string;
  planRefCode: string;
  planTitle: string;
  /** "in-progress" | "passed" | "failed" | "partial" | "aborted" (freeform). */
  status: string;
  startedAt: string;
  completedAt?: string | null;
  notes?: string | null;
  createdByName: string;
  /** Null on list responses; populated on single-run GETs. */
  steps?: TestRunStepDto[] | null;
}

export interface UpdateTestRunDto {
  status: string;
  notes?: string | null;
}

export interface UpdateTestRunStepDto {
  status: string;
  notes?: string | null;
}

export interface CreateTestPlanDto {
  projectId: number;
  title: string;
  body?: string | null;
  status?: string | null;
}

export interface UpdateTestPlanDto {
  title: string;
  body: string;
  status: string;
}

export interface CreateRequirementDto {
  projectId: number;
  title: string;
  body?: string | null;
  status?: string | null;
}

export interface UpdateRequirementDto {
  title: string;
  body: string;
  status: string;
}

/** A CI/CD pipeline definition (Jenkinsfile), linked via the reference graph to the Jenkins
 * job that runs it and the repo/work it builds. */
export interface PipelineDto {
  id: number;
  projectId: number;
  number: number;
  /** Display ref, e.g. "PL-3". */
  refCode: string;
  name: string;
  definition: string;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
  // Linked-CI summary (enriched on list responses; from the linked "job" reference, since
  // pipelines run externally). Null when no CI job is linked.
  /** The linked CI job's last status ("success" | "failure" | "building" | ...). */
  lastRunStatus?: string | null;
  /** The linked CI job's browser URL, for "Open in CI". */
  lastRunUrl?: string | null;
  /** When that CI status was last synced from the provider. */
  lastRunSyncedAt?: string | null;
}

export interface CreatePipelineDto {
  projectId: number;
  name: string;
  definition?: string | null;
}

export interface UpdatePipelineDto {
  name: string;
  definition: string;
}

/** A reusable pipeline stage from the project's stage library. */
export interface StageTemplateDto {
  id: number;
  projectId: number;
  number: number;
  /** Display ref, e.g. "ST-2" - also the link marker used in Jenkinsfiles. */
  refCode: string;
  name: string;
  /** Steps as JSON ([{"type":"sh","text":"..."}, ...]). */
  stepsJson: string;
  /** How many pipelines reference this stage (its "// shared: ST-n" marker). Enriched on list
   * responses. Informational - a stage link is a copy-with-back-link, not a hard dependency. */
  usedByPipelineCount: number;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
}

export interface CreateStageTemplateDto {
  projectId: number;
  name: string;
  stepsJson: string;
}

export interface UpdateStageTemplateDto {
  name: string;
  stepsJson: string;
}

export interface LinkTypeDto {
  id: number;
  forwardLabel: string;
  reverseLabel: string;
  isBuiltIn: boolean;
}

export interface CreateLinkTypeDto {
  forwardLabel: string;
  reverseLabel: string;
}

export interface SprintDto {
  id: number;
  projectId: number;
  name: string;
  goal?: string | null;
  startDate?: string | null;
  endDate?: string | null;
  isActive: boolean;
  status: SprintStatus;
  committedPoints?: number | null;
  /** Contents roll-up, enriched on LIST responses only - so the browse list never fetches a
   * sprint's cards just to draw a progress bar. See Specs/SprintsPage.md. */
  itemCount: number;
  doneItemCount: number;
  /** Raw live sums. The "prefer committedPoints when a completed sprint captured a scope" rule is
   * presentation and lives in sprintBrowse.ts / reports.ts, not on the server. */
  totalPoints: number;
  donePoints: number;
  completedAt?: string | null;
  createdAt: string;
  updatedAt: string;
}

/** The Epics browse response: container cards plus the work belonging to none of them. */
export interface EpicsResultDto {
  epics: CardDto[];
  unassignedItemCount: number;
  unassignedDoneItemCount: number;
  unassignedTotalPoints: number;
  unassignedDonePoints: number;
}

export interface CardCommentDto {
  id: number;
  cardId: number;
  body: string;
  authorName: string;
  createdAt: string;
}

export interface ProjectMemberDto {
  projectId: number;
  userId: string;
  username: string;
  email: string;
  displayName: string;
  profileImageUrl?: string | null;
  role: ProjectRole;
}

export interface UserDto {
  id: string;
  identityProviderId: string;
  username: string;
  email: string;
  firstName?: string | null;
  lastName?: string | null;
  profileImageUrl?: string | null;
  /** True when the caller holds the Keycloak realm role "admin" (only meaningful on /users/me). */
  isSystemAdmin?: boolean;
  /** Creator permissions (assigned on the System page; system admins hold both implicitly). */
  isProjectCreator?: boolean;
  isProgramCreator?: boolean;
  assignedProjectIds: number[];
}

/** The program master timeline (GET programs/{id}/timeline). */
export interface ProgramTimelineDto {
  programId: number;
  programName: string;
  programKey: string;
  children: ProgramChildDto[];
  items: ProgramTimelineItemDto[];
}

export interface ProgramChildDto {
  projectId: number;
  name: string;
  key: string;
  isProgram: boolean;
}

export interface ProgramTimelineItemDto {
  cardId: number;
  projectId: number;
  projectKey: string;
  number: number;
  title: string;
  /** 3=Epic (child project), 5=ProgramEpic, 6=Milestone. */
  type: CardType;
  color?: string | null;
  startDate?: string | null;
  dueDate?: string | null;
  programEpicId?: number | null;
  doneTasks: number;
  totalTasks: number;
  /** The card's workflow state is Closed - drives check-off and overdue detection. */
  completed: boolean;
}

/** Per-child-project health rollup (GET programs/{id}/report). */
export interface ProgramReportDto {
  programId: number;
  programName: string;
  programKey: string;
  /** The program's own items (Program Epics count as the epics). */
  own: ProgramReportRowDto;
  /** One row per direct child, aggregated over that child's whole subtree. */
  rows: ProgramReportRowDto[];
}

export interface ProgramReportRowDto {
  projectId: number;
  key: string;
  name: string;
  isProgram: boolean;
  doneTasks: number;
  totalTasks: number;
  completedEpics: number;
  totalEpics: number;
  overdueEpics: number;
  completedMilestones: number;
  totalMilestones: number;
  overdueMilestones: number;
  nextMilestoneTitle?: string | null;
  nextMilestoneDate?: string | null;
  nextMilestoneOverdue: boolean;
}

export interface SetUserPermissionsDto {
  isProjectCreator: boolean;
  isProgramCreator: boolean;
}

/** A dynamically loaded backend plugin and its enablement (System settings page). */
/** A configured plugin catalog, and whether it could be read. */
export interface PluginCatalogSourceDto {
  url: string;
  name?: string | null;
  publisher?: string | null;
  read: boolean;
  /** Set by the deployment rather than added here, so it cannot be removed from this page. */
  locked: boolean;
  /** Why not. Shown so an administrator can fix it rather than guess. */
  error?: string | null;
}

/** One version of an available plugin, as the install confirmation must describe it. */
export interface PluginVersionDto {
  version: string;
  sdk: string;
  /** Decided by the server, which knows its own SDK version. Never re-derived here. */
  compatible: boolean;
  incompatibleReason?: string | null;
  license?: string | null;
  licenseUrl?: string | null;
  hasFrontend: boolean;
  ownsTables: boolean;
  deprecated: boolean;
  requiredCapabilities: string[];
  optionalCapabilities: string[];
  requiresSystemActor: boolean;
  capabilityRationale?: string | null;
}

/** A plugin a catalog offers, merged with what is installed. */
export interface AvailablePluginDto {
  id: string;
  name: string;
  summary: string;
  source?: string | null;
  catalogName: string;
  publisher?: string | null;
  installed: boolean;
  installedVersion?: string | null;
  updateAvailable: boolean;
  /** What an install defaults to - the newest USABLE version, not the newest. */
  latestCompatibleVersion?: string | null;
  /** Every version, newest first, including incompatible ones. */
  versions: PluginVersionDto[];
}

export interface AvailablePluginsDto {
  sources: PluginCatalogSourceDto[];
  plugins: AvailablePluginDto[];
  /** Installed but not loaded: awaiting a restart, or failing to load. */
  pendingRestart: string[];
  /** Whether this deployment supervises the API, and so whether restarting from here works. */
  canRestart: boolean;
}

/** One configurable field of a plugin, with its declaration and current effective value. */
export interface PluginSettingFieldDto {
  key: string;
  label: string;
  kind: "Text" | "Secret" | "Url" | "Number" | "Bool" | "Select";
  scope: "System" | "Project";
  required: boolean;
  help?: string | null;
  options: string[];
  /** Null for secrets, always - their value never leaves the server. */
  value: string | null;
  /** Whether anything supplies a value. The only signal a client gets about a secret. */
  hasValue: boolean;
  /** "Unset" | "Default" | "Configuration" | "System" | "Project" - where the value came from. */
  source: string;
  /** Whether a stored row exists at THIS scope, and so whether Reset does anything. */
  isOverridden: boolean;
}

export interface PluginSettingsDto {
  pluginName: string;
  fields: PluginSettingFieldDto[];
}

export interface PluginStateDto {
  name: string;
  assemblyName: string;
  enabled: boolean;
  /** Version of the assembly currently LOADED, or null when it carries none. After an update this
   * is the running one, which differs from the catalog's until the API restarts. */
  version?: string | null;
  providerKeys: string[];
  /** Core-data capabilities the plugin says it cannot work without. */
  requiredCapabilities: string[];
  /** Capabilities it uses when available and degrades without. */
  optionalCapabilities: string[];
  /** Whether it asks to act with no user present. Declaring this grants nothing - each
   * project opts in separately. */
  requiresSystemActor: boolean;
  /** Why the plugin says it needs these, shown at approval time. */
  capabilityRationale?: string | null;
  /** Capabilities the plugin can currently use - approved by an admin, or from installing it. */
  grantedCapabilities: string[];
  /** True when nobody has reviewed this plugin yet, so what it holds came from being installed
   * rather than from a decision. Approving or revoking once clears it. */
  autoGranted: boolean;
  /** Requested capabilities that are never granted on install and always need an explicit yes. */
  capabilitiesNeedingApproval: string[];
  /** True when the request grew since it was last approved. What it already had keeps working;
   * the new request is denied until approved. */
  needsReapproval: boolean;
}

// ---- request payloads ----
export interface CreateProjectDto {
  name: string;
  description?: string | null;
  key?: string | null;
  type: ProjectType;
  parentProjectId?: number | null;
}

export interface CreateBoardDto {
  projectId: number;
  name?: string | null;
}

export interface CreateBoardColumnDto {
  boardId: number;
  name: string;
  position: number;
  wipLimit?: number | null;
  /** The workflow state this column displays; defaults to the column name. */
  mappedState?: string | null;
}

export interface UpdateBoardColumnDto {
  name: string;
  position: number;
  wipLimit?: number | null;
  /** Null leaves the mapped state unchanged. */
  mappedState?: string | null;
}

export interface CreateSwimlaneDto {
  boardId: number;
  name: string;
  position: number;
}

export interface CreateCardDto {
  projectId: number;
  boardId?: number | null;
  columnId?: number | null;
  swimlaneId?: number | null;
  sprintId?: number | null;
  epicId?: number | null;
  /** Subtask parent (a Task in the same project), when creating a subtask. */
  parentId?: number | null;
  /** Parent Program Epic (required for epics in a project under a program). */
  programEpicId?: number | null;
  color?: string | null;
  /** Free-form labels (normalized server-side). */
  tags?: string[] | null;
  title: string;
  description?: string | null;
  type: CardType;
  priority?: number | null;
  storyPoints?: number | null;
  assignedUserId?: string | null;
  /** Optional planned start/due dates (program items created on the timeline). */
  startDate?: string | null;
  dueDate?: string | null;
}

export interface UpdateCardDto {
  boardId?: number | null;
  columnId?: number | null;
  swimlaneId?: number | null;
  sprintId?: number | null;
  epicId?: number | null;
  /** Parent Program Epic (required for epics in a project under a program). */
  programEpicId?: number | null;
  color?: string | null;
  /** Free-form labels. Full-replace; null or omitted clears them. */
  tags?: string[] | null;
  title: string;
  description?: string | null;
  type: CardType;
  /** Workflow state name; null/omitted leaves it unchanged. */
  state?: string | null;
  priority?: number | null;
  sortOrder?: number | null;
  storyPoints?: number | null;
  /** Optional time tracking, in minutes. Full-replace (null clears). */
  allocatedMinutes?: number | null;
  spentMinutes?: number | null;
  /** Planned start/due dates - full-replace like most fields here; round-trip current values. */
  startDate?: string | null;
  dueDate?: string | null;
  assignedUserId?: string | null;
  /** Plugin-contributed field values: contributor key -> field key -> value. Omitted leaves
   * plugin state unchanged; empty values clear the stored field. */
  pluginFields?: Record<string, Record<string, string | null>> | null;
}

/** One scope change on an active sprint (card added/removed mid-flight); title and points
 * are snapshots from the moment of the change. */
export interface SprintScopeEventDto {
  id: number;
  sprintId: number;
  cardId: number;
  cardTitle: string;
  storyPoints?: number | null;
  /** True when the card entered the sprint; false when it left. */
  added: boolean;
  occurredAt: string;
}

/** One page of advanced-search results (GET cards/query). */
export interface QueryCardsResultDto {
  /** Total matches before paging. */
  total: number;
  items: CardDto[];
}

/** One plugin's contributed card fields (rendered generically by the card editor). */
export interface CardFieldContributorDto {
  provider: string;
  providerName: string;
  fields: CardFieldDefinitionDto[];
}

export interface CardFieldDefinitionDto {
  key: string;
  label: string;
  /** "text" | "number" | "date" | "select" */
  type: string;
  options?: string[] | null;
  placeholder?: string | null;
}

/** Context-menu markers: each field applies only when non-null. */
export interface FlagCardDto {
  isFlagged?: boolean | null;
  isBlocked?: boolean | null;
  /** Optional note applied when isBlocked is set to true. */
  blockedReason?: string | null;
}

/** Timeline drag: sets only the planned start/due dates (null clears). */
export interface ScheduleCardDto {
  startDate?: string | null;
  dueDate?: string | null;
}

export interface PokerVoterDto {
  userId: string;
  displayName: string;
  profileImageUrl?: string | null;
  /** Null while hidden; "0".."21", "coffee", or "?" once revealed / for your own vote. */
  value?: string | null;
}

/** A room in the project's poker lobby (one per user per project). */
export interface PokerSessionSummaryDto {
  id: number;
  projectId: number;
  facilitatorName: string;
  createdAt: string;
  currentCardRef?: string | null;
  currentCardTitle?: string | null;
  voterCount: number;
}

export interface PokerSessionDto {
  id: number;
  projectId: number;
  facilitatorUserId: string;
  facilitatorName: string;
  createdAt: string;
  revealed: boolean;
  /** Whether the caller initiated the session (steering rights). */
  isFacilitator: boolean;
  /** The caller's own vote in the current round. */
  myVote?: string | null;
  /** The task being pointed - full details for every participant. */
  currentCard?: CardDto | null;
  votes: PokerVoterDto[];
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
  /** Plugin names to turn off for this project; omitted = unchanged. */
  disabledPlugins?: string[] | null;
}

/** A repository from a source-control provider plugin (e.g. Gitea). */
export interface RepositoryDto {
  provider: string;
  fullName: string;
  defaultBranch?: string | null;
  htmlUrl?: string | null;
  /** URL a CI agent would clone (used by the pipeline clone step). */
  cloneUrl?: string | null;
}

export interface CreatedBranchDto {
  name: string;
  url?: string | null;
}

/** Outcome of triggering a pipeline's linked CI job. */
export interface PipelineRunResultDto {
  started: boolean;
  message?: string | null;
  url?: string | null;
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

export interface UpdateSprintDto {
  name: string;
  goal?: string | null;
  startDate?: string | null;
  endDate?: string | null;
  status: SprintStatus;
}

export interface WorkflowStateDto {
  id: number;
  projectId: number;
  cardType: CardType;
  name: string;
  position: number;
  /** Built-in "New"/"Closed" - cannot be edited or deleted. */
  isFixed: boolean;
}

export interface CreateWorkflowStateDto {
  cardType: CardType;
  name: string;
}

/** Reorder within the project ordering: set exactly one of the two (before wins). */
export interface ReorderCardDto {
  beforeCardId?: number | null;
  afterCardId?: number | null;
}

export interface MoveCardDto {
  columnId?: number | null;
  swimlaneId?: number | null;
  /** Position within the target cell; null keeps the card's current sort order. */
  targetIndex?: number | null;
}

export interface CreateSprintDto {
  projectId: number;
  name: string;
  goal?: string | null;
  startDate?: string | null;
  endDate?: string | null;
}

export interface CreateCommentDto {
  cardId: number;
  body: string;
}

export interface AddProjectMemberDto {
  userId: string;
  role: ProjectRole;
}

export interface UpdateProfileDto {
  firstName?: string | null;
  lastName?: string | null;
  profileImageUrl?: string | null;
}

// ---- Task import and export (Specs/ImportExport.md) ----

/** What an export scope holds, and whether an import would accept that many. */
export interface TaskExportCountDto {
  count: number;
  limit: number;
  withinLimit: boolean;
}

/** The export dialog's choices. Minimal mode carries type, title and description only; the
 * include flags refine full mode, except links which apply to both. */
export interface TaskExportOptions {
  mode: "full" | "minimal";
  comments: boolean;
  links: boolean;
  pluginData: boolean;
  resources: boolean;
}

/** What an import needs from a person. Empty means the safe answer everywhere: drop plugin
 * data for absent plugins, leave unresolved sprints unassigned, create rather than overwrite. */
export interface ImportDecisionsDto {
  keepPluginData: string[];
  createSprints: string[];
  /** Item ref in the file -> the id of the existing card it replaces. */
  replace: Record<string, number>;
}

export interface ImportSprintPlanDto {
  name: string;
  existsHere: boolean;
  /** "join" | "create" | "unassigned". */
  action: string;
  addedPoints: number;
  currentPoints?: number | null;
  itemCount: number;
}

export interface ImportContainerPlanDto {
  ref: string;
  title: string;
  existsHere: boolean;
  existingCardId?: number | null;
  /** "join" | "create". */
  action: string;
  addedItemCount: number;
}

/** An incoming item matching something already here - by ref (an identity) or by title (a
 * coincidence). */
export interface ImportMatchDto {
  ref: string;
  title: string;
  existingCardId: number;
  existingRef: string;
  action: string;
}

export interface ImportPluginPlanDto {
  key: string;
  name: string;
  version?: string | null;
  installed: boolean;
  /** "import" | "drop" | "keep". */
  action: string;
  itemCount: number;
}

/** One degradation, aggregated by cause rather than repeated per item. */
export interface ImportNoticeDto {
  kind: string;
  message: string;
  count: number;
}

/** What an import would do. Nothing has been written when this arrives. */
export interface ImportPreviewDto {
  exportedFrom?: { projectKey: string; projectName: string } | null;
  exportedAt?: string | null;
  mode: string;
  fromThisProject: boolean;
  itemCount: number;
  commentCount: number;
  linkCount: number;
  itemLimit: number;
  /** Non-empty means the file cannot be imported at all. */
  blockers: string[];
  createCount: number;
  replaceCount: number;
  joinCount: number;
  firstNewRef?: string | null;
  lastNewRef?: string | null;
  sprints: ImportSprintPlanDto[];
  containers: ImportContainerPlanDto[];
  sameItems: ImportMatchDto[];
  titleMatches: ImportMatchDto[];
  plugins: ImportPluginPlanDto[];
  attention: ImportNoticeDto[];
}

export interface ImportResultDto {
  created: number;
  replaced: number;
  joined: number;
  firstRef?: string | null;
  lastRef?: string | null;
  cardIds: number[];
  notices: ImportNoticeDto[];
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

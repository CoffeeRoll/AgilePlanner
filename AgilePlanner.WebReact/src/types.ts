// Mirrors the AgilePlanner.Dtos contracts (ASP.NET serializes as camelCase).

export enum ProjectType {
  Kanban = 0,
  Scrum = 1,
  Waterfall = 2,
  IssueTracker = 3,
  Generic = 4,
}

export enum CardType {
  Task = 0,
  Bug = 1,
  Story = 2,
  Epic = 3,
  Feature = 4,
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
  type: ProjectType;
  parentProjectId?: number | null;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
  /** Null = not a member; the project is visible because it is public (read-only). */
  myRole?: ProjectRole | null;
  /** When true, any signed-in user can view the project read-only. */
  isPublic: boolean;
  // Feature flags — seeded from the type template at creation, toggled in settings.
  enableSprints: boolean;
  enableEpics: boolean;
  enableStoryPoints: boolean;
  enablePoker: boolean;
  enableReports: boolean;
  enforceWipLimits: boolean;
  /** Timeline (Gantt) planning of epics and tasks. */
  enableGantt: boolean;
  defaultCardType: CardType;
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
  color?: string | null;
  title: string;
  description?: string | null;
  type: CardType;
  /** Workflow state name. Cards start in "New"; "Closed" means complete. */
  state: string;
  priority?: number | null;
  sortOrder?: number | null;
  storyPoints?: number | null;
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
  createdAt: string;
  updatedAt: string;
  createdByName: string;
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
export type ResourceSubjectType = "cards" | "requirements" | "pipelines";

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
  /** Display ref, e.g. "ST-2" — also the link marker used in Jenkinsfiles. */
  refCode: string;
  name: string;
  /** Steps as JSON ([{"type":"sh","text":"…"}, …]). */
  stepsJson: string;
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
  completedAt?: string | null;
  createdAt: string;
  updatedAt: string;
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
  assignedProjectIds: number[];
}

/** A dynamically loaded backend plugin and its enablement (System settings page). */
export interface PluginStateDto {
  name: string;
  assemblyName: string;
  enabled: boolean;
  providerKeys: string[];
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
  color?: string | null;
  title: string;
  description?: string | null;
  type: CardType;
  priority?: number | null;
  storyPoints?: number | null;
  assignedUserId?: string | null;
}

export interface UpdateCardDto {
  boardId?: number | null;
  columnId?: number | null;
  swimlaneId?: number | null;
  sprintId?: number | null;
  epicId?: number | null;
  color?: string | null;
  title: string;
  description?: string | null;
  type: CardType;
  /** Workflow state name; null/omitted leaves it unchanged. */
  state?: string | null;
  priority?: number | null;
  sortOrder?: number | null;
  storyPoints?: number | null;
  /** Planned start/due dates — full-replace like most fields here; round-trip current values. */
  startDate?: string | null;
  dueDate?: string | null;
  assignedUserId?: string | null;
  /** Reported-by/creator display name; null/omitted leaves it unchanged. */
  createdByName?: string | null;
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
  /** Null while hidden (only revealed votes and your own vote carry a value). */
  points?: number | null;
}

export interface PokerStateDto {
  revealed: boolean;
  votes: PokerVoterDto[];
}

export interface UpdateProjectDto {
  name: string;
  description?: string | null;
  type: ProjectType;
  parentProjectId?: number | null;
  archiveDeletedCards?: boolean | null;
  /** true=everyone can view read-only, false=members only, null/omitted=unchanged. */
  isPublic?: boolean | null;
  // Feature toggles; null/omitted leaves the current value unchanged.
  enableSprints?: boolean | null;
  enableEpics?: boolean | null;
  enableStoryPoints?: boolean | null;
  enablePoker?: boolean | null;
  enableReports?: boolean | null;
  enforceWipLimits?: boolean | null;
  enableGantt?: boolean | null;
  defaultCardType?: CardType | null;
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
  /** Built-in "New"/"Closed" — cannot be edited or deleted. */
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

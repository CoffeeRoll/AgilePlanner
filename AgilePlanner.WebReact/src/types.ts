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
}

export interface BoardDto {
  id: number;
  projectId: number;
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
  assignedProjectIds: number[];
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
